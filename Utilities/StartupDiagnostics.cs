using System.Text;
using Nova.Core;

namespace Nova.Utilities
{
    /// <summary>
    /// Writes the startup diagnostics report to the central logger in a
    /// stable, scannable format. Called once after the MainWindow has
    /// finished wiring up every subsystem, so the log file ends up with
    /// a single, easy-to-find block that lists every service Nova
    /// depends on and whether it came up clean.
    ///
    /// Format (one block, easy to grep):
    /// <code>
    /// === Nova startup diagnostics ===
    /// [READY]      Configuration
    /// [READY]      Logging
    /// [READY]      AI provider registry
    /// [UNAVAIL]    Phone integration    (no phone connected)
    /// [FAILED]     AI router            (no AI models registered)
    /// === End of startup diagnostics ===
    /// </code>
    /// </summary>
    public static class StartupDiagnostics
    {
        public static void LogReport(StartupReport report)
        {
            if (report == null)
            {
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine("=== Nova startup diagnostics ===");

            if (report.Entries.Count == 0)
            {
                sb.AppendLine("(no subsystems were registered for diagnostics)");
            }
            else
            {
                foreach (var entry in report.Entries)
                {
                    sb.AppendLine(FormatLine(entry));
                }
            }

            sb.Append("=== End of startup diagnostics ===");
            sb.Append("  Failures: ");
            sb.Append(report.FailureCount);
            sb.Append(" / ");
            sb.Append(report.Entries.Count);

            var block = sb.ToString();
            if (report.HasFailures)
            {
                // Loud — these are the lines a future-me will look
                // for first when the user reports "Nova isn't working."
                Logger.LogError(block);
            }
            else
            {
                Logger.LogInfo(block);
            }
        }

        private static string FormatLine(StartupReportEntry entry)
        {
            var head = $"[{entry.Status.ToString().ToUpperInvariant(),-9}] {entry.Service}";
            if (entry.Error == null)
            {
                return head;
            }
            var tail = entry.PossibleReason != null
                ? $"{entry.Error} — {entry.PossibleReason}"
                : entry.Error;
            return head + "    " + tail;
        }
    }
}
