using System.Management;
using System.Text.RegularExpressions;

namespace NvmeSvnManager.Services;

public record DriveItem(
    string Letter,
    string Label,
    string FileSystem,
    double TotalGb,
    double FreeGb,
    string Model,
    bool IsUsb,
    string VolumeGuid);

public class DrivePowerService
{
    private const string UsbSubgroupGuid = "2a737441-1930-4402-8d77-b2bebba308a3";
    private const string UsbSuspendGuid = "48e6b7a6-50f5-4782-a5d4-53bb8f07e226";
    // Windows 전원 관리: 하드 디스크 유휴 끄기 시간 (SUB_DISK / DISKIDLE)
    private const string DiskSubgroupGuid = "0012ee47-9041-4b5d-9b77-535fba8b1442";
    private const string DiskIdleGuid = "6738e2c4-e8a5-4a42-b16a-e040e769756e";
    private const int DefaultDiskIdleSeconds = 1200; // Windows 기본값 20분
    private const int StorageBusTypeUsb = 7; // MSFT_Disk.BusType: USB (UASP 포함)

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

        using var diskSearcher = new ManagementObjectSearcher(
            "SELECT Index, DeviceID, InterfaceType, Model, PNPDeviceID, MediaType FROM Win32_DiskDrive");

        foreach (ManagementObject disk in diskSearcher.Get())
        {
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

                foreach (ManagementObject partition in partSearcher.Get())
                {
                    var partId = partition["DeviceID"]?.ToString();
                    if (string.IsNullOrEmpty(partId)) continue;

                    using var logicalSearcher = new ManagementObjectSearcher(
                        $"ASSOCIATORS OF {{Win32_DiskPartition.DeviceID='{partId}'}} WHERE AssocClass = Win32_LogicalDiskToPartition");

                    foreach (ManagementObject logical in logicalSearcher.Get())
                    {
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

            foreach (ManagementObject disk in searcher.Get())
            {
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
            foreach (ManagementObject vol in searcher.Get())
            {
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

    public async Task<(bool Ok, string Log)> ChangeDriveLetterAsync(string currentLetter, string targetLetter)
    {
        var cur = NormalizeDriveLetter(currentLetter);
        var tgt = NormalizeDriveLetter(targetLetter);

        if (cur == null || tgt == null)
            return (false, "유효한 드라이브 문자(예: S:)를 지정하세요.");

        if (cur.Equals(tgt, StringComparison.OrdinalIgnoreCase))
            return (false, "현재 드라이브 문자와 동일합니다.");

        if (cur.Equals("C:", StringComparison.OrdinalIgnoreCase))
            return (false, "시스템 드라이브(C:)는 변경할 수 없습니다.");

        if (DriveInfo.GetDrives().Any(d => d.Name.StartsWith(tgt, StringComparison.OrdinalIgnoreCase)))
            return (false, $"대상 문자 {tgt}는 이미 다른 드라이브에서 사용 중입니다.");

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

    public async Task<bool> IsUsbSelectiveSuspendDisabledAsync()
    {
        var (usbCode, usbOutput) = await ProcessRunner.RunAsync(
            "powercfg", $"/Q SCHEME_CURRENT {UsbSubgroupGuid} {UsbSuspendGuid}");

        var (diskCode, diskOutput) = await ProcessRunner.RunAsync(
            "powercfg", $"/Q SCHEME_CURRENT {DiskSubgroupGuid} {DiskIdleGuid}");

        // USB 선택적 절전과 디스크 유휴 끄기(DISKIDLE) 모두 해제(0x00000000)된 경우에만 최적화 상태로 판단
        bool usbDisabled = usbCode == 0 && ParsePowerCfgDisabled(usbOutput);
        bool diskIdleDisabled = diskCode == 0 && ParsePowerCfgDisabled(diskOutput);
        return usbDisabled && diskIdleDisabled;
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

        var (updated, skipped) = await Task.Run(() => SetUsbDevicePowerManagement(!disablePowerSaving));

        string modeText = disablePowerSaving ? "절전 해제" : "기본값 복구";
        return $"[{modeText}] USB절전(AC:{ac.ExitCode}, DC:{dc.ExitCode}) / " +
               $"디스크유휴(AC:{diskAc.ExitCode}, DC:{diskDc.ExitCode}) / 적용:{active.ExitCode} / " +
               $"USB 장치 전원관리 변경 {updated}건 (건너뜀 {skipped}건)";
    }

    private static (int Updated, int Skipped) SetUsbDevicePowerManagement(bool enablePowerSaving)
    {
        var usbPrefixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var query in new[]
        {
            "SELECT PNPDeviceID FROM Win32_USBController",
            "SELECT PNPDeviceID FROM Win32_USBHub"
        })
        {
            using var searcher = new ManagementObjectSearcher(@"root\CIMV2", query);
            foreach (ManagementObject obj in searcher.Get())
            {
                var id = obj["PNPDeviceID"]?.ToString();
                if (!string.IsNullOrEmpty(id)) usbPrefixes.Add(id);
            }
        }

        int updated = 0;
        int skipped = 0;

        using var powerSearcher = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM MSPower_DeviceEnable");
        foreach (ManagementObject item in powerSearcher.Get())
        {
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

        return (updated, skipped);
    }
}
