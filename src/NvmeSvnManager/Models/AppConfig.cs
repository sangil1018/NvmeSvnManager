using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NvmeSvnManager.Models;

public class AppConfig
{
    private const string BackupTimeFormat = "yyyy-MM-dd HH:mm:ss";

    // SVN 서비스 설정
    public string ServiceName { get; set; } = "NvmeSvnServer";
    public string SvnServePath { get; set; } = @"C:\Program Files\Subversion\bin\svnserve.exe";
    public string SvnAdminPath { get; set; } = @"C:\Program Files\Subversion\bin\svnadmin.exe";
    public string RepositoryRoot { get; set; } = @"S:\Repositories";
    public int Port { get; set; } = 3690;
    public bool AutoFirewall { get; set; } = true;
    // 공용 네트워크 노출 방지를 위해 기본적으로 개인/도메인 프로파일만 허용
    public string FirewallProfile { get; set; } = "private,domain";
    // 새 저장소 생성 시 익명 접근 차단(anon-access = none) 및 인증 강제 여부
    public bool SecureNewRepoDefaults { get; set; } = true;

    // 백업 & 스케줄러 설정
    public string BackupDestination { get; set; } = @"D:\SVN_Backups";
    public int RetentionCount { get; set; } = 7;
    public string ScheduleFrequency { get; set; } = "DAILY"; // DAILY or WEEKLY
    public string ScheduleDayOfWeek { get; set; } = "MON";
    public string ScheduleTime { get; set; } = "03:00";
    public string TaskName { get; set; } = "NvmeSvnManager_AutoBackup";
    // 대용량 저장소 hotcopy/verify 타임아웃(분)
    public int BackupTimeoutMinutes { get; set; } = 60;
    // hotcopy 직후 svnadmin verify로 무결성 검증 수행 여부
    public bool VerifyBackupAfterHotcopy { get; set; } = false;
    // 로그오프 상태에서도 무인 예약 백업이 동작하도록 SYSTEM 계정으로 등록 여부
    public bool RunScheduleAsSystem { get; set; } = true;

    // UI 모드 ("Easy" 또는 "Advanced")
    public string UiMode { get; set; } = "Easy";

    [JsonIgnore]
    public bool IsEasyMode => !UiMode.Equals("Advanced", StringComparison.OrdinalIgnoreCase);

    // 안전 & UI 설정
    public bool MinimizeToTray { get; set; } = false;
    public bool MonitorDriveDisconnect { get; set; } = true;
    // 외장 드라이브 분리 후 재연결 감지 시 SVN 서비스 자동 재시작 여부
    public bool AutoRecoverServiceOnReconnect { get; set; } = true;
    // Windows 로그인 시 작업 스케줄러를 통해 트레이 모드로 자동 시작 여부
    public bool StartWithWindows { get; set; } = false;
    public string AutoStartTaskName { get; set; } = "NvmeSvnManager_AutoStart";

    // 최근 백업 상태 기록
    public string LastBackupTime { get; set; } = "";
    public string LastBackupStatus { get; set; } = "기록 없음";

    public static string ConfigPath =>
        Path.Combine(AppContext.BaseDirectory, "config.json");

    public static AppConfig Load(string? customPath = null)
    {
        var path = customPath ?? ConfigPath;
        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                return JsonSerializer.Deserialize<AppConfig>(json) ?? new AppConfig();
            }
        }
        catch
        {
            // 손상된 설정 파일은 기본값으로 폴백
        }
        return new AppConfig();
    }

    /// <summary>
    /// 디스크의 config.json에 예약 백업(--run-backup) 등 외부 프로세스가 기록한
    /// 더 최신의 LastBackupTime/LastBackupStatus가 있으면 메모리 상태로 병합합니다.
    /// </summary>
    public bool MergeExternalBackupStatus(string? customPath = null)
    {
        var path = customPath ?? ConfigPath;
        if (!File.Exists(path)) return false;

        try
        {
            var disk = Load(path);
            if (string.IsNullOrWhiteSpace(disk.LastBackupTime)) return false;

            bool diskHasTime = DateTime.TryParseExact(
                disk.LastBackupTime, BackupTimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var diskDt);
            bool memHasTime = DateTime.TryParseExact(
                LastBackupTime, BackupTimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var memDt);

            bool shouldUpdate = string.IsNullOrWhiteSpace(LastBackupTime)
                || (diskHasTime && (!memHasTime || diskDt > memDt));

            if (!shouldUpdate) return false;

            LastBackupTime = disk.LastBackupTime;
            LastBackupStatus = disk.LastBackupStatus;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Save(string? customPath = null)
    {
        var path = customPath ?? ConfigPath;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var options = new JsonSerializerOptions { WriteIndented = true };
        var json = JsonSerializer.Serialize(this, options);

        var tmpPath = path + ".tmp";
        try
        {
            File.WriteAllText(tmpPath, json);
            File.Move(tmpPath, path, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
            File.WriteAllText(path, json);
        }
    }

    public string ResolveSvnAdminPath()
    {
        if (!string.IsNullOrWhiteSpace(SvnAdminPath) && File.Exists(SvnAdminPath))
            return SvnAdminPath;

        if (!string.IsNullOrWhiteSpace(SvnServePath))
        {
            var sibling = Path.Combine(Path.GetDirectoryName(SvnServePath) ?? "", "svnadmin.exe");
            if (File.Exists(sibling))
                return sibling;
        }

        return SvnAdminPath;
    }
}
