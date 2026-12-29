using System.Diagnostics;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;

namespace NvmeSvnManager.Services;

public class SvnServiceManager
{
    private static readonly Regex ManagedGeneralKeyRegex = new(
        @"^\s*#*\s*(anon-access|auth-access|password-db)\s*=",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly Func<string, string, int, CancellationToken, Task<(int ExitCode, string Output)>> _processRunner;

    public SvnServiceManager(
        Func<string, string, int, CancellationToken, Task<(int ExitCode, string Output)>>? processRunner = null)
    {
        _processRunner = processRunner ?? ProcessRunner.RunAsync;
    }

    private static T WithServiceList<T>(Func<ServiceController[], T> action, T fallback)
    {
        ServiceController[]? services = null;
        try
        {
            services = ServiceController.GetServices();
            return action(services);
        }
        catch
        {
            return fallback;
        }
        finally
        {
            if (services != null)
            {
                foreach (var svc in services)
                {
                    try { svc.Dispose(); } catch { }
                }
            }
        }
    }

    public virtual bool ServiceExists(string serviceName)
    {
        if (string.IsNullOrWhiteSpace(serviceName)) return false;

        return WithServiceList(
            services => services.Any(s => s.ServiceName.Equals(serviceName, StringComparison.OrdinalIgnoreCase)),
            fallback: false);
    }

    public string GetStatus(string serviceName)
    {
        if (string.IsNullOrWhiteSpace(serviceName)) return "미지정";

        return WithServiceList(services =>
        {
            var svc = services.FirstOrDefault(s => s.ServiceName.Equals(serviceName, StringComparison.OrdinalIgnoreCase));
            if (svc == null) return "미등록";

            return svc.Status switch
            {
                ServiceControllerStatus.Running => "실행 중",
                ServiceControllerStatus.Stopped => "중지됨",
                ServiceControllerStatus.StartPending => "시작 중",
                ServiceControllerStatus.StopPending => "중지 중",
                _ => svc.Status.ToString()
            };
        }, fallback: "확인 불가");
    }

    public static (bool Valid, string CleanName, string Error) ValidateServiceName(string? serviceName)
    {
        if (string.IsNullOrWhiteSpace(serviceName))
            return (false, "", "서비스 이름을 입력하세요.");

        var clean = serviceName.Trim();
        if (clean.Any(c => c == '"' || c == '/' || c == '\\' || char.IsControl(c)))
            return (false, "", "서비스 이름에 따옴표, 슬래시(/,\\), 제어문자를 포함할 수 없습니다.");

        return (true, clean, "");
    }

    public static (bool Valid, string CleanName, string Error) ValidateRepositoryName(string? repoName)
    {
        if (string.IsNullOrWhiteSpace(repoName))
            return (false, "", "올바른 저장소 이름을 입력하세요.");

        var clean = repoName.Trim();
        if (clean == "." || clean == ".." || clean.EndsWith('.') || clean.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return (false, "", "저장소 이름에 사용할 수 없는 문자가 있거나 '.', '..' 및 끝 '.'는 허용되지 않습니다.");

        return (true, clean, "");
    }

    public static string BuildSvnUrl(int port, string repoName, string host = "127.0.0.1")
    {
        var safeHost = string.IsNullOrWhiteSpace(host) ? "127.0.0.1" : host.Trim();
        var cleanRepo = (repoName ?? "").Trim().Trim('/', '\\');
        if (string.IsNullOrEmpty(cleanRepo))
            return $"svn://{safeHost}:{port}/";

        return $"svn://{safeHost}:{port}/{Uri.EscapeDataString(cleanRepo)}";
    }

    public static (string? SvnServePath, string? SvnAdminPath) DetectSvnBinaries(string? extraDriveLetter = null)
    {
        var candidateDirs = new List<string>();

        var normExtra = DrivePowerService.NormalizeDriveLetter(extraDriveLetter);
        if (normExtra != null)
        {
            candidateDirs.Add($@"{normExtra}\_SvnKit\Subversion\bin");
            candidateDirs.Add($@"{normExtra}\_SvnKit\Subversion");
            candidateDirs.Add($@"{normExtra}\Subversion\bin");
        }

        candidateDirs.AddRange(new[]
        {
            @"C:\Program Files\Subversion\bin",
            @"C:\Program Files\TortoiseSVN\bin",
            @"C:\Program Files (x86)\Subversion\bin",
            @"C:\Program Files (x86)\TortoiseSVN\bin",
            @"C:\Program Files\VisualSVN Server\bin"
        });

        var envPath = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(envPath))
        {
            foreach (var dir in envPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!candidateDirs.Contains(dir, StringComparer.OrdinalIgnoreCase))
                    candidateDirs.Add(dir);
            }
        }

        string? foundServe = null;
        string? foundAdmin = null;

        foreach (var dir in candidateDirs)
        {
            try
            {
                if (!Directory.Exists(dir)) continue;

                var serveCandidate = Path.Combine(dir, "svnserve.exe");
                var adminCandidate = Path.Combine(dir, "svnadmin.exe");

                if (foundServe == null && File.Exists(serveCandidate))
                    foundServe = serveCandidate;
                if (foundAdmin == null && File.Exists(adminCandidate))
                    foundAdmin = adminCandidate;

                if (foundServe != null && foundAdmin != null)
                    break;
            }
            catch
            {
                // 접근 불가 PATH 항목 건너뜀
            }
        }

        return (foundServe, foundAdmin);
    }

