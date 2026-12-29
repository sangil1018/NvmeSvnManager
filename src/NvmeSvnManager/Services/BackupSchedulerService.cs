using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using NvmeSvnManager.Models;

namespace NvmeSvnManager.Services;

public class BackupSchedulerService
{
    private const string TimestampFormat = "yyyyMMdd_HHmmss";
    private static readonly HashSet<string> ValidDaysOfWeek = new(StringComparer.OrdinalIgnoreCase)
    {
        "MON", "TUE", "WED", "THU", "FRI", "SAT", "SUN"
    };

    private readonly AppLogger _logger;
    private readonly Func<string, string, int, CancellationToken, Task<(int ExitCode, string Output)>> _processRunner;
    private readonly string _lockFilePath;
    private readonly Func<string?, string?, bool> _sameDriveChecker;

    public BackupSchedulerService(
        AppLogger logger,
        Func<string, string, int, CancellationToken, Task<(int ExitCode, string Output)>>? processRunner = null,
        string? lockFilePath = null,
        Func<string?, string?, bool>? sameDriveChecker = null)
    {
        _logger = logger;
        _processRunner = processRunner ?? ProcessRunner.RunAsync;
        _lockFilePath = string.IsNullOrWhiteSpace(lockFilePath)
            ? Path.Combine(_logger.LogDirectory, ".backup.lock")
            : lockFilePath;
        _sameDriveChecker = sameDriveChecker ?? AreOnSameDrive;
    }

    public static bool IsValidTaskName(string? taskName)
    {
        if (string.IsNullOrWhiteSpace(taskName)) return false;
        var trimmed = taskName.Trim();
        return !trimmed.Contains('"') && !trimmed.Any(char.IsControl);
    }

    public static bool IsValidDayOfWeek(string? dayOfWeek) =>
        !string.IsNullOrWhiteSpace(dayOfWeek) && ValidDaysOfWeek.Contains(dayOfWeek.Trim());

