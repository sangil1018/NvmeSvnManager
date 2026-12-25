using NvmeSvnManager.Models;
using NvmeSvnManager.Services;
using NvmeSvnManager.UI;
using Xunit;

namespace NvmeSvnManager.Tests;

public class CoreLogicTests
{
    [Fact]
    public void ParsePowerCfgDisabled_ReturnsTrueWhenBothAcAndDcAreZero()
    {
        string sampleKo = """
전원 설정 GUID: 48e6b7a6-50f5-4782-a5d4-53bb8f07e226  (USB 선택적 절전 모드 설정)
  가능한 설정 인덱스: 000
  가능한 설정 인덱스: 001
  현재 AC 전원 설정 인덱스: 0x00000000
  현재 DC 전원 설정 인덱스: 0x00000000
""";
        Assert.True(DrivePowerService.ParsePowerCfgDisabled(sampleKo));
    }

    [Fact]
    public void ParsePowerCfgDisabled_ReturnsFalseWhenAcOrDcEnabled()
    {
        string sampleEn = """
Power Setting GUID: 48e6b7a6-50f5-4782-a5d4-53bb8f07e226
  Current AC Power Setting Index: 0x00000000
  Current DC Power Setting Index: 0x00000001
""";
        Assert.False(DrivePowerService.ParsePowerCfgDisabled(sampleEn));
    }

    [Fact]
    public void ParsePowerCfgDisabled_HandlesDiskIdleKoreanOutput()
    {
        string diskIdleKo = """
전원 구성표 GUID: 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c  (고성능)
  하위 그룹 GUID: 0012ee47-9041-4b5d-9b77-535fba8b1442  (하드 디스크)
    전원 설정 GUID: 6738e2c4-e8a5-4a42-b16a-e040e769756e  (다음 시간 이후에 하드 디스크 끄기)
      가능한 최소 설정: 0x00000000
      가능한 최대 설정: 0xffffffff
      가능한 설정 증가: 0x00000001
    현재 AC 전원 설정 색인: 0x00000000
    현재 DC 전원 설정 색인: 0x00000000
""";
        Assert.True(DrivePowerService.ParsePowerCfgDisabled(diskIdleKo));
    }

    [Theory]
    [InlineData("USB", @"USBSTOR\DISK&VEN_SAMSUNG", "External hard disk media", 7, true)]
    [InlineData("SCSI", @"SCSI\DISK&VEN_NVME&PROD_SSD", "Fixed hard disk media", 7, true)] // 20Gbps UASP NVMe 인클로저
    [InlineData("SCSI", @"SCSI\DISK&VEN_GENERIC", "External hard disk media", null, true)]
    [InlineData("SCSI", @"SCSI\DISK&VEN_NVME&PROD_970EVO", "Fixed hard disk media", 17, false)] // 내장 NVMe
    [InlineData("IDE", @"IDE\DISKST4000", "Fixed hard disk media", 11, false)] // 내장 SATA
    public void IsUsbDisk_DetectsUaspNvmeAndExcludesInternalDrives(
        string iface, string pnp, string mediaType, int? busType, bool expected)
    {
        Assert.Equal(expected, DrivePowerService.IsUsbDisk(iface, pnp, mediaType, busType));
    }

