using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace NvmeSvnManager.Services;

public record EjectResult(bool Ok, bool EjectedDirectly, string Message);

public record DriveItem(
    string Letter,
    string Label,
    string FileSystem,
    double TotalGb,
    double FreeGb,
    string Model,
    bool IsUsb,
    string VolumeGuid);

public record PowerPolicyStatus(bool UsbSuspendDisabled, bool DiskIdleDisabled)
{
    public bool IsFullyOptimized => UsbSuspendDisabled && DiskIdleDisabled;
}

public class DrivePowerService
{
    private const string UsbSubgroupGuid = "2a737441-1930-4402-8d77-b2bebba308a3";
    private const string UsbSuspendGuid = "48e6b7a6-50f5-4782-a5d4-53bb8f07e226";
    // Windows 전원 관리: 하드 디스크 유휴 끄기 시간 (SUB_DISK / DISKIDLE)
    private const string DiskSubgroupGuid = "0012ee47-9041-4b5d-9b77-535fba8b1442";
    private const string DiskIdleGuid = "6738e2c4-e8a5-4a42-b16a-e040e769756e";
    private const int DefaultDiskIdleSeconds = 1200; // Windows 기본값 20분
    private const int StorageBusTypeUsb = 7; // MSFT_Disk.BusType: USB (UASP 포함)
    private const int CrSuccess = 0;
    private const uint DnRemovable = 0x00004000;
    private static readonly char[] PreferredLetterOrder =
    {
        'S', 'T', 'R', 'U', 'V', 'N', 'M', 'Z', 'Y', 'X', 'W',
        'Q', 'P', 'O', 'K', 'J', 'I', 'H', 'G', 'F', 'E', 'D'
    };

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Locate_DevNodeW(out uint pdnDevInst, string pDeviceID, int ulFlags);

    [DllImport("cfgmgr32.dll")]
    private static extern int CM_Get_Parent(out uint pdnDevInst, uint dnDevInst, int ulFlags);

    [DllImport("cfgmgr32.dll")]
    private static extern int CM_Get_DevNode_Status(out uint pulStatus, out uint pulProblemNumber, uint dnDevInst, int ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Request_Device_EjectW(
        uint dnDevInst,
        out int pVetoType,
        StringBuilder pszVetoName,
        int ulNameLength,
        int ulFlags);

    /// <summary>
    /// WMI 디스크 속성 및 Storage BusType을 조합해 UASP NVMe 인클로저를 포함한 외장 USB 디스크 여부를 판별합니다.
    /// </summary>
    public static bool IsUsbDisk(string? interfaceType, string? pnpDeviceId, string? mediaType, int? storageBusType)
    {
        if (storageBusType == StorageBusTypeUsb)
            return true;

        if (!string.IsNullOrWhiteSpace(interfaceType) &&
            interfaceType.Equals("USB", StringComparison.OrdinalIgnoreCase))
            return true;

        if (!string.IsNullOrWhiteSpace(pnpDeviceId) &&
            (pnpDeviceId.StartsWith("USBSTOR", StringComparison.OrdinalIgnoreCase) ||
             pnpDeviceId.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase)))
            return true;

        if (!string.IsNullOrWhiteSpace(mediaType) &&
            mediaType.Contains("External", StringComparison.OrdinalIgnoreCase))
            return true;

        return false;
    }

