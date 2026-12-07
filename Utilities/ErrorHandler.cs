using System;

namespace Nova.Utilities
{
    /// <summary>
    /// Centralized error handling for Nova.
    /// All caught and unhandled exceptions should be routed through this class
    /// so errors are logged consistently across every module.
    /// </summary>
    public static class ErrorHandler
    {
        public static void Handle(Exception exception, string context = "")
        {
            var message = string.IsNullOrEmpty(context)
                ? "An error occurred."
                : $"An error occurred in: {context}";

            Logger.LogError(message, exception);
        }
    }
}