    public static bool ParseServiceConfigMatches(string scQcOutput, string svnServePath, string cleanRoot, int port)
    {
        if (string.IsNullOrWhiteSpace(scQcOutput)) return false;

        string? binaryPathLine = scQcOutput
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .FirstOrDefault(l => l.StartsWith("BINARY_PATH_NAME", StringComparison.OrdinalIgnoreCase));

        if (string.IsNullOrWhiteSpace(binaryPathLine)) return false;

        return binaryPathLine.Contains(svnServePath, StringComparison.OrdinalIgnoreCase)
            && binaryPathLine.Contains("--service", StringComparison.OrdinalIgnoreCase)
            && binaryPathLine.Contains(cleanRoot, StringComparison.OrdinalIgnoreCase)
            && binaryPathLine.Contains($"--listen-port {port}", StringComparison.OrdinalIgnoreCase);
    }

    public async Task<bool> IsServiceConfigUpToDateAsync(string serviceName, string svnServePath, string cleanRoot, int port)
    {
        if (!ServiceExists(serviceName)) return false;
        var (code, output) = await _processRunner("sc.exe", $"qc \"{serviceName}\"", 120_000, CancellationToken.None);
        if (code != 0) return false;
        return ParseServiceConfigMatches(output, svnServePath, cleanRoot, port);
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
        var (nameValid, cleanName, nameErr) = ValidateServiceName(serviceName);
        if (!nameValid) return (false, nameErr);

        if (port is < 1 or > 65535)
            return (false, "서비스 포트는 1~65535 범위여야 합니다.");

        if (!File.Exists(svnServePath))
            return (false, $"svnserve.exe 파일을 찾을 수 없습니다: {svnServePath}");

        var (valid, cleanRoot, err) = ValidateRepoRoot(repoRoot);
        if (!valid) return (false, err);

        if (!Directory.Exists(cleanRoot))
            return (false, $"저장소 폴더가 존재하지 않습니다: {cleanRoot}");

        bool alreadyExists = ServiceExists(cleanName);
        string actionLabel;
        if (alreadyExists)
        {
            await StopAsync(cleanName);
            string configArgs = BuildScConfigArguments(cleanName, svnServePath, cleanRoot, port);
            var (code, output) = await _processRunner("sc.exe", configArgs, 120_000, CancellationToken.None);
            if (code != 0)
                return (false, $"기존 서비스 갱신 실패 (코드 {code}): {output}");
            actionLabel = "갱신";
        }
        else
        {
            string scArgs = BuildScCreateArguments(cleanName, svnServePath, cleanRoot, port);
            var (code, output) = await _processRunner("sc.exe", scArgs, 120_000, CancellationToken.None);
            if (code != 0)
                return (false, $"서비스 등록 실패 (코드 {code}): {output}");
            actionLabel = "등록";
        }

        // 서비스 장애 복구(자동 재시작) 정책 및 비정상 종료코드 복구 플래그 적용
        var (failCode, failOutput) = await _processRunner("sc.exe", BuildScFailureArguments(cleanName), 120_000, CancellationToken.None);
        await _processRunner("sc.exe", $"failureflag \"{cleanName}\" 1", 120_000, CancellationToken.None);
        string recoveryLog = failCode == 0
            ? $"{Environment.NewLine}장애 복구 정책 적용 완료 (지연된 자동 시작 + 10/30/60초 자동 재시작)"
            : $"{Environment.NewLine}장애 복구 정책 설정 경고 (코드 {failCode}): {failOutput}";

        string fwLog = "";
        if (openFirewall)
        {
            fwLog = Environment.NewLine + await ConfigureFirewallAsync(cleanName, port, allow: true, firewallProfile);
        }

        return (true, $"서비스 '{cleanName}' {actionLabel} 완료 (Port {port}){recoveryLog}{fwLog}");
    }