    public List<DriveItem> GetDrives(bool includeAllLocal = false)
    {
        var volumeGuidMap = GetVolumeGuidMap();
        var busTypeMap = GetDiskBusTypeMap();
        var results = new Dictionary<string, DriveItem>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using var diskSearcher = new ManagementObjectSearcher(
                "SELECT Index, DeviceID, InterfaceType, Model, PNPDeviceID, MediaType FROM Win32_DiskDrive");
            using var diskCollection = diskSearcher.Get();

            foreach (ManagementBaseObject rawDisk in diskCollection)
            {
                using var disk = rawDisk as ManagementObject;
                if (disk == null) continue;

                var iface = disk["InterfaceType"]?.ToString() ?? "";
                var pnp = disk["PNPDeviceID"]?.ToString() ?? "";
                var mediaType = disk["MediaType"]?.ToString() ?? "";
                var model = disk["Model"]?.ToString() ?? "Unknown Disk";

                int? busType = null;
                if (disk["Index"] != null && int.TryParse(disk["Index"]!.ToString(), out int diskIndex) &&
                    busTypeMap.TryGetValue(diskIndex, out int mappedBus))
                {
                    busType = mappedBus;
                }

                bool isUsb = IsUsbDisk(iface, pnp, mediaType, busType);
                if (!isUsb && !includeAllLocal) continue;

                // ASSOCIATORS OF {ObjectPath}는 CIM 객체 경로이므로 백슬래시를 이중 치환하지 않고 원본 DeviceID 그대로 사용
                var deviceId = disk["DeviceID"]?.ToString();
                if (string.IsNullOrEmpty(deviceId)) continue;

                try
                {
                    using var partSearcher = new ManagementObjectSearcher(
                        $"ASSOCIATORS OF {{Win32_DiskDrive.DeviceID='{deviceId}'}} WHERE AssocClass = Win32_DiskDriveToDiskPartition");
                    using var partCollection = partSearcher.Get();

                    foreach (ManagementBaseObject rawPart in partCollection)
                    {
                        using var partition = rawPart as ManagementObject;
                        if (partition == null) continue;

                        var partId = partition["DeviceID"]?.ToString();
                        if (string.IsNullOrEmpty(partId)) continue;

                        using var logicalSearcher = new ManagementObjectSearcher(
                            $"ASSOCIATORS OF {{Win32_DiskPartition.DeviceID='{partId}'}} WHERE AssocClass = Win32_LogicalDiskToPartition");
                        using var logicalCollection = logicalSearcher.Get();

                        foreach (ManagementBaseObject rawLogical in logicalCollection)
                        {
                            using var logical = rawLogical as ManagementObject;
                            if (logical == null) continue;

                            var letter = logical["DeviceID"]?.ToString() ?? "";
                            if (string.IsNullOrEmpty(letter)) continue;

                            double totalGb = Convert.ToDouble(logical["Size"] ?? 0) / (1024d * 1024 * 1024);
                            double freeGb = Convert.ToDouble(logical["FreeSpace"] ?? 0) / (1024d * 1024 * 1024);
                            volumeGuidMap.TryGetValue(letter, out var guid);

                            results[letter] = new DriveItem(
                                Letter: letter,
                                Label: string.IsNullOrWhiteSpace(logical["VolumeName"]?.ToString())
                                    ? "(라벨 없음)"
                                    : logical["VolumeName"]!.ToString()!,
                                FileSystem: logical["FileSystem"]?.ToString() ?? "Unknown",
                                TotalGb: Math.Round(totalGb, 1),
                                FreeGb: Math.Round(freeGb, 1),
                                Model: model,
                                IsUsb: isUsb,
                                VolumeGuid: guid ?? "");
                        }
                    }
                }
                catch
                {
                    // 분리 직전 디스크나 특수 가상 디스크에서 WMI 열거 실패 시 해당 디스크만 안전하게 건너뜀
                }
            }
        }
        catch
        {
            // WMI 서비스 장애/접근 제한 시 앱 크래시 대신 현재까지 수집된 목록 반환
        }