    /// <summary>
    /// 단일 저장소 루트 또는 다중 저장소 상위 폴더에서 SVN 저장소(format 파일 + db 폴더 보유) 자동 탐색
    /// </summary>
    public static List<string> DiscoverRepositories(string rootPath)
    {
        var repos = new List<string>();
        if (string.IsNullOrWhiteSpace(rootPath))
            return repos;

        try
        {
            if (!Directory.Exists(rootPath))
                return repos;

            if (IsSvnRepository(rootPath))
            {
                repos.Add(rootPath);
                return repos;
            }

            foreach (var dir in Directory.GetDirectories(rootPath))
            {
                if (IsSvnRepository(dir))
                    repos.Add(dir);
            }
        }
        catch
        {
            // 분리 직전 드라이브나 접근 권한 제한 폴더에서 UI/백업 탐색이 크래시되지 않도록 안전 반환
        }

        return repos.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static bool IsSvnRepository(string path) =>
        File.Exists(Path.Combine(path, "format")) && Directory.Exists(Path.Combine(path, "db"));

    /// <summary>
    /// 백업 저장 경로(로컬 드라이브 문자 또는 UNC 공유 경로)의 루트 접근 가능 여부를 확인합니다.
    /// </summary>
    public static bool IsBackupDestinationAccessible(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;

        try
        {
            if (!Path.IsPathRooted(path)) return false;

            if (path.StartsWith(@"\\", StringComparison.Ordinal))
            {
                var root = Path.GetPathRoot(path);
                return !string.IsNullOrWhiteSpace(root) && Directory.Exists(root);
            }

            return DrivePowerService.IsPathOnAvailableDrive(path);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 원본 저장소와 다른 물리 드라이브 중 데이터 드라이브(비-C:)를 우선 선택해 안전한 백업 경로를 추천합니다.
    /// </summary>
    public static string? SuggestSafeBackupDestination(
        string? repoRoot,
        IEnumerable<string> readyDriveRoots,
        string folderName = "SVN_Backups")
    {
        var candidates = readyDriveRoots
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r.EndsWith("\\") ? r : r + "\\")
            .Where(r => !AreOnSameDrive(repoRoot, r))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(r => r.StartsWith("C:", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            .ThenBy(r => r, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (candidates.Count == 0) return null;
        return Path.Combine(candidates[0], folderName);
    }

    /// <summary>
    /// 원본 저장소와 백업 대상이 동일한 드라이브(파티션)인지 검사해 외장 SSD 자체 백업 실수를 방지합니다.
    /// </summary>
    public static bool AreOnSameDrive(string? sourcePath, string? destPath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || string.IsNullOrWhiteSpace(destPath))
            return false;

        try
        {
            var srcRoot = Path.GetPathRoot(Path.GetFullPath(sourcePath));
            var dstRoot = Path.GetPathRoot(Path.GetFullPath(destPath));
            if (string.IsNullOrWhiteSpace(srcRoot) || string.IsNullOrWhiteSpace(dstRoot))
                return false;

            return srcRoot.Equals(dstRoot, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private (FileStream? LockStream, bool Acquired) TryAcquireBackupLock()
    {
        // Mutex는 await 이후 다른 스레드에서 ReleaseMutex() 호출 시 ApplicationException이 발생할 수 있고
        // Session 0(SYSTEM)과 사용자 세션 간 권한 충돌 위험도 있어 스레드 친화성이 없는 잠금 파일을 사용
        string[] candidatePaths =
        [
            _lockFilePath,
            Path.Combine(Path.GetTempPath(), "NvmeSvnManager_backup.lock")
        ];

        foreach (var path in candidatePaths)
        {
            try
            {
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                return (stream, true);
            }
            catch (IOException)
            {
                // 다른 백업 작업이 동일 잠금 파일을 배타적으로 보유 중
                return (null, false);
            }
            catch (UnauthorizedAccessException)
            {
                // 현재 경로에 쓰기 권한이 없으면 임시 폴더 폴백 시도
            }
        }

        // 모든 잠금 파일 경로 생성이 불가능한 예외 환경에서는 백업 자체는 막지 않음
        return (null, true);
    }

    public async Task<(bool Ok, string Summary)> RunBackupAsync(AppConfig config)
    {
        // 수동 백업(UI)과 예약 백업(--run-backup)의 동시 중복 실행 방지
        var (backupLock, lockAcquired) = TryAcquireBackupLock();
        if (!lockAcquired)
        {
            var msg = "다른 백업 작업이 이미 실행 중입니다. 완료 후 다시 시도하세요.";
            _logger.Warn(msg);
            return (false, msg);
        }

        try
        {
            return await RunBackupInternalAsync(config);
        }
        finally
        {
            backupLock?.Dispose();
        }
    }

    private async Task<(bool Ok, string Summary)> RunBackupInternalAsync(AppConfig config)
    {
        var sw = Stopwatch.StartNew();

        // 1. 외장 드라이브 연결 및 경로 안전 검증 (빈 폴더 덮어쓰기 방지)
        if (!DrivePowerService.IsPathOnAvailableDrive(config.RepositoryRoot) || !Directory.Exists(config.RepositoryRoot))
        {
            var msg = $"원본 저장소 경로에 접근할 수 없습니다(외장 SSD 분리 여부 확인): {config.RepositoryRoot}";
            _logger.Error(msg);
            return (false, msg);
        }

        var svnAdminPath = config.ResolveSvnAdminPath();
        if (!File.Exists(svnAdminPath))
        {
            var msg = $"svnadmin.exe를 찾을 수 없습니다: {svnAdminPath}";
            _logger.Error(msg);
            return (false, msg);
        }

        if (string.IsNullOrWhiteSpace(config.BackupDestination))
        {
            var msg = "백업 저장 경로가 비어 있습니다.";
            _logger.Error(msg);
            return (false, msg);
        }

        if (!IsBackupDestinationAccessible(config.BackupDestination))
        {
            var msg = $"백업 대상 경로의 드라이브에 접근할 수 없습니다: {config.BackupDestination}";
            _logger.Error(msg);
            return (false, msg);
        }

        // 원본 외장 SSD와 동일한 드라이브로의 백업 차단
        if (_sameDriveChecker(config.RepositoryRoot, config.BackupDestination))
        {
            var msg = $"백업 저장 경로({config.BackupDestination})는 원본 외장 드라이브({config.RepositoryRoot})와 다른 물리 드라이브를 지정해야 합니다.";
            _logger.Error(msg);
            return (false, msg);
        }

        var repos = DiscoverRepositories(config.RepositoryRoot);
        if (repos.Count == 0)
        {
            var msg = $"백업할 SVN 저장소가 발견되지 않았습니다: {config.RepositoryRoot}";
            _logger.Warn(msg);
            return (false, msg);
        }

        string sessionDir;
        try
        {
            Directory.CreateDirectory(config.BackupDestination);
            var stamp = DateTime.Now.ToString(TimestampFormat);
            sessionDir = Path.Combine(config.BackupDestination, stamp);
            if (Directory.Exists(sessionDir))
            {
                // 동일 초 내 연속 백업 시 타임스탬프 포맷을 유지하기 위해 다음 초까지 대기
                await Task.Delay(1050);
                stamp = DateTime.Now.ToString(TimestampFormat);
                sessionDir = Path.Combine(config.BackupDestination, stamp);
            }
            Directory.CreateDirectory(sessionDir);
        }
        catch (Exception ex)
        {
            var msg = $"백업 폴더 생성 실패 ({config.BackupDestination}): {ex.Message}";
            _logger.Error(msg);
            return (false, msg);
        }

        int timeoutMs = Math.Clamp(config.BackupTimeoutMinutes, 5, 1440) * 60 * 1000;
        int successCount = 0;
        var failedRepos = new List<string>();

        foreach (var repoPath in repos)
        {
            var repoName = Path.GetFileName(repoPath.TrimEnd('\\', '/'));
            var destRepoPath = Path.Combine(sessionDir, repoName);

            _logger.Info($"hotcopy 시작: {repoName} → {destRepoPath}");
            var (code, output) = await _processRunner(
                svnAdminPath,
                $"hotcopy \"{repoPath}\" \"{destRepoPath}\"",
                timeoutMs,
                CancellationToken.None);

            if (code != 0)
            {
                failedRepos.Add(repoName);
                _logger.Error($"hotcopy 실패 ({repoName}, 코드 {code}): {output}");
                continue;
            }

            if (config.VerifyBackupAfterHotcopy)
            {
                _logger.Info($"무결성 검증 시작 (svnadmin verify): {repoName}");
                var (vCode, vOutput) = await _processRunner(
                    svnAdminPath,
                    $"verify -q \"{destRepoPath}\"",
                    timeoutMs,
                    CancellationToken.None);

                if (vCode != 0)
                {
                    failedRepos.Add($"{repoName}(verify실패)");
                    _logger.Error($"무결성 검증 실패 ({repoName}, 코드 {vCode}): {vOutput}");
                    continue;
                }
                _logger.Info($"무결성 검증 통과: {repoName}");
            }

            successCount++;
            _logger.Info($"hotcopy 완료: {repoName}");
        }

        // 실패/부분 실패 시 불완전한 폴더가 정상 백업 보존 개수 계산을 오염시키지 않도록 정리 또는 _FAILED 격리
        int pruned = 0;
        if (failedRepos.Count > 0)
        {
            try
            {
                if (successCount == 0 && Directory.Exists(sessionDir))
                {
                    Directory.Delete(sessionDir, recursive: true);
                    _logger.Warn($"전체 실패한 빈 백업 폴더 정리: {sessionDir}");
                }
                else if (Directory.Exists(sessionDir))
                {
                    var failedDir = $"{sessionDir}_FAILED";
                    Directory.Move(sessionDir, failedDir);
                    _logger.Warn($"부분 실패한 백업 폴더를 보존 대상에서 격리: {failedDir}");
                }
            }
            catch (Exception ex)
            {
                _logger.Warn($"실패 백업 폴더 격리 중 경고: {ex.Message}");
            }
        }
        else if (config.RetentionCount > 0)
        {
            // 모든 저장소 백업 성공 시에만 오래된 백업 보존 정리 수행
            var expired = GetExpiredBackupFolders(config.BackupDestination, config.RetentionCount);
            foreach (var oldDir in expired)
            {
                try
                {
                    Directory.Delete(oldDir, recursive: true);
                    pruned++;
                    _logger.Info($"보존 주기 초과 백업 삭제: {oldDir}");
                }
                catch (Exception ex)
                {
                    _logger.Warn($"오래된 백업 삭제 실패({oldDir}): {ex.Message}");
                }
            }
        }

        sw.Stop();
        bool allOk = failedRepos.Count == 0;
        var summary = allOk
            ? $"백업 성공: {successCount}개 저장소 ({sw.Elapsed.TotalSeconds:F1}초, 오래된 백업 {pruned}건 정리)"
            : $"백업 부분/전체 실패: 성공 {successCount}개, 실패 {failedRepos.Count}개 ({string.Join(", ", failedRepos)})";

        if (allOk) _logger.Info(summary);
        else _logger.Error(summary);

        return (allOk, summary);
    }

    public static List<string> GetExpiredBackupFolders(string backupDestination, int retentionCount)
    {
        if (retentionCount <= 0 || !Directory.Exists(backupDestination))
            return new List<string>();

        var validFolders = Directory.GetDirectories(backupDestination)
            .Select(dir => new
            {
                Path = dir,
                Name = Path.GetFileName(dir),
                Parsed = DateTime.TryParseExact(
                    Path.GetFileName(dir),
                    TimestampFormat,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var dt) ? dt : (DateTime?)null
            })
            .Where(x => x.Parsed.HasValue)
            .OrderByDescending(x => x.Parsed!.Value)
            .ToList();

        return validFolders
            .Skip(retentionCount)
            .Select(x => x.Path)
            .ToList();
    }

    public static string BuildSchTasksCreateArguments(AppConfig config, string exePath)
    {
        // schtasks /TR 내부에서 공백 포함 실행 경로가 안전하게 파싱되도록 \"로 이스케이프
        string tr = $"\\\"{exePath}\\\" --run-backup";
        string schedulePart = config.ScheduleFrequency.Equals("WEEKLY", StringComparison.OrdinalIgnoreCase)
            ? $"/SC WEEKLY /D {config.ScheduleDayOfWeek} /ST {config.ScheduleTime}"
            : $"/SC DAILY /ST {config.ScheduleTime}";

        // 로그오프 상태에서도 무인 예약 백업이 실행되도록 옵션에 따라 SYSTEM 계정 지정
        string ruPart = config.RunScheduleAsSystem ? " /RU \"SYSTEM\"" : "";
        return $"/Create /TN \"{config.TaskName}\" /TR \"{tr}\" {schedulePart}{ruPart} /RL HIGHEST /F";
    }

    public static (string Summary, bool IsRegistered) ParseScheduleSummary(string schtasksOutput, string taskName)
    {
        if (string.IsNullOrWhiteSpace(schtasksOutput) || schtasksOutput.Trim() == "미등록")
            return ("미등록", false);

        string? nextRun = null;
        string? status = null;

        foreach (var rawLine in schtasksOutput.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (nextRun == null)
            {
                var m = Regex.Match(line, @"^(?:다음 실행 시간|Next Run Time)\s*:\s*(.+)$", RegexOptions.IgnoreCase);
                if (m.Success) nextRun = m.Groups[1].Value.Trim();
            }
            if (status == null)
            {
                var m = Regex.Match(line, @"^(?:상태|Status)\s*:\s*(.+)$", RegexOptions.IgnoreCase);
                if (m.Success) status = m.Groups[1].Value.Trim();
            }
        }

        if (!string.IsNullOrEmpty(nextRun))
        {
            var statusSuffix = string.IsNullOrEmpty(status) ? "" : $" ({status})";
            return ($"등록됨 · 다음 실행: {nextRun}{statusSuffix}", true);
        }

        return ($"등록됨 ({taskName})", true);
    }

    public async Task<(bool Ok, string Log)> RegisterScheduleAsync(AppConfig config)
    {
        if (!IsValidTaskName(config.TaskName))
            return (false, "작업 스케줄러 이름이 올바르지 않습니다.");

        var exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            return (false, "현재 실행 파일 경로를 확인할 수 없습니다.");

        if (!TimeSpan.TryParseExact(config.ScheduleTime, @"hh\:mm", CultureInfo.InvariantCulture, out _))
            return (false, "스케줄 시간 형식이 올바르지 않습니다 (예: 03:00).");

        if (config.ScheduleFrequency.Equals("WEEKLY", StringComparison.OrdinalIgnoreCase) &&
            !IsValidDayOfWeek(config.ScheduleDayOfWeek))
            return (false, "주간 스케줄 요일 값이 올바르지 않습니다 (MON~SUN).");

        string args = BuildSchTasksCreateArguments(config, exePath);
        var (code, output) = await _processRunner("schtasks.exe", args, 120_000, CancellationToken.None);

        string accountLabel = config.RunScheduleAsSystem ? "SYSTEM 무인 실행" : "현재 사용자";
        return code == 0
            ? (true, $"작업 스케줄러 등록 완료 ({config.TaskName} / {config.ScheduleFrequency} {config.ScheduleTime} / {accountLabel})")
            : (false, $"작업 스케줄러 등록 실패 (코드 {code}): {output}");
    }

    public async Task<(bool Ok, string Log)> DeleteScheduleAsync(string taskName)
    {
        if (!IsValidTaskName(taskName))
            return (false, "작업 스케줄러 이름이 올바르지 않습니다.");

        var (code, output) = await _processRunner("schtasks.exe", $"/Delete /TN \"{taskName}\" /F", 120_000, CancellationToken.None);
        return code == 0
            ? (true, $"작업 스케줄러 '{taskName}' 삭제 완료")
            : (false, $"작업 스케줄러 삭제 실패 (코드 {code}): {output}");
    }

    public async Task<string> QueryScheduleStatusAsync(string taskName)
    {
        if (!IsValidTaskName(taskName)) return "미등록";

        var (code, output) = await _processRunner("schtasks.exe", $"/Query /TN \"{taskName}\" /FO LIST", 120_000, CancellationToken.None);
        if (code != 0) return "미등록";
        return output;
    }
}