    public async Task<(bool Ok, string Log)> DeleteAsync(string serviceName, int port)
    {
        var (nameValid, cleanName, nameErr) = ValidateServiceName(serviceName);
        if (!nameValid) return (false, nameErr);

        await StopAsync(cleanName);
        var (code, output) = await _processRunner("sc.exe", $"delete \"{cleanName}\"", 120_000, CancellationToken.None);
        var fwLog = await ConfigureFirewallAsync(cleanName, port, allow: false);

        return code == 0
            ? (true, $"서비스 '{cleanName}' 제거 완료{Environment.NewLine}{fwLog}")
            : (false, $"서비스 제거 실패 (코드 {code}): {output}{Environment.NewLine}{fwLog}");
    }

    public virtual Task<(bool Ok, string Log)> StartAsync(string serviceName) => Task.Run(() =>
    {
        var (nameValid, cleanName, nameErr) = ValidateServiceName(serviceName);
        if (!nameValid) return (false, nameErr);

        if (!ServiceExists(cleanName))
            return (false, $"등록된 서비스 '{cleanName}'를 찾을 수 없습니다. 먼저 '서비스 등록/갱신'을 실행하세요.");

        try
        {
            using var svc = new ServiceController(cleanName);
            svc.Refresh();

            if (svc.Status == ServiceControllerStatus.Running)
                return (true, "이미 실행 중입니다.");

            if (svc.Status == ServiceControllerStatus.StartPending)
            {
                svc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10));
                return (true, $"서비스 '{cleanName}' 시작 완료");
            }

            if (svc.Status == ServiceControllerStatus.StopPending)
                svc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));

            svc.Start();
            svc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10));
            return (true, $"서비스 '{cleanName}' 시작 완료");
        }
        catch (Exception ex)
        {
            return (false, $"서비스 시작 실패: {ex.Message}");
        }
    });

    public virtual Task<(bool Ok, string Log)> StopAsync(string serviceName) => Task.Run(() =>
    {
        var (nameValid, cleanName, nameErr) = ValidateServiceName(serviceName);
        if (!nameValid) return (false, nameErr);

        if (!ServiceExists(cleanName))
            return (true, "등록된 서비스가 없습니다.");

        try
        {
            using var svc = new ServiceController(cleanName);
            svc.Refresh();

            if (svc.Status == ServiceControllerStatus.Stopped)
                return (true, "이미 중지된 상태입니다.");

            if (svc.Status == ServiceControllerStatus.StopPending)
            {
                svc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));
                return (true, $"서비스 '{cleanName}' 중지 완료");
            }

            if (svc.Status == ServiceControllerStatus.StartPending)
                svc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10));

            svc.Stop();
            svc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));
            return (true, $"서비스 '{cleanName}' 중지 완료");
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
        await _processRunner("netsh", $"advfirewall firewall delete rule name=\"{ruleName}\"", 120_000, CancellationToken.None);

        if (!allow) return $"방화벽 규칙 '{ruleName}' 정리 완료";

        var safeProfile = string.IsNullOrWhiteSpace(profile) ? "private,domain" : profile.Trim();
        var (code, output) = await _processRunner("netsh",
            BuildFirewallAddArguments(ruleName, port, safeProfile), 120_000, CancellationToken.None);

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

        var (repoValid, cleanRepoName, repoErr) = ValidateRepositoryName(repoName);
        if (!repoValid) return (false, repoErr);

        var (valid, cleanRoot, err) = ValidateRepoRoot(repoRoot);
        if (!valid) return (false, err);

        if (!DrivePowerService.IsPathOnAvailableDrive(cleanRoot))
            return (false, $"저장소 드라이브에 접근할 수 없습니다(연결 여부 확인): {cleanRoot}");

        try
        {
            Directory.CreateDirectory(cleanRoot);
        }
        catch (Exception ex)
        {
            return (false, $"저장소 루트 폴더 생성 실패 ({cleanRoot}): {ex.Message}");
        }

        var targetPath = Path.Combine(cleanRoot, cleanRepoName);
        if (Directory.Exists(targetPath))
            return (false, $"이미 존재하는 폴더입니다: {targetPath}");

        var (code, output) = await _processRunner(svnAdminPath, $"create \"{targetPath}\"", 120_000, CancellationToken.None);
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

                // [general] 섹션 내 설명 주석(### password-db option ...)은 보존하고 실제/주석 키 대입문만 교체
                if (inGeneral && ManagedGeneralKeyRegex.IsMatch(line))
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

        try
        {
            using var _ = Process.Start(new ProcessStartInfo("notepad.exe", $"\"{fullPath}\"") { UseShellExecute = true });
            return (true, $"편집기 열기: {fullPath}");
        }
        catch (Exception ex)
        {
            return (false, $"편집기 실행 실패 ({fullPath}): {ex.Message}");
        }
    }
}
