namespace Eclipse.Logging.Sinks;

/// <summary>
/// Writes log entries to the console, color-coded by severity so
/// warnings and errors stand out at a glance.
/// </summary>
public class ConsoleLogSink : IEclipseLogSink
{
    public void Write(LogEntry entry)
    {
        var previousColor = Console.ForegroundColor;

        Console.ForegroundColor = entry.Level switch
        {
            LogLevel.Error => ConsoleColor.Red,
            LogLevel.Warning => ConsoleColor.Yellow,
            _ => ConsoleColor.Gray
        };

        Console.WriteLine(entry.ToString());

        Console.ForegroundColor = previousColor;
    }
}
