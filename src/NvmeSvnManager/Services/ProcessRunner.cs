using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace NvmeSvnManager.Services;

public static class ProcessRunner
{
    static ProcessRunner()
    {
        // 단위 테스트 등 Program.Main 외부에서 호출해도 한글 OEM 코드페이지(949)가 동작하도록 사전 등록
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    private static Encoding ResolveOemEncoding()
    {
        try
        {
            return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
        }
        catch
        {
            return Encoding.UTF8;
        }
    }

    public static async Task<(int ExitCode, string Output)> RunAsync(
        string fileName,
        string arguments,
        int timeoutMs = 120_000,
        CancellationToken cancellationToken = default)
    {
        var oemEncoding = ResolveOemEncoding();

        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = oemEncoding,
            StandardErrorEncoding = oemEncoding
        };

        using var proc = new Process { StartInfo = psi };
        try
        {
            if (!proc.Start())
                return (-1, $"프로세스 시작에 실패했습니다: {fileName}");
        }
        catch (Exception ex)
        {
            return (-1, $"프로세스 실행 실패 ({fileName}): {ex.Message}");
        }

        var stdoutTask = proc.StandardOutput.ReadToEndAsync();
        var stderrTask = proc.StandardError.ReadToEndAsync();

        using var timeoutCts = new CancellationTokenSource(timeoutMs);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(timeoutCts.Token, cancellationToken);
        try
        {
            await proc.WaitForExitAsync(linkedCts.Token);
        }
        catch (OperationCanceledException)
        {
            try { proc.Kill(entireProcessTree: true); } catch { }
            // 프로세스 강제 종료 후 스트림 태스크의 미관찰 예외 방지
            _ = stdoutTask.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            _ = stderrTask.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);

            if (cancellationToken.IsCancellationRequested)
                return (-1, $"명령 실행이 취소되었습니다: {fileName} {arguments}");

            return (-1, $"명령 실행 시간 초과 ({timeoutMs / 1000}초): {fileName} {arguments}");
        }

        string stdout = "";
        string stderr = "";
        try { stdout = await stdoutTask; } catch { }
        try { stderr = await stderrTask; } catch { }

        var combined = (stdout + Environment.NewLine + stderr).Trim();
        return (proc.ExitCode, combined);
    }
}
