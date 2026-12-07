using Eclipse.Logging.Sinks;

namespace Eclipse.Logging;

/// <summary>
/// Centralized logger for Eclipse. Writes to one or more
/// <see cref="IEclipseLogSink"/> destinations (console + file by default).
///
/// Covers everything Phase 1 needs: startup, shutdown, errors, warnings,
/// and general information — all in one clean, readable line format.
/// </summary>
public class EclipseLogger
{
    private readonly List<IEclipseLogSink> _sinks;
    private readonly string _defaultSource;

    public EclipseLogger(string defaultSource = "Eclipse", IEnumerable<IEclipseLogSink>? sinks = null)
    {
        _defaultSource = defaultSource;
        _sinks = sinks?.ToList() ?? new List<IEclipseLogSink>
        {
            new ConsoleLogSink(),
            new FileLogSink()
        };
    }

    public void Log(LogLevel level, string message, string? source = null)
    {
        var entry = new LogEntry
        {
            Level = level,
            Message = message,
            Source = source ?? _defaultSource
        };

        foreach (var sink in _sinks)
        {
            sink.Write(entry);
        }
    }

    public void Info(string message, string? source = null) =>
        Log(LogLevel.Information, message, source);

    public void Warning(string message, string? source = null) =>
        Log(LogLevel.Warning, message, source);

    public void Error(string message, string? source = null) =>
        Log(LogLevel.Error, message, source);

    public void Error(string message, Exception exception, string? source = null) =>
        Log(LogLevel.Error, $"{message} | Exception: {exception.Message}", source);

    /// <summary>
    /// Logs that Eclipse has started up.
    /// </summary>
    public void Startup(string? message = null, string? source = null) =>
        Log(LogLevel.Information, message ?? "Eclipse is starting up.", source ?? "Startup");

    /// <summary>
    /// Logs that Eclipse is shutting down.
    /// </summary>
    public void Shutdown(string? message = null, string? source = null) =>
        Log(LogLevel.Information, message ?? "Eclipse is shutting down.", source ?? "Shutdown");
}
