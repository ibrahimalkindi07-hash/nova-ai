using System;
using System.IO;

namespace Nova.Utilities
{
    /// <summary>
    /// Centralized logger for Nova.
    /// Writes startup, shutdown, information, warning, and error messages
    /// to both the console and a daily log file under the Logs folder.
    /// </summary>
    public static class Logger
    {
        private static readonly string LogFolder = "Logs";
        private static readonly string LogFilePath =
            Path.Combine(LogFolder, $"nova_{DateTime.Now:yyyyMMdd}.log");

        static Logger()
        {
            if (!Directory.Exists(LogFolder))
            {
                Directory.CreateDirectory(LogFolder);
            }
        }

        public static void LogStartup()
        {
            Write("STARTUP", "Nova is starting up.");
        }

        public static void LogShutdown()
        {
            Write("SHUTDOWN", "Nova is shutting down.");
        }

        public static void LogInfo(string message)
        {
            Write("INFO", message);
        }

        public static void LogWarning(string message)
        {
            Write("WARNING", message);
        }

        public static void LogError(string message, Exception? exception = null)
        {
            var fullMessage = exception == null
                ? message
                : $"{message} | Exception: {exception}";

            Write("ERROR", fullMessage);
        }

        private static void Write(string level, string message)
        {
            var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {message}";
            Console.WriteLine(line);

            try
            {
                File.AppendAllText(LogFilePath, line + Environment.NewLine);
            }
            catch
            {
                // Logging must never crash the application.
            }
        }
    }
}
