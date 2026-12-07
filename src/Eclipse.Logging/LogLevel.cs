namespace Eclipse.Logging;

/// <summary>
/// Severity of a log entry. Startup and Shutdown messages are logged as
/// <see cref="Information"/> with a distinguishing source (see
/// <see cref="EclipseLogger.Startup"/> / <see cref="EclipseLogger.Shutdown"/>).
/// </summary>
public enum LogLevel
{
    Information,
    Warning,
    Error
}
