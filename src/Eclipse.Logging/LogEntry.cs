namespace Eclipse.Logging;

/// <summary>
/// A single log record. Formats itself as one clean, readable line:
/// [2026-08-07 11:52:03] [INFO] [Core] Eclipse foundation loaded successfully.
/// </summary>
public class LogEntry
{
    public DateTime Timestamp { get; init; } = DateTime.Now;

    public LogLevel Level { get; init; }

    /// <summary>
    /// Which module/component the log came from (e.g. "Core", "Startup", "AIRouter").
    /// </summary>
    public string Source { get; init; } = "Eclipse";

    public string Message { get; init; } = string.Empty;

    public override string ToString()
    {
        var levelTag = Level.ToString().ToUpperInvariant();
        return $"[{Timestamp:yyyy-MM-dd HH:mm:ss}] [{levelTag}] [{Source}] {Message}";
    }
}
