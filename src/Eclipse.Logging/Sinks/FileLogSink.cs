namespace Eclipse.Logging.Sinks;

/// <summary>
/// Appends log entries to a plain-text file, one file per day
/// (e.g. logs/eclipse-2026-08-07.log), so logs stay readable and don't
/// grow into a single unbounded file.
/// </summary>
public class FileLogSink : IEclipseLogSink
{
    private readonly string _logFilePath;
    private readonly object _lock = new();

    public FileLogSink(string logDirectory = "logs")
    {
        if (!Directory.Exists(logDirectory))
        {
            Directory.CreateDirectory(logDirectory);
        }

        var fileName = $"eclipse-{DateTime.Now:yyyy-MM-dd}.log";
        _logFilePath = Path.Combine(logDirectory, fileName);
    }

    public void Write(LogEntry entry)
    {
        lock (_lock)
        {
            File.AppendAllText(_logFilePath, entry + Environment.NewLine);
        }
    }
}
