using NvmeSvnManager.Models;
using NvmeSvnManager.Services;
using Xunit;

namespace NvmeSvnManager.Tests;

/// <summary>
/// GitHub Actions windows-latest(단일 C: 드라이브) 환경에서도 동일하게 동작하도록
/// 모든 임시 경로를 Path.GetTempPath() 하위에 생성하고 모킹된 실행기/동일드라이브 검사를 주입하는 서비스 워크플로 테스트
/// </summary>
public class ServiceWorkflowTests : IDisposable
{
    private readonly string _baseDir;
    private readonly string _fakeSvnAdminPath;
    private readonly string _fakeSvnServePath;

    public ServiceWorkflowTests()
    {
        _baseDir = Path.Combine(Path.GetTempPath(), $"NvmeSvnWorkflow_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_baseDir);

        _fakeSvnAdminPath = Path.Combine(_baseDir, "svnadmin.exe");
        _fakeSvnServePath = Path.Combine(_baseDir, "svnserve.exe");
        File.WriteAllText(_fakeSvnAdminPath, "stub");
        File.WriteAllText(_fakeSvnServePath, "stub");
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_baseDir))
                Directory.Delete(_baseDir, recursive: true);
        }
        catch { }
    }

    private static string CreateFakeRepo(string rootDir, string name)
    {
        var repoPath = Path.Combine(rootDir, name);
        Directory.CreateDirectory(Path.Combine(repoPath, "db"));
        Directory.CreateDirectory(Path.Combine(repoPath, "conf"));
        File.WriteAllText(Path.Combine(repoPath, "format"), "5");
        return repoPath;
    }

    // ===== AppLogger 테스트 =====

    [Fact]
    public void AppLogger_WritesLogRaisesEventAndRotatesWhenExceedingLimit()
    {
        var logger = new AppLogger(Path.Combine(_baseDir, "logtest"), maxFileBytes: 120);
        var captured = new List<string>();
        logger.OnLogWritten += line => captured.Add(line);

        logger.Info(new string('A', 90));
        logger.Warn(new string('B', 90));
        logger.Error("rotate-check");

        Assert.Equal(3, captured.Count);
        Assert.Contains("[INFO]", captured[0]);
        Assert.Contains("[WARN]", captured[1]);
        Assert.Contains("[ERROR]", captured[2]);
        Assert.True(File.Exists(logger.LogFilePath));
        Assert.True(File.Exists(logger.LogFilePath + ".bak"));
    }

    // ===== BackupSchedulerService 테스트 =====

    [Fact]
    public async Task RunBackupAsync_SucceedsAndPrunesOnlyExpiredTimestampFolders()
    {
        var repoRoot = Path.Combine(_baseDir, "repos_ok");
        CreateFakeRepo(repoRoot, "RepoA");
        CreateFakeRepo(repoRoot, "RepoB");

        var backupDest = Path.Combine(_baseDir, "bak_ok");
        Directory.CreateDirectory(backupDest);
        var old1 = Path.Combine(backupDest, "20260101_030000");
        var old2 = Path.Combine(backupDest, "20260102_030000");
        var manual = Path.Combine(backupDest, "ManualKeep");
        Directory.CreateDirectory(old1);
        Directory.CreateDirectory(old2);
        Directory.CreateDirectory(manual);

        var commands = new List<string>();
        var logger = new AppLogger(Path.Combine(_baseDir, "logs_ok"));
        var svc = new BackupSchedulerService(
            logger,
            processRunner: (file, args, _, _) =>
            {
                commands.Add($"{file} {args}");
                return Task.FromResult((0, "ok"));
            },
            lockFilePath: Path.Combine(_baseDir, "ok.lock"),
            sameDriveChecker: (_, _) => false);

        var cfg = new AppConfig
        {
            RepositoryRoot = repoRoot,
            BackupDestination = backupDest,
            SvnAdminPath = _fakeSvnAdminPath,
            RetentionCount = 2,
            VerifyBackupAfterHotcopy = true
        };

        var (ok, summary) = await svc.RunBackupAsync(cfg);

        Assert.True(ok);
        Assert.Contains("백업 성공: 2개 저장소", summary);
        Assert.Equal(4, commands.Count);
        Assert.False(Directory.Exists(old1));
        Assert.True(Directory.Exists(old2));
        Assert.True(Directory.Exists(manual));
    }

    [Fact]
    public async Task RunBackupAsync_WhenAllFail_BlocksPruningAndRemovesEmptySessionDir()
    {
        var repoRoot = Path.Combine(_baseDir, "repos_fail");
        CreateFakeRepo(repoRoot, "RepoFail");

        var backupDest = Path.Combine(_baseDir, "bak_fail");
        Directory.CreateDirectory(backupDest);
        var oldBackup = Path.Combine(backupDest, "20260101_030000");
        Directory.CreateDirectory(oldBackup);

        var svc = new BackupSchedulerService(
            new AppLogger(Path.Combine(_baseDir, "logs_fail")),
            processRunner: (_, _, _, _) => Task.FromResult((1, "hotcopy failed")),
            lockFilePath: Path.Combine(_baseDir, "fail.lock"),
            sameDriveChecker: (_, _) => false);

        var cfg = new AppConfig
        {
            RepositoryRoot = repoRoot,
            BackupDestination = backupDest,
            SvnAdminPath = _fakeSvnAdminPath,
            RetentionCount = 1
        };

        var (ok, summary) = await svc.RunBackupAsync(cfg);

        Assert.False(ok);
        Assert.Contains("실패", summary);
        Assert.True(Directory.Exists(oldBackup));
        Assert.Single(Directory.GetDirectories(backupDest));
    }

    [Fact]
    public async Task RunBackupAsync_WhenPartialOrVerifyFails_QuarantinesAsFailedAndBlocksPruning()
    {
        var repoRoot = Path.Combine(_baseDir, "repos_partial");
        CreateFakeRepo(repoRoot, "RepoGood");
        CreateFakeRepo(repoRoot, "RepoBadVerify");

        var backupDest = Path.Combine(_baseDir, "bak_partial");
        Directory.CreateDirectory(backupDest);
        var oldBackup = Path.Combine(backupDest, "20260101_030000");
        Directory.CreateDirectory(oldBackup);

        var svc = new BackupSchedulerService(
            new AppLogger(Path.Combine(_baseDir, "logs_partial")),
            processRunner: (_, args, _, _) =>
            {
                if (args.StartsWith("verify") && args.Contains("RepoBadVerify"))
                    return Task.FromResult((1, "checksum error"));
                return Task.FromResult((0, "ok"));
            },
            lockFilePath: Path.Combine(_baseDir, "partial.lock"),
            sameDriveChecker: (_, _) => false);

        var cfg = new AppConfig
        {
            RepositoryRoot = repoRoot,
            BackupDestination = backupDest,
            SvnAdminPath = _fakeSvnAdminPath,
            RetentionCount = 1,
            VerifyBackupAfterHotcopy = true
        };

        var (ok, summary) = await svc.RunBackupAsync(cfg);

        Assert.False(ok);
        Assert.Contains("RepoBadVerify(verify실패)", summary);
        Assert.True(Directory.Exists(oldBackup));
        Assert.Contains(Directory.GetDirectories(backupDest), d => d.EndsWith("_FAILED"));
    }

    [Fact]
    public async Task RunBackupAsync_FileLockPreventsConcurrentRunAndReleasesAcrossAwait()
    {
        var repoRoot = Path.Combine(_baseDir, "repos_lock");
        CreateFakeRepo(repoRoot, "Repo1");

        var started = new TaskCompletionSource<bool>();
        var release = new TaskCompletionSource<bool>();
        var svc = new BackupSchedulerService(
            new AppLogger(Path.Combine(_baseDir, "logs_lock")),
            processRunner: async (_, _, _, _) =>
            {
                started.TrySetResult(true);
                await release.Task;
                return (0, "ok");
            },
            lockFilePath: Path.Combine(_baseDir, "concurrent.lock"),
            sameDriveChecker: (_, _) => false);

        var cfg = new AppConfig
        {
            RepositoryRoot = repoRoot,
            BackupDestination = Path.Combine(_baseDir, "bak_lock"),
            SvnAdminPath = _fakeSvnAdminPath
        };

        var firstTask = svc.RunBackupAsync(cfg);
        await started.Task;

        // 첫 백업이 await 대기 중일 때 두 번째 백업은 잠금 파일로 즉시 차단되어야 함
        var second = await svc.RunBackupAsync(cfg);
        Assert.False(second.Ok);
        Assert.Contains("이미 실행 중", second.Summary);

        release.SetResult(true);
        var first = await firstTask;
        Assert.True(first.Ok);

        // 첫 백업 종료 후 잠금이 정상 해제되어 세 번째 백업은 성공해야 함
        var third = await svc.RunBackupAsync(cfg);
        Assert.True(third.Ok);
    }

    [Fact]
    public async Task ScheduleMethods_ValidateInputsAndInvokeSchTasks()
    {
        var calls = new List<string>();
        var svc = new BackupSchedulerService(
            new AppLogger(Path.Combine(_baseDir, "logs_sched")),
            processRunner: (_, args, _, _) =>
            {
                calls.Add(args);
                return Task.FromResult((0, "SUCCESS"));
            });

        Assert.False((await svc.RegisterScheduleAsync(new AppConfig { TaskName = "Bad\"Name" })).Ok);
        Assert.False((await svc.RegisterScheduleAsync(new AppConfig { TaskName = "OkTask", ScheduleTime = "25:99" })).Ok);
        Assert.False((await svc.RegisterScheduleAsync(new AppConfig
        {
            TaskName = "OkTask",
            ScheduleFrequency = "WEEKLY",
            ScheduleDayOfWeek = "INVALID",
            ScheduleTime = "03:00"
        })).Ok);

        var okWeekly = await svc.RegisterScheduleAsync(new AppConfig
        {
            TaskName = "OkTask",
            ScheduleFrequency = "WEEKLY",
            ScheduleDayOfWeek = "FRI",
            ScheduleTime = "04:30"
        });
        Assert.True(okWeekly.Ok);
        Assert.Contains(calls, c => c.Contains("/SC WEEKLY /D FRI /ST 04:30"));

        Assert.Equal("SUCCESS", await svc.QueryScheduleStatusAsync("OkTask"));
        Assert.True((await svc.DeleteScheduleAsync("OkTask")).Ok);
    }

    // ===== SvnServiceManager 테스트 =====

    private sealed class FakeSvnServiceManager : SvnServiceManager
    {
        public bool ExistsResult { get; set; }
        public FakeSvnServiceManager(Func<string, string, int, CancellationToken, Task<(int, string)>> runner) : base(runner) { }
        public override bool ServiceExists(string serviceName) => ExistsResult;
        public override Task<(bool Ok, string Log)> StartAsync(string serviceName) => Task.FromResult((true, "started"));
        public override Task<(bool Ok, string Log)> StopAsync(string serviceName) => Task.FromResult((true, "stopped"));
    }

    [Fact]
    public async Task RegisterAsync_CreatesNewAndUpdatesExistingServiceAndValidatesPort()
    {
        var calls = new List<string>();
        var mgr = new FakeSvnServiceManager((file, args, _, _) =>
        {
            calls.Add($"{file} {args}");
            return Task.FromResult((0, "ok"));
        });

        var repoRoot = Path.Combine(_baseDir, "svn_root");
        Directory.CreateDirectory(repoRoot);

        Assert.False((await mgr.RegisterAsync("NvmeSvn", _fakeSvnServePath, repoRoot, 70000, true)).Ok);

        mgr.ExistsResult = false;
        Assert.True((await mgr.RegisterAsync("NvmeSvn", _fakeSvnServePath, repoRoot, 3690, true)).Ok);
        Assert.Contains(calls, c => c.StartsWith("sc.exe create") && c.Contains("--service"));
        Assert.Contains(calls, c => c.StartsWith("sc.exe failure "));
        Assert.Contains(calls, c => c.StartsWith("sc.exe failureflag "));
        Assert.Contains(calls, c => c.StartsWith("netsh advfirewall firewall add rule"));

        calls.Clear();
        mgr.ExistsResult = true;
        Assert.True((await mgr.RegisterAsync("NvmeSvn", _fakeSvnServePath, repoRoot, 3691, false)).Ok);
        Assert.Contains(calls, c => c.StartsWith("sc.exe config") && c.Contains("--listen-port 3691"));
    }

    [Fact]
    public async Task CreateRepositoryAsync_BlocksPathTraversalAndPreservesDocComments()
    {
        var repoRoot = Path.Combine(_baseDir, "create_root");
        Directory.CreateDirectory(repoRoot);

        var mgr = new SvnServiceManager((_, args, _, _) =>
        {
            var start = args.IndexOf('"') + 1;
            var end = args.LastIndexOf('"');
            var target = args[start..end];
            var confDir = Path.Combine(target, "conf");
            Directory.CreateDirectory(confDir);
            File.WriteAllText(Path.Combine(confDir, "svnserve.conf"), """
[general]
### password-db option controls the location of the password database.
# anon-access = read
# auth-access = write
# password-db = passwd
""");
            return Task.FromResult((0, "created"));
        });

        Assert.False((await mgr.CreateRepositoryAsync(_fakeSvnAdminPath, repoRoot, "..")).Ok);
        Assert.False((await mgr.CreateRepositoryAsync(_fakeSvnAdminPath, repoRoot, ".")).Ok);
        Assert.False((await mgr.CreateRepositoryAsync(_fakeSvnAdminPath, repoRoot, "bad.")).Ok);

        var res = await mgr.CreateRepositoryAsync(_fakeSvnAdminPath, repoRoot, "MyRepo", applySecureDefaults: true);
        Assert.True(res.Ok);

        var conf = File.ReadAllText(Path.Combine(repoRoot, "MyRepo", "conf", "svnserve.conf"));
        Assert.Contains("### password-db option controls the location of the password database.", conf);
        Assert.Contains("anon-access = none", conf);
        Assert.Contains("auth-access = write", conf);
        Assert.Contains("password-db = passwd", conf);
    }

    // ===== StartupTaskService 테스트 =====

    [Fact]
    public async Task StartupTaskService_HandlesEnableDisableAlreadyDisabledAndInvalidName()
    {
        int queryCode = 1;
        int deleteCode = 1;
        var svc = new StartupTaskService((_, args, _, _) =>
        {
            if (args.StartsWith("/Delete")) return Task.FromResult((deleteCode, "not found"));
            if (args.StartsWith("/Query")) return Task.FromResult((queryCode, ""));
            return Task.FromResult((0, "ok"));
        });

        Assert.False((await svc.EnableAutoStartAsync("Bad\"Task")).Ok);
        Assert.False((await svc.DisableAutoStartAsync("")).Ok);
        Assert.False(await svc.IsAutoStartEnabledAsync("Bad\"Task"));

        Assert.True((await svc.EnableAutoStartAsync("NvmeAutoStart")).Ok);
        Assert.True((await svc.DisableAutoStartAsync("NvmeAutoStart")).Ok);

        queryCode = 0;
        Assert.True(await svc.IsAutoStartEnabledAsync("NvmeAutoStart"));
        Assert.False((await svc.DisableAutoStartAsync("NvmeAutoStart")).Ok);
    }
}
