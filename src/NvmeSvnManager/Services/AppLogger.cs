namespace NvmeSvnManager.Services;

public class AppLogger
{
    private readonly object _sync = new();
    private readonly long _maxFileBytes;
    public string LogDirectory { get; }
    public string LogFilePath { get; }

    public event Action<string>? OnLogWritten;

    public AppLogger(string? baseDir = null, long maxFileBytes = 5 * 1024 * 1024)
    {
        LogDirectory = Path.Combine(baseDir ?? AppContext.BaseDirectory, "logs");
        LogFilePath = Path.Combine(LogDirectory, "manager.log");
        _maxFileBytes = maxFileBytes;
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
                // 로그 파일이 무한 증가하지 않도록 임계 용량 초과 시 .bak 파일로 교체(로테이션)
                if (_maxFileBytes > 0 && File.Exists(LogFilePath))
                {
                    var info = new FileInfo(LogFilePath);
                    if (info.Length >= _maxFileBytes)
                    {
                        var bakPath = LogFilePath + ".bak";
                        File.Move(LogFilePath, bakPath, overwrite: true);
                    }
                }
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
