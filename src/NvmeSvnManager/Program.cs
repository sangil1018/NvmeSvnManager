using System.Text;
using NvmeSvnManager.Models;
using NvmeSvnManager.Services;

namespace NvmeSvnManager;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        // 한글 Windows 콘솔 명령(sc, powercfg, netsh, schtasks) 출력 깨짐 방지
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        if (args.Any(a => a.Equals("--run-backup", StringComparison.OrdinalIgnoreCase)))
        {
            return RunHeadlessBackupAsync().GetAwaiter().GetResult();
        }

        bool startMinimized = args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(startMinimized));
        return 0;
    }

    private static async Task<int> RunHeadlessBackupAsync()
    {
        var logger = new AppLogger();
        var config = AppConfig.Load();
        var backupService = new BackupSchedulerService(logger);

        logger.Info("=== 예약 백업(--run-backup) 시작 ===");
        var result = await backupService.RunBackupAsync(config);

        config.LastBackupTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        config.LastBackupStatus = result.Ok ? "성공" : "실패";
        config.Save();

        logger.Info($"=== 예약 백업 종료 (결과: {config.LastBackupStatus}) ===");
        return result.Ok ? 0 : 1;
    }
}
