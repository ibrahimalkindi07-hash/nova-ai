namespace Eclipse.Logging;

/// <summary>
/// A destination that log entries get written to. Implement this to add new
/// destinations later (e.g. a UI log panel, a remote log server) without
/// changing <see cref="EclipseLogger"/> or any existing sink.
/// </summary>
public interface IEclipseLogSink
{
    void Write(LogEntry entry);
}
