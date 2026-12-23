namespace NvmeSvnManager.Services;

public class AppLogger
{
    private readonly object _sync = new();
    public string LogDirectory { get; }
    public string LogFilePath { get; }

    public event Action<string>? OnLogWritten;

    public AppLogger(string? baseDir = null)
    {
        LogDirectory = Path.Combine(baseDir ?? AppContext.BaseDirectory, "logs");
        LogFilePath = Path.Combine(LogDirectory, "manager.log");
    }

    public void Info(string message) => Write("INFO", message);
    public void Warn(string message) => Write("WARN", message);
    public void Error(string message) => Write("ERROR", message);

    private void Write(string level, string message)
    {
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {message}";
        lock (_sync)
        {
            try
            {
                Directory.CreateDirectory(LogDirectory);
                File.AppendAllText(LogFilePath, line + Environment.NewLine);
            }
            catch
            {
                // 파일 잠금 등 일시 오류 무시
            }
        }
        OnLogWritten?.Invoke(line);
    }
}
