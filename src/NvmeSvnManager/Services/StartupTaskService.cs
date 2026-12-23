namespace NvmeSvnManager.Services;

/// <summary>
/// 관리자 권한(requireAdministrator) 매니저 앱을 UAC 차단 없이 Windows 로그인 시 트레이 모드로 자동 시작하기 위한 작업 스케줄러 관리 서비스
/// </summary>
public class StartupTaskService
{
    public static string BuildAutoStartCreateArguments(string taskName, string exePath)
    {
        // 공백 포함 경로 안전 처리를 위해 /TR 내부 경로 따옴표를 \"로 이스케이프
        string tr = $"\\\"{exePath}\\\" --minimized";
        return $"/Create /TN \"{taskName}\" /TR \"{tr}\" /SC ONLOGON /RL HIGHEST /F";
    }

    public async Task<(bool Ok, string Log)> EnableAutoStartAsync(string taskName)
    {
        var exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            return (false, "현재 실행 파일 경로를 확인할 수 없습니다.");

        var (code, output) = await ProcessRunner.RunAsync("schtasks.exe", BuildAutoStartCreateArguments(taskName, exePath));
        return code == 0
            ? (true, $"Windows 로그인 시 트레이 자동 시작 등록 완료 ({taskName})")
            : (false, $"자동 시작 등록 실패 (코드 {code}): {output}");
    }

    public async Task<(bool Ok, string Log)> DisableAutoStartAsync(string taskName)
    {
        var (code, output) = await ProcessRunner.RunAsync("schtasks.exe", $"/Delete /TN \"{taskName}\" /F");
        if (code == 0)
            return (true, $"Windows 로그인 시 자동 시작 해제 완료 ({taskName})");

        // 이미 등록되지 않은 상태라면 해제로 간주
        bool isRegistered = await IsAutoStartEnabledAsync(taskName);
        if (!isRegistered)
            return (true, $"자동 시작 작업({taskName})이 이미 해제된 상태입니다.");

        return (false, $"자동 시작 해제 실패 (코드 {code}): {output}");
    }

    public async Task<bool> IsAutoStartEnabledAsync(string taskName)
    {
        var (code, _) = await ProcessRunner.RunAsync("schtasks.exe", $"/Query /TN \"{taskName}\"");
        return code == 0;
    }
}
