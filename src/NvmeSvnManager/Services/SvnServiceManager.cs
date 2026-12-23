using System.Diagnostics;
using System.ServiceProcess;
using System.Text;

namespace NvmeSvnManager.Services;

public class SvnServiceManager
{
    public bool ServiceExists(string serviceName)
    {
        if (string.IsNullOrWhiteSpace(serviceName)) return false;

        try
        {
            return ServiceController.GetServices()
                .Any(s => s.ServiceName.Equals(serviceName, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }

    public string GetStatus(string serviceName)
    {
        if (string.IsNullOrWhiteSpace(serviceName)) return "미지정";

        try
        {
            var svc = ServiceController.GetServices()
                .FirstOrDefault(s => s.ServiceName.Equals(serviceName, StringComparison.OrdinalIgnoreCase));

            if (svc == null) return "미등록";

            return svc.Status switch
            {
                ServiceControllerStatus.Running => "실행 중",
                ServiceControllerStatus.Stopped => "중지됨",
                ServiceControllerStatus.StartPending => "시작 중",
                ServiceControllerStatus.StopPending => "중지 중",
                _ => svc.Status.ToString()
            };
        }
        catch
        {
            return "확인 불가";
        }
    }

    public static (bool Valid, string CleanRoot, string Error) ValidateRepoRoot(string repoRoot)
    {
        if (string.IsNullOrWhiteSpace(repoRoot))
            return (false, "", "저장소 루트 경로를 입력하세요.");

        var clean = repoRoot.Trim().TrimEnd('\\');
        if (clean.EndsWith(":"))
            return (false, "", @"드라이브 루트(예: S:\) 대신 하위 폴더(예: S:\Repositories)를 지정하세요.");

        return (true, clean, "");
    }

    public static string BuildScCreateArguments(string serviceName, string svnServePath, string cleanRoot, int port)
    {
        // Windows 서비스 등록 시 -d 대신 반드시 --service 플래그 사용
        // 외장 USB NVMe 부팅 지연 마운트를 고려해 start= delayed-auto 적용
        string binPath = $"\\\"{svnServePath}\\\" --service -r \\\"{cleanRoot}\\\" --listen-port {port}";
        return $"create \"{serviceName}\" binPath= \"{binPath}\" start= delayed-auto depend= Tcpip DisplayName= \"NVMe SVN Server ({port})\"";
    }

    public static string BuildScConfigArguments(string serviceName, string svnServePath, string cleanRoot, int port)
    {
        // 기존 등록된 서비스의 경로·포트 변경 시 삭제/재생성 레이스 없이 안전하게 설정 갱신
        string binPath = $"\\\"{svnServePath}\\\" --service -r \\\"{cleanRoot}\\\" --listen-port {port}";
        return $"config \"{serviceName}\" binPath= \"{binPath}\" start= delayed-auto depend= Tcpip DisplayName= \"NVMe SVN Server ({port})\"";
    }

    public static string BuildScFailureArguments(string serviceName)
    {
        // 비정상 종료 또는 부팅 시 일시 오류 발생 시 10초/30초/60초 간격 자동 재시작 정책 (24시간 후 카운터 리셋)
        return $"failure \"{serviceName}\" reset= 86400 actions= restart/10000/restart/30000/restart/60000";
    }

    public static string BuildFirewallAddArguments(string ruleName, int port, string profile = "private,domain")
    {
        var safeProfile = string.IsNullOrWhiteSpace(profile) ? "private,domain" : profile.Trim();
        return $"advfirewall firewall add rule name=\"{ruleName}\" dir=in action=allow protocol=TCP localport={port} profile={safeProfile}";
    }

    public async Task<(bool Ok, string Log)> RegisterAsync(
        string serviceName,
        string svnServePath,
        string repoRoot,
        int port,
        bool openFirewall,
        string firewallProfile = "private,domain")
    {
        if (string.IsNullOrWhiteSpace(serviceName))
            return (false, "서비스 이름을 입력하세요.");

        if (!File.Exists(svnServePath))
            return (false, $"svnserve.exe 파일을 찾을 수 없습니다: {svnServePath}");

        var (valid, cleanRoot, err) = ValidateRepoRoot(repoRoot);
        if (!valid) return (false, err);

        if (!Directory.Exists(cleanRoot))
            return (false, $"저장소 폴더가 존재하지 않습니다: {cleanRoot}");

        bool alreadyExists = ServiceExists(serviceName);
        string actionLabel;
        if (alreadyExists)
        {
            await StopAsync(serviceName);
            string configArgs = BuildScConfigArguments(serviceName, svnServePath, cleanRoot, port);
            var (code, output) = await ProcessRunner.RunAsync("sc.exe", configArgs);
            if (code != 0)
                return (false, $"기존 서비스 갱신 실패 (코드 {code}): {output}");
            actionLabel = "갱신";
        }
        else
        {
            string scArgs = BuildScCreateArguments(serviceName, svnServePath, cleanRoot, port);
            var (code, output) = await ProcessRunner.RunAsync("sc.exe", scArgs);
            if (code != 0)
                return (false, $"서비스 등록 실패 (코드 {code}): {output}");
            actionLabel = "등록";
        }

        // 서비스 장애 복구(자동 재시작) 정책 및 비정상 종료코드 복구 플래그 적용
        var (failCode, failOutput) = await ProcessRunner.RunAsync("sc.exe", BuildScFailureArguments(serviceName));
        await ProcessRunner.RunAsync("sc.exe", $"failureflag \"{serviceName}\" 1");
        string recoveryLog = failCode == 0
            ? $"{Environment.NewLine}장애 복구 정책 적용 완료 (지연된 자동 시작 + 10/30/60초 자동 재시작)"
            : $"{Environment.NewLine}장애 복구 정책 설정 경고 (코드 {failCode}): {failOutput}";

        string fwLog = "";
        if (openFirewall)
        {
            fwLog = Environment.NewLine + await ConfigureFirewallAsync(serviceName, port, allow: true, firewallProfile);
        }

        return (true, $"서비스 '{serviceName}' {actionLabel} 완료 (Port {port}){recoveryLog}{fwLog}");
    }

    public async Task<(bool Ok, string Log)> DeleteAsync(string serviceName, int port)
    {
        await StopAsync(serviceName);
        var (code, output) = await ProcessRunner.RunAsync("sc.exe", $"delete \"{serviceName}\"");
        var fwLog = await ConfigureFirewallAsync(serviceName, port, allow: false);

        return code == 0
            ? (true, $"서비스 '{serviceName}' 제거 완료{Environment.NewLine}{fwLog}")
            : (false, $"서비스 제거 실패 (코드 {code}): {output}{Environment.NewLine}{fwLog}");
    }

    public Task<(bool Ok, string Log)> StartAsync(string serviceName) => Task.Run(() =>
    {
        try
        {
            using var svc = new ServiceController(serviceName);
            if (svc.Status == ServiceControllerStatus.Running)
                return (true, "이미 실행 중입니다.");

            svc.Start();
            svc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10));
            return (true, $"서비스 '{serviceName}' 시작 완료");
        }
        catch (Exception ex)
        {
            return (false, $"서비스 시작 실패: {ex.Message}");
        }
    });

    public Task<(bool Ok, string Log)> StopAsync(string serviceName) => Task.Run(() =>
    {
        try
        {
            var exists = ServiceController.GetServices()
                .Any(s => s.ServiceName.Equals(serviceName, StringComparison.OrdinalIgnoreCase));
            if (!exists) return (true, "등록된 서비스가 없습니다.");

            using var svc = new ServiceController(serviceName);
            if (svc.Status == ServiceControllerStatus.Stopped)
                return (true, "이미 중지된 상태입니다.");

            svc.Stop();
            svc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));
            return (true, $"서비스 '{serviceName}' 중지 완료");
        }
        catch (Exception ex)
        {
            return (false, $"서비스 중지 실패: {ex.Message}");
        }
    });

    public async Task<string> ConfigureFirewallAsync(
        string serviceName,
        int port,
        bool allow,
        string profile = "private,domain")
    {
        string ruleName = $"NVMeSVN_{serviceName}_TCP_{port}";
        await ProcessRunner.RunAsync("netsh", $"advfirewall firewall delete rule name=\"{ruleName}\"");

        if (!allow) return $"방화벽 규칙 '{ruleName}' 정리 완료";

        var safeProfile = string.IsNullOrWhiteSpace(profile) ? "private,domain" : profile.Trim();
        var (code, output) = await ProcessRunner.RunAsync("netsh",
            BuildFirewallAddArguments(ruleName, port, safeProfile));

        return code == 0
            ? $"방화벽 인바운드 TCP {port} 허용 완료 (프로파일: {safeProfile})"
            : $"방화벽 설정 실패: {output}";
    }

    public async Task<(bool Ok, string Log)> CreateRepositoryAsync(
        string svnAdminPath,
        string repoRoot,
        string repoName,
        bool applySecureDefaults = true)
    {
        if (!File.Exists(svnAdminPath))
            return (false, $"svnadmin.exe를 찾을 수 없습니다: {svnAdminPath}");

        if (string.IsNullOrWhiteSpace(repoName) || repoName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return (false, "올바른 저장소 이름을 입력하세요.");

        var (valid, cleanRoot, err) = ValidateRepoRoot(repoRoot);
        if (!valid) return (false, err);

        Directory.CreateDirectory(cleanRoot);
        var targetPath = Path.Combine(cleanRoot, repoName.Trim());
        if (Directory.Exists(targetPath))
            return (false, $"이미 존재하는 폴더입니다: {targetPath}");

        var (code, output) = await ProcessRunner.RunAsync(svnAdminPath, $"create \"{targetPath}\"");
        if (code != 0)
            return (false, $"저장소 생성 실패 (코드 {code}): {output}");

        if (applySecureDefaults)
        {
            var (secOk, secMsg) = ApplySecureSvnServeConf(targetPath);
            return secOk
                ? (true, $"새 SVN 저장소 생성 완료: {targetPath}{Environment.NewLine}{secMsg}")
                : (true, $"새 SVN 저장소 생성 완료: {targetPath}{Environment.NewLine}보안 기본값 적용 경고: {secMsg}");
        }

        return (true, $"새 SVN 저장소 생성 완료: {targetPath}");
    }

    /// <summary>
    /// 생성된 저장소의 conf/svnserve.conf에 익명 차단(anon-access=none) 및 passwd 인증을 안전하게 적용합니다.
    /// svnserve 호환성을 위해 반드시 BOM 없는 UTF-8로 저장합니다.
    /// </summary>
    public static (bool Ok, string Message) ApplySecureSvnServeConf(string repoPath)
    {
        var confPath = Path.Combine(repoPath, "conf", "svnserve.conf");
        if (!File.Exists(confPath))
            return (false, $"svnserve.conf 파일을 찾을 수 없습니다: {confPath}");

        try
        {
            var lines = File.ReadAllLines(confPath, Encoding.UTF8);
            var output = new List<string>(lines.Length + 6);
            bool inGeneral = false;
            bool injected = false;

            static bool IsManagedGeneralKey(string trimmedLine)
            {
                var uncommented = trimmedLine.TrimStart('#', ' ', '\t');
                return uncommented.StartsWith("anon-access", StringComparison.OrdinalIgnoreCase)
                    || uncommented.StartsWith("auth-access", StringComparison.OrdinalIgnoreCase)
                    || uncommented.StartsWith("password-db", StringComparison.OrdinalIgnoreCase);
            }

            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
                {
                    inGeneral = trimmed.Equals("[general]", StringComparison.OrdinalIgnoreCase);
                    output.Add(line);
                    if (inGeneral && !injected)
                    {
                        output.Add("anon-access = none");
                        output.Add("auth-access = write");
                        output.Add("password-db = passwd");
                        injected = true;
                    }
                    continue;
                }

                // [general] 섹션 내 중복 키(기존 주석/설정) 제거 후 상단 표준 값만 유지
                if (inGeneral && IsManagedGeneralKey(trimmed))
                    continue;

                output.Add(line);
            }

            if (!injected)
            {
                output.Add("");
                output.Add("[general]");
                output.Add("anon-access = none");
                output.Add("auth-access = write");
                output.Add("password-db = passwd");
            }

            // svnserve는 UTF-8 BOM이 포함되면 섹션 헤더 파싱에 실패할 수 있으므로 No-BOM 강제
            var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            File.WriteAllText(confPath, string.Join(Environment.NewLine, output) + Environment.NewLine, utf8NoBom);

            return (true, "보안 기본값 적용 완료 (anon-access=none, auth-access=write, password-db=passwd) - passwd 파일에 사용자 계정을 등록하세요.");
        }
        catch (Exception ex)
        {
            return (false, $"svnserve.conf 보안 설정 적용 실패: {ex.Message}");
        }
    }

    public static (bool Ok, string Log) OpenConfFile(string repoPath, string fileName)
    {
        var fullPath = Path.Combine(repoPath, "conf", fileName);
        if (!File.Exists(fullPath))
            return (false, $"설정 파일을 찾을 수 없습니다: {fullPath}");

        Process.Start(new ProcessStartInfo("notepad.exe", $"\"{fullPath}\"") { UseShellExecute = true });
        return (true, $"편집기 열기: {fullPath}");
    }
}