        return results.Values.OrderBy(d => d.Letter).ToList();
    }

    /// <summary>
    /// Windows Storage WMI(MSFT_Disk)에서 디스크 번호별 BusType을 조회해 UASP(SCSI 보고) USB 외장 NVMe를 식별합니다.
    /// </summary>
    private static Dictionary<int, int> GetDiskBusTypeMap()
    {
        var map = new Dictionary<int, int>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                @"root\Microsoft\Windows\Storage",
                "SELECT Number, BusType FROM MSFT_Disk");
            using var collection = searcher.Get();

            foreach (ManagementBaseObject rawDisk in collection)
            {
                using var disk = rawDisk as ManagementObject;
                if (disk == null) continue;

                if (disk["Number"] != null && disk["BusType"] != null &&
                    int.TryParse(disk["Number"]!.ToString(), out int num) &&
                    int.TryParse(disk["BusType"]!.ToString(), out int busType))
                {
                    map[num] = busType;
                }
            }
        }
        catch
        {
            // 일부 구형 환경이나 권한 제한 시 Win32_DiskDrive 판별 로직으로 폴백
        }
        return map;
    }

    private static Dictionary<string, string> GetVolumeGuidMap()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT DriveLetter, DeviceID FROM Win32_Volume");
            using var collection = searcher.Get();

            foreach (ManagementBaseObject rawVol in collection)
            {
                using var vol = rawVol as ManagementObject;
                if (vol == null) continue;

                var letter = vol["DriveLetter"]?.ToString();
                var guid = vol["DeviceID"]?.ToString();
                if (!string.IsNullOrEmpty(letter) && !string.IsNullOrEmpty(guid))
                {
                    map[letter] = guid;
                }
            }
        }
        catch
        {
            // 일부 환경에서 Win32_Volume 접근 제한 시 빈 맵 반환
        }
        return map;
    }

    public static bool IsPathOnAvailableDrive(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        var root = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root)) return false;

        try
        {
            var info = new DriveInfo(root);
            return info.IsReady;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 드라이브 문자 변경 요청의 유효성을 순수 로직으로 검증합니다.
    /// </summary>
    public static (bool Valid, string? NormalizedCurrent, string? NormalizedTarget, string Error) ValidateDriveLetterChange(
        string? currentLetter,
        string? targetLetter,
        IEnumerable<string> existingDriveRoots)
    {
        var cur = NormalizeDriveLetter(currentLetter);
        var tgt = NormalizeDriveLetter(targetLetter);

        if (cur == null || tgt == null)
            return (false, cur, tgt, "유효한 드라이브 문자(예: S:)를 지정하세요.");

        if (cur.Equals(tgt, StringComparison.OrdinalIgnoreCase))
            return (false, cur, tgt, "현재 드라이브 문자와 동일합니다.");

        if (cur.Equals("C:", StringComparison.OrdinalIgnoreCase))
            return (false, cur, tgt, "시스템 드라이브(C:)는 변경할 수 없습니다.");

        if (existingDriveRoots.Any(r => r != null && r.StartsWith(tgt, StringComparison.OrdinalIgnoreCase)))
            return (false, cur, tgt, $"대상 문자 {tgt}는 이미 다른 드라이브에서 사용 중입니다.");

        return (true, cur, tgt, "");
    }

    public async Task<(bool Ok, string Log)> ChangeDriveLetterAsync(string currentLetter, string targetLetter)
    {
        var existingRoots = DriveInfo.GetDrives().Select(d => d.Name);
        var (valid, cur, tgt, err) = ValidateDriveLetterChange(currentLetter, targetLetter, existingRoots);
        if (!valid || cur == null || tgt == null)
            return (false, err);

        var psCmd =
            $"$p = Get-Partition -DriveLetter '{cur[0]}' -ErrorAction Stop; " +
            $"Set-Partition -InputObject $p -NewDriveLetter '{tgt[0]}' -ErrorAction Stop";

        var (code, output) = await ProcessRunner.RunAsync(
            "powershell.exe",
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"{psCmd}\"");

        return code == 0
            ? (true, $"드라이브 문자 변경 완료: {cur} → {tgt} (Windows 레지스트리 MountPoints에 자동 고정)")
            : (false, $"드라이브 문자 변경 실패 (코드 {code}): {output}");
    }

    public static string? NormalizeDriveLetter(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var trimmed = input.Trim().TrimEnd('\\').ToUpperInvariant();
        if (trimmed.Length == 1 && char.IsLetter(trimmed[0]))
            return $"{trimmed[0]}:";
        if (trimmed.Length == 2 && char.IsLetter(trimmed[0]) && trimmed[1] == ':')
            return trimmed;
        return null;
    }

    public async Task<PowerPolicyStatus> GetPowerPolicyStatusAsync()
    {
        var (usbCode, usbOutput) = await ProcessRunner.RunAsync(
            "powercfg", $"/Q SCHEME_CURRENT {UsbSubgroupGuid} {UsbSuspendGuid}");

        var (diskCode, diskOutput) = await ProcessRunner.RunAsync(
            "powercfg", $"/Q SCHEME_CURRENT {DiskSubgroupGuid} {DiskIdleGuid}");

        bool usbDisabled = usbCode == 0 && ParsePowerCfgDisabled(usbOutput);
        bool diskIdleDisabled = diskCode == 0 && ParsePowerCfgDisabled(diskOutput);
        return new PowerPolicyStatus(usbDisabled, diskIdleDisabled);
    }

    public async Task<bool> IsUsbSelectiveSuspendDisabledAsync()
    {
        var status = await GetPowerPolicyStatusAsync();
        return status.IsFullyOptimized;
    }

    public static bool ParsePowerCfgDisabled(string powerCfgOutput)
    {
        if (string.IsNullOrWhiteSpace(powerCfgOutput)) return false;

        // 한글/영문 OS 무관하게 마지막 AC/DC 16진수 인덱스 2개 추출
        var matches = Regex.Matches(powerCfgOutput, @"0x([0-9a-fA-F]{8})");
        if (matches.Count < 2) return false;

        string acVal = matches[^2].Groups[1].Value;
        string dcVal = matches[^1].Groups[1].Value;
        return acVal == "00000000" && dcVal == "00000000";
    }

    public async Task<string> ApplyUsbPowerPolicyAsync(bool disablePowerSaving)
    {
        int usbValue = disablePowerSaving ? 0 : 1;
        int diskIdleValue = disablePowerSaving ? 0 : DefaultDiskIdleSeconds;

        var ac = await ProcessRunner.RunAsync("powercfg",
            $"/SETACVALUEINDEX SCHEME_CURRENT {UsbSubgroupGuid} {UsbSuspendGuid} {usbValue}");
        var dc = await ProcessRunner.RunAsync("powercfg",
            $"/SETDCVALUEINDEX SCHEME_CURRENT {UsbSubgroupGuid} {UsbSuspendGuid} {usbValue}");

        // 외장 NVMe 인클로저 및 OS 디스크 유휴 슬립 방지용 DISKIDLE 설정
        var diskAc = await ProcessRunner.RunAsync("powercfg",
            $"/SETACVALUEINDEX SCHEME_CURRENT {DiskSubgroupGuid} {DiskIdleGuid} {diskIdleValue}");
        var diskDc = await ProcessRunner.RunAsync("powercfg",
            $"/SETDCVALUEINDEX SCHEME_CURRENT {DiskSubgroupGuid} {DiskIdleGuid} {diskIdleValue}");

        var active = await ProcessRunner.RunAsync("powercfg", "/SETACTIVE SCHEME_CURRENT");

        var (updated, skipped, warning) = await Task.Run(() => SetUsbDevicePowerManagement(!disablePowerSaving));

        string modeText = disablePowerSaving ? "절전 해제" : "기본값 복구";
        string summary = $"[{modeText}] USB절전(AC:{ac.ExitCode}, DC:{dc.ExitCode}) / " +
                         $"디스크유휴(AC:{diskAc.ExitCode}, DC:{diskDc.ExitCode}) / 적용:{active.ExitCode} / " +
                         $"USB 장치 전원관리 변경 {updated}건 (건너뜀 {skipped}건)";

        if (!string.IsNullOrWhiteSpace(warning))
            summary += $" [경고: {warning}]";

        return summary;
    }

    private static (int Updated, int Skipped, string? Warning) SetUsbDevicePowerManagement(bool enablePowerSaving)
    {
        var usbPrefixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var warnings = new List<string>();

        foreach (var query in new[]
        {
            "SELECT PNPDeviceID FROM Win32_USBController",
            "SELECT PNPDeviceID FROM Win32_USBHub"
        })
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(@"root\CIMV2", query);
                using var collection = searcher.Get();
                foreach (ManagementBaseObject rawObj in collection)
                {
                    using var obj = rawObj as ManagementObject;
                    var id = obj?["PNPDeviceID"]?.ToString();
                    if (!string.IsNullOrEmpty(id)) usbPrefixes.Add(id);
                }
            }
            catch (Exception ex)
            {
                warnings.Add($"USB 장치 목록 조회 실패: {ex.Message}");
            }
        }

        int updated = 0;
        int skipped = 0;

        try
        {
            using var powerSearcher = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM MSPower_DeviceEnable");
            using var powerCollection = powerSearcher.Get();
            foreach (ManagementBaseObject rawItem in powerCollection)
            {
                using var item = rawItem as ManagementObject;
                if (item == null) continue;

                var instanceName = item["InstanceName"]?.ToString() ?? "";
                bool isTarget = instanceName.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase)
                                || usbPrefixes.Any(p => instanceName.StartsWith(p, StringComparison.OrdinalIgnoreCase));

                if (!isTarget) continue;

                try
                {
                    item["Enable"] = enablePowerSaving;
                    item.Put();
                    updated++;
                }
                catch
                {
                    skipped++;
                }
            }
        }
        catch (Exception ex)
        {
            warnings.Add($"MSPower_DeviceEnable 접근 실패: {ex.Message}");
        }

        return (updated, skipped, warnings.Count > 0 ? string.Join("; ", warnings) : null);
    }

    /// <summary>
    /// 선호 드라이브 문자(기본 S:)가 이미 사용 중이면 충돌하지 않는 추천 문자를 반환합니다.
    /// </summary>
    public static string SuggestTargetDriveLetter(IEnumerable<string> existingDriveRoots, string? preferredLetter = "S:")
    {
        var used = new HashSet<char>(
            existingDriveRoots
                .Select(NormalizeDriveLetter)
                .Where(x => x != null)
                .Select(x => x![0]));

        var normPreferred = NormalizeDriveLetter(preferredLetter);
        if (normPreferred != null && normPreferred[0] != 'C' && !used.Contains(normPreferred[0]))
            return normPreferred;

        foreach (var ch in PreferredLetterOrder)
        {
            if (!used.Contains(ch))
                return $"{ch}:";
        }

        return normPreferred ?? "S:";
    }

    /// <summary>
    /// USB 허브/컨트롤러가 아닌 실제 USB 저장 장치 노드인지 판별하여 안전한 Eject 대상을 제한합니다.
    /// </summary>
    public static bool IsSafeEjectTargetDeviceId(string? pnpDeviceId, ISet<string> hubOrControllerIds)
    {
        if (string.IsNullOrWhiteSpace(pnpDeviceId)) return false;

        var id = pnpDeviceId.Trim();
        if (id.Contains("ROOT_HUB", StringComparison.OrdinalIgnoreCase))
            return false;

        if (hubOrControllerIds.Contains(id))
            return false;

        return id.StartsWith(@"USBSTOR\", StringComparison.OrdinalIgnoreCase)
            || id.StartsWith(@"USB\VID_", StringComparison.OrdinalIgnoreCase);
    }

    public Task<EjectResult> TrySafeEjectDriveAsync(string driveLetter) => Task.Run(() =>
    {
        var normLetter = NormalizeDriveLetter(driveLetter);
        if (normLetter == null)
            return new EjectResult(false, false, "유효한 드라이브 문자를 확인할 수 없습니다.");

        if (normLetter.Equals("C:", StringComparison.OrdinalIgnoreCase))
            return new EjectResult(false, false, "시스템 드라이브(C:)는 안전 제거할 수 없습니다.");

        try
        {
            var hubIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var query in new[]
            {
                "SELECT PNPDeviceID FROM Win32_USBController",
                "SELECT PNPDeviceID FROM Win32_USBHub"
            })
            {
                try
                {
                    using var searcher = new ManagementObjectSearcher(@"root\CIMV2", query);
                    using var col = searcher.Get();
                    foreach (ManagementBaseObject raw in col)
                    {
                        using var obj = raw as ManagementObject;
                        var id = obj?["PNPDeviceID"]?.ToString();
                        if (!string.IsNullOrWhiteSpace(id)) hubIds.Add(id.Trim());
                    }
                }
                catch { }
            }

            string? diskPnpId = FindDiskPnpDeviceIdByDriveLetter(normLetter);
            if (!string.IsNullOrWhiteSpace(diskPnpId))
            {
                if (CM_Locate_DevNodeW(out uint devInst, diskPnpId, 0) == CrSuccess)
                {
                    uint? targetNode = ResolveRemovableEjectNode(devInst, diskPnpId, hubIds);
                    if (targetNode.HasValue)
                    {
                        var vetoName = new StringBuilder(260);
                        int cr = CM_Request_Device_EjectW(targetNode.Value, out int vetoType, vetoName, vetoName.Capacity, 0);
                        if (cr == CrSuccess && vetoType == 0)
                        {
                            return new EjectResult(true, true, "외장 드라이브 안전 제거 완료! 이제 USB 케이블을 분리해도 됩니다.");
                        }
                    }
                }
            }
        }
        catch
        {
            // 직접 Eject 미지원/거부 시 Windows 기본 안전 제거 대화상자로 폴백
        }

        try
        {
            Process.Start(new ProcessStartInfo("rundll32.exe", "shell32.dll,Control_RunDLL hotplug.dll")
            {
                UseShellExecute = true
            });
            return new EjectResult(true, false, "열린 Windows '하드웨어 안전하게 제거' 창에서 드라이브를 꺼낸 뒤 USB 케이블을 분리하세요.");
        }
        catch (Exception ex)
        {
            return new EjectResult(false, false, $"안전 제거 대화상자 실행 실패: {ex.Message}");
        }
    });

    private static uint? ResolveRemovableEjectNode(uint diskDevInst, string diskPnpId, ISet<string> hubIds)
    {
        if (IsSafeEjectTargetDeviceId(diskPnpId, hubIds) &&
            CM_Get_DevNode_Status(out uint status, out _, diskDevInst, 0) == CrSuccess &&
            (status & DnRemovable) != 0)
        {
            return diskDevInst;
        }

        if (CM_Get_Parent(out uint parentInst, diskDevInst, 0) == CrSuccess)
        {
            if (CM_Get_DevNode_Status(out uint parentStatus, out _, parentInst, 0) == CrSuccess &&
                (parentStatus & DnRemovable) != 0)
            {
                // 부모 노드의 DeviceID를 확인해 허브/컨트롤러가 아닌 경우에만 안전 제거 허용
                string? parentId = TryFindDeviceIdByDevNode(parentInst);
                if (IsSafeEjectTargetDeviceId(parentId, hubIds))
                    return parentInst;
            }
        }

        return null;
    }

    private static string? TryFindDeviceIdByDevNode(uint targetDevInst)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'USB%'");
            using var col = searcher.Get();
            foreach (ManagementBaseObject raw in col)
            {
                using var obj = raw as ManagementObject;
                var id = obj?["PNPDeviceID"]?.ToString();
                if (string.IsNullOrWhiteSpace(id)) continue;
                if (CM_Locate_DevNodeW(out uint inst, id, 0) == CrSuccess && inst == targetDevInst)
                    return id;
            }
        }
        catch { }
        return null;
    }

    private static string? FindDiskPnpDeviceIdByDriveLetter(string normalizedLetter)
    {
        try
        {
            using var diskSearcher = new ManagementObjectSearcher(
                "SELECT DeviceID, PNPDeviceID FROM Win32_DiskDrive");
            using var diskCol = diskSearcher.Get();

            foreach (ManagementBaseObject rawDisk in diskCol)
            {
                using var disk = rawDisk as ManagementObject;
                if (disk == null) continue;

                var deviceId = disk["DeviceID"]?.ToString();
                var pnpId = disk["PNPDeviceID"]?.ToString();
                if (string.IsNullOrEmpty(deviceId) || string.IsNullOrEmpty(pnpId)) continue;

                try
                {
                    using var partSearcher = new ManagementObjectSearcher(
                        $"ASSOCIATORS OF {{Win32_DiskDrive.DeviceID='{deviceId}'}} WHERE AssocClass = Win32_DiskDriveToDiskPartition");
                    using var partCol = partSearcher.Get();
                    foreach (ManagementBaseObject rawPart in partCol)
                    {
                        using var part = rawPart as ManagementObject;
                        var partId = part?["DeviceID"]?.ToString();
                        if (string.IsNullOrEmpty(partId)) continue;

                        using var logSearcher = new ManagementObjectSearcher(
                            $"ASSOCIATORS OF {{Win32_DiskPartition.DeviceID='{partId}'}} WHERE AssocClass = Win32_LogicalDiskToPartition");
                        using var logCol = logSearcher.Get();
                        foreach (ManagementBaseObject rawLog in logCol)
                        {
                            using var log = rawLog as ManagementObject;
                            var letter = log?["DeviceID"]?.ToString();
                            if (normalizedLetter.Equals(letter, StringComparison.OrdinalIgnoreCase))
                                return pnpId;
                        }
                    }
                }
                catch { }
            }
        }
        catch { }

        return null;
    }
}