    [Theory]
    [InlineData("s", "S:")]
    [InlineData(@"S:\", "S:")]
    [InlineData(" z: ", "Z:")]
    [InlineData("12", null)]
    public void NormalizeDriveLetter_HandlesVariants(string input, string? expected)
    {
        Assert.Equal(expected, DrivePowerService.NormalizeDriveLetter(input));
    }

    [Fact]
    public void ValidateRepoRoot_RejectsBareDriveRoot()
    {
        var (valid, _, _) = SvnServiceManager.ValidateRepoRoot(@"S:\");
        Assert.False(valid);
        var (validNoSlash, _, _) = SvnServiceManager.ValidateRepoRoot(@"S:");
        Assert.False(validNoSlash);

        var (valid2, clean2, _) = SvnServiceManager.ValidateRepoRoot(@"S:\Repositories");
        Assert.True(valid2);
        Assert.Equal(@"S:\Repositories", clean2);
    }

    [Fact]
    public void BuildScCreateArguments_UsesServiceFlagAndTcpipDependency()
    {
        var args = SvnServiceManager.BuildScCreateArguments(
            "NvmeSvnServer",
            @"C:\Program Files\Subversion\bin\svnserve.exe",
            @"S:\Repositories",
            3690);

        Assert.Contains("--service", args);
        Assert.DoesNotContain(" -d ", args);
        Assert.Contains("start= delayed-auto", args);
        Assert.Contains("depend= Tcpip", args);
        Assert.Contains("--listen-port 3690", args);
        Assert.Contains("binPath= \"\\\"C:\\Program Files\\Subversion\\bin\\svnserve.exe\\\" --service -r \\\"S:\\Repositories\\\" --listen-port 3690\"", args);
    }

    [Fact]
    public void BuildScConfigAndFailureArguments_IncludeDelayedAutoAndRecovery()
    {
        var configArgs = SvnServiceManager.BuildScConfigArguments(
            "NvmeSvnServer",
            @"C:\Program Files\Subversion\bin\svnserve.exe",
            @"S:\Repositories",
            3691);

        Assert.StartsWith("config \"NvmeSvnServer\"", configArgs);
        Assert.Contains("--service", configArgs);
        Assert.Contains("start= delayed-auto", configArgs);
        Assert.Contains("--listen-port 3691", configArgs);

        var failArgs = SvnServiceManager.BuildScFailureArguments("NvmeSvnServer");
        Assert.Contains("failure \"NvmeSvnServer\"", failArgs);
        Assert.Contains("actions= restart/10000/restart/30000/restart/60000", failArgs);
    }

    [Fact]
    public void BuildFirewallAddArguments_RestrictsProfileToPrivateAndDomain()
    {
        var args = SvnServiceManager.BuildFirewallAddArguments("NVMeSVN_Test_TCP_3690", 3690);
        Assert.Contains("profile=private,domain", args);
        Assert.Contains("localport=3690", args);
    }

    [Fact]
    public void ApplySecureSvnServeConf_DisablesAnonymousAndWritesUtf8NoBom()
    {
        var tempRepo = Path.Combine(Path.GetTempPath(), "NvmeSvnConf_" + Guid.NewGuid().ToString("N"));
        try
        {
            var confDir = Path.Combine(tempRepo, "conf");
            Directory.CreateDirectory(confDir);
            var confPath = Path.Combine(confDir, "svnserve.conf");
            File.WriteAllText(confPath, """
[general]
# anon-access = read
# auth-access = write
# password-db = passwd
realm = My Repo

[sasl]
# use-sasl = true
""");

            var (ok, _) = SvnServiceManager.ApplySecureSvnServeConf(tempRepo);
            Assert.True(ok);

            // UTF-8 BOM(EF BB BF)이 없어야 svnserve 파서가 정상 동작함
            var rawBytes = File.ReadAllBytes(confPath);
            Assert.False(rawBytes.Length >= 3 && rawBytes[0] == 0xEF && rawBytes[1] == 0xBB && rawBytes[2] == 0xBF);

            var content = File.ReadAllText(confPath);
            Assert.Contains("anon-access = none", content);
            Assert.Contains("auth-access = write", content);
            Assert.Contains("password-db = passwd", content);
            Assert.Contains("realm = My Repo", content);
        }
        finally
        {
            if (Directory.Exists(tempRepo)) Directory.Delete(tempRepo, true);
        }
    }

    [Theory]
    [InlineData(@"S:\Repositories", @"S:\Backups", true)]
    [InlineData(@"s:\repos", @"S:\SVN_Backups", true)]
    [InlineData(@"S:\Repositories", @"D:\SVN_Backups", false)]
    public void AreOnSameDrive_BlocksSameDriveBackupDestination(string src, string dst, bool expected)
    {
        Assert.Equal(expected, BackupSchedulerService.AreOnSameDrive(src, dst));
    }

    [Fact]
    public void BuildSchTasksCreateArguments_AppliesSystemAccountAccordingToConfig()
    {
        var cfgSystem = new AppConfig
        {
            TaskName = "NvmeSvnManager_AutoBackup",
            ScheduleFrequency = "DAILY",
            ScheduleTime = "03:00",
            RunScheduleAsSystem = true
        };
        var argsSystem = BackupSchedulerService.BuildSchTasksCreateArguments(cfgSystem, @"D:\Tools\NvmeSvnManager.exe");
        Assert.Contains("/RU \"SYSTEM\"", argsSystem);
        Assert.Contains("/RL HIGHEST", argsSystem);
        Assert.Contains("--run-backup", argsSystem);

        cfgSystem.RunScheduleAsSystem = false;
        var argsUser = BackupSchedulerService.BuildSchTasksCreateArguments(cfgSystem, @"D:\Tools\NvmeSvnManager.exe");
        Assert.DoesNotContain("/RU \"SYSTEM\"", argsUser);
    }

    [Fact]
    public void StartupTaskService_BuildsOnLogonMinimizedArguments()
    {
        var args = StartupTaskService.BuildAutoStartCreateArguments(
            "NvmeSvnManager_AutoStart",
            @"D:\My Tools\NvmeSvnManager.exe");

        Assert.Contains("/SC ONLOGON", args);
        Assert.Contains("/RL HIGHEST", args);
        Assert.Contains("--minimized", args);
        Assert.Contains("/TN \"NvmeSvnManager_AutoStart\"", args);
    }

    [Fact]
    public void DiscoverRepositories_FindsMultipleReposAndIgnoresNonRepos()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "NvmeSvnTest_" + Guid.NewGuid().ToString("N"));
        try
        {
            var repoA = Path.Combine(tempRoot, "RepoA");
            Directory.CreateDirectory(Path.Combine(repoA, "db"));
            File.WriteAllText(Path.Combine(repoA, "format"), "5");

            var nonRepo = Path.Combine(tempRoot, "Notes");
            Directory.CreateDirectory(nonRepo);

            var found = BackupSchedulerService.DiscoverRepositories(tempRoot);
            Assert.Single(found);
            Assert.Equal(repoA, found[0]);
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
        }
    }

    [Fact]
    public void GetExpiredBackupFolders_PrunesOnlyOldestValidTimestamps()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "NvmeBackupRet_" + Guid.NewGuid().ToString("N"));
        try
        {
            var stamps = new[] { "20261220_030000", "20261221_030000", "20261222_030000" };
            foreach (var s in stamps) Directory.CreateDirectory(Path.Combine(tempRoot, s));
            // 사용자가 수동으로 둔 일반 폴더는 절대 삭제 대상에 포함되면 안 됨
            Directory.CreateDirectory(Path.Combine(tempRoot, "ManualKeep"));

            var expired = BackupSchedulerService.GetExpiredBackupFolders(tempRoot, retentionCount: 2);
            Assert.Single(expired);
            Assert.EndsWith("20261220_030000", expired[0]);
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
        }
    }

    [Fact]
    public void AppConfig_RoundTripSaveAndLoad()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"config_{Guid.NewGuid():N}.json");
        try
        {
            var cfg = new AppConfig
            {
                Port = 4690,
                RetentionCount = 14,
                ScheduleFrequency = "WEEKLY",
                FirewallProfile = "private",
                SecureNewRepoDefaults = false,
                BackupTimeoutMinutes = 90,
                VerifyBackupAfterHotcopy = true,
                RunScheduleAsSystem = false,
                AutoRecoverServiceOnReconnect = false,
                StartWithWindows = true
            };
            cfg.Save(tempFile);

            var loaded = AppConfig.Load(tempFile);
            Assert.Equal(4690, loaded.Port);
            Assert.Equal(14, loaded.RetentionCount);
            Assert.Equal("WEEKLY", loaded.ScheduleFrequency);
            Assert.Equal("private", loaded.FirewallProfile);
            Assert.False(loaded.SecureNewRepoDefaults);
            Assert.Equal(90, loaded.BackupTimeoutMinutes);
            Assert.True(loaded.VerifyBackupAfterHotcopy);
            Assert.False(loaded.RunScheduleAsSystem);
            Assert.False(loaded.AutoRecoverServiceOnReconnect);
            Assert.True(loaded.StartWithWindows);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Theory]
    [InlineData("NvmeSvnServer", true)]
    [InlineData("My_SVN-01", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("Bad\"Name", false)]
    [InlineData("Bad/Name", false)]
    [InlineData(@"Bad\Name", false)]
    public void ValidateServiceName_RejectsInvalidAndAcceptsValidNames(string name, bool expectedValid)
    {
        var (valid, _, _) = SvnServiceManager.ValidateServiceName(name);
        Assert.Equal(expectedValid, valid);
    }

    [Theory]
    [InlineData("ProjectA", true)]
    [InlineData("team-repo_1", true)]
    [InlineData("", false)]
    [InlineData(".", false)]
    [InlineData("..", false)]
    [InlineData("bad/name", false)]
    [InlineData("bad:name", false)]
    public void ValidateRepositoryName_RejectsDotTraversalAndInvalidChars(string name, bool expectedValid)
    {
        var (valid, _, _) = SvnServiceManager.ValidateRepositoryName(name);
        Assert.Equal(expectedValid, valid);
    }

    [Fact]
    public void BuildSvnUrl_FormatsStandardAndEncodedNames()
    {
        Assert.Equal("svn://127.0.0.1:3690/ProjectA", SvnServiceManager.BuildSvnUrl(3690, "ProjectA"));
        Assert.Equal("svn://127.0.0.1:4690/My%20Repo", SvnServiceManager.BuildSvnUrl(4690, "My Repo"));
        Assert.Equal("svn://127.0.0.1:3690/", SvnServiceManager.BuildSvnUrl(3690, ""));
    }

    [Theory]
    [InlineData("E:", "S:", true)]
    [InlineData("C:", "S:", false)]
    [InlineData("S:", "S:", false)]
    [InlineData("E:", "D:", false)]
    [InlineData("12", "S:", false)]
    public void ValidateDriveLetterChange_BlocksSystemAndDuplicateAndSameLetter(string cur, string tgt, bool expectedValid)
    {
        var existing = new[] { @"C:\", @"D:\", @"E:\" };
        var (valid, _, _, _) = DrivePowerService.ValidateDriveLetterChange(cur, tgt, existing);
        Assert.Equal(expectedValid, valid);
    }

    [Fact]
    public void ParseScheduleSummary_ParsesKoreanAndEnglishSchtasksOutput()
    {
        var (unreg, isReg0) = BackupSchedulerService.ParseScheduleSummary("미등록", "MyTask");
        Assert.False(isReg0);
        Assert.Equal("미등록", unreg);

        string ko = """
폴더: \
호스트 이름:     DEV-PC
작업 이름:       \NvmeSvnManager_AutoBackup
다음 실행 시간:  2026-12-26 오전 3:00:00
상태:            준비
""";
        var (sumKo, isRegKo) = BackupSchedulerService.ParseScheduleSummary(ko, "NvmeSvnManager_AutoBackup");
        Assert.True(isRegKo);
        Assert.Contains("2026-12-26 오전 3:00:00", sumKo);
        Assert.Contains("준비", sumKo);

        string en = """
TaskName:      \NvmeSvnManager_AutoBackup
Next Run Time: 12/26/2026 3:00:00 AM
Status:        Ready
""";
        var (sumEn, isRegEn) = BackupSchedulerService.ParseScheduleSummary(en, "NvmeSvnManager_AutoBackup");
        Assert.True(isRegEn);
        Assert.Contains("12/26/2026 3:00:00 AM", sumEn);
        Assert.Contains("Ready", sumEn);
    }

    [Fact]
    public void IsBackupDestinationAccessible_HandlesDriveAndUncPaths()
    {
        Assert.False(BackupSchedulerService.IsBackupDestinationAccessible(""));
        Assert.False(BackupSchedulerService.IsBackupDestinationAccessible("relative\\backups"));
        // 현재 실행 중인 임시 폴더의 드라이브는 접근 가능해야 함
        Assert.True(BackupSchedulerService.IsBackupDestinationAccessible(Path.GetTempPath()));
        // 존재하지 않는 드라이브/UNC 공유는 false
        Assert.False(BackupSchedulerService.IsBackupDestinationAccessible(@"\\nonexistent-host-xyz\share\backups"));
    }

    [Fact]
    public void AppConfig_MergeExternalBackupStatus_PreservesNewerHeadlessResult()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"config_merge_{Guid.NewGuid():N}.json");
        try
        {
            var onDisk = new AppConfig
            {
                LastBackupTime = "2026-12-25 03:00:10",
                LastBackupStatus = "성공"
            };
            onDisk.Save(tempFile);

            var inMemory = new AppConfig
            {
                LastBackupTime = "2026-12-24 03:00:05",
                LastBackupStatus = "실패"
            };

            Assert.True(inMemory.MergeExternalBackupStatus(tempFile));
            Assert.Equal("2026-12-25 03:00:10", inMemory.LastBackupTime);
            Assert.Equal("성공", inMemory.LastBackupStatus);

            // 메모리가 더 최신이면 덮어쓰지 않아야 함
            inMemory.LastBackupTime = "2026-12-26 03:00:00";
            inMemory.LastBackupStatus = "실패";
            Assert.False(inMemory.MergeExternalBackupStatus(tempFile));
            Assert.Equal("2026-12-26 03:00:00", inMemory.LastBackupTime);
            Assert.Equal("실패", inMemory.LastBackupStatus);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void UiTheme_CreateAppIcon_CreatesValidDisposableIcon()
    {
        using var icon = UiTheme.CreateAppIcon();
        Assert.NotNull(icon);
        Assert.True(icon.Width > 0 && icon.Height > 0);
    }

    [Fact]
    public void AppConfig_DefaultsToEasyMode_AndRoundTripsUiMode()
    {
        var defaults = new AppConfig();
        Assert.Equal("Easy", defaults.UiMode);
        Assert.True(defaults.IsEasyMode);

        var tempFile = Path.Combine(Path.GetTempPath(), $"config_mode_{Guid.NewGuid():N}.json");
        try
        {
            var adv = new AppConfig { UiMode = "Advanced" };
            Assert.False(adv.IsEasyMode);
            adv.Save(tempFile);

            var loaded = AppConfig.Load(tempFile);
            Assert.Equal("Advanced", loaded.UiMode);
            Assert.False(loaded.IsEasyMode);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void SuggestTargetDriveLetter_PrefersSAndFallsBackToFreeLetter()
    {
        Assert.Equal("S:", DrivePowerService.SuggestTargetDriveLetter(new[] { @"C:\", @"D:\", @"E:\" }, "S:"));
        Assert.Equal("T:", DrivePowerService.SuggestTargetDriveLetter(new[] { @"C:\", @"D:\", @"S:\" }, "S:"));
        Assert.Equal("R:", DrivePowerService.SuggestTargetDriveLetter(new[] { @"C:\", @"S:\", @"T:\" }, "S:"));
    }

    [Fact]
    public void IsSafeEjectTargetDeviceId_AllowsUsbStorageAndBlocksHubs()
    {
        var hubs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            @"USB\VID_05E3&PID_0626\5&12345"
        };

        Assert.True(DrivePowerService.IsSafeEjectTargetDeviceId(@"USBSTOR\DISK&VEN_SAMSUNG&PROD_T7\12345", hubs));
        Assert.True(DrivePowerService.IsSafeEjectTargetDeviceId(@"USB\VID_0BDA&PID_9210\0123456789", hubs));
        Assert.False(DrivePowerService.IsSafeEjectTargetDeviceId(@"USB\ROOT_HUB30\4&12345", hubs));
        Assert.False(DrivePowerService.IsSafeEjectTargetDeviceId(@"USB\VID_05E3&PID_0626\5&12345", hubs));
        Assert.False(DrivePowerService.IsSafeEjectTargetDeviceId(@"PCI\VEN_144D&DEV_A808\4&1234", hubs));
    }

    [Fact]
    public void ParseServiceConfigMatches_DetectsMatchingAndMismatchedScQcOutput()
    {
        string qcOutput = """
[SC] QueryServiceConfig 성공

SERVICE_NAME: NvmeSvnServer
        BINARY_PATH_NAME   : "C:\Program Files\Subversion\bin\svnserve.exe" --service -r "S:\Repositories" --listen-port 3690
""";
        Assert.True(SvnServiceManager.ParseServiceConfigMatches(
            qcOutput,
            @"C:\Program Files\Subversion\bin\svnserve.exe",
            @"S:\Repositories",
            3690));

        Assert.False(SvnServiceManager.ParseServiceConfigMatches(
            qcOutput,
            @"C:\Program Files\Subversion\bin\svnserve.exe",
            @"S:\Repositories",
            4690));

        Assert.False(SvnServiceManager.ParseServiceConfigMatches(
            qcOutput,
            @"C:\Program Files\Subversion\bin\svnserve.exe",
            @"T:\Repositories",
            3690));
    }

    [Fact]
    public void SuggestSafeBackupDestination_ExcludesRepoDriveAndPrefersDataDrive()
    {
        Assert.Equal(
            @"D:\SVN_Backups",
            BackupSchedulerService.SuggestSafeBackupDestination(@"S:\Repositories", new[] { @"C:\", @"D:\", @"S:\" }));

        Assert.Equal(
            @"C:\SVN_Backups",
            BackupSchedulerService.SuggestSafeBackupDestination(@"S:\Repositories", new[] { @"C:\", @"S:\" }));

        Assert.Null(
            BackupSchedulerService.SuggestSafeBackupDestination(@"S:\Repositories", new[] { @"S:\" }));
    }
}
