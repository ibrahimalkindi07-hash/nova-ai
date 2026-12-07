using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Utilities;

namespace Nova.WindowsControl
{
    /// <summary>
    /// Closes a running application by name. Uses CloseMainWindow — which
    /// asks the app to close through its normal window-close path (it
    /// can still prompt to save unsaved work) — rather than Kill, since
    /// forcibly terminating a process is exactly the kind of abrupt,
    /// unconfirmed action this prompt asked to avoid.
    /// </summary>
    public class CloseAppHandler : IWindowsCommandHandler
    {
        private static readonly Dictionary<string, string> FriendlyProcessNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["notepad"] = "notepad",
            ["paint"] = "mspaint",
            ["word"] = "WINWORD",
            ["excel"] = "EXCEL",
            ["powerpoint"] = "POWERPNT",
            ["task manager"] = "Taskmgr",
            ["file explorer"] = "explorer",
            ["explorer"] = "explorer",
            ["chrome"] = "chrome",
            ["edge"] = "msedge",
            ["firefox"] = "firefox",
        };

        public WindowsActionType ActionType => WindowsActionType.CloseApp;

        public Task<WindowsActionResult> ExecuteAsync(string argumentText)
        {
            var name = (argumentText ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                return Task.FromResult(WindowsActionResult.Failed("Close what application, exactly?"));
            }

            var processName = FriendlyProcessNames.TryGetValue(name, out var mapped) ? mapped : name;

            try
            {
                var processes = Process.GetProcessesByName(processName);
                if (processes.Length == 0)
                {
                    return Task.FromResult(WindowsActionResult.Failed($"\"{name}\" doesn't seem to be running."));
                }

                var closedCount = 0;
                foreach (var process in processes)
                {
                    try
                    {
                        if (process.CloseMainWindow())
                        {
                            closedCount++;
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.LogWarning($"Couldn't close a '{processName}' process ({ex.Message}).");
                    }
                    finally
                    {
                        process.Dispose();
                    }
                }

                return Task.FromResult(closedCount > 0
                    ? WindowsActionResult.Ok($"Closing {name}.")
                    : WindowsActionResult.Failed($"I found \"{name}\" running, but couldn't close it."));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, $"Closing application '{name}'");
                return Task.FromResult(WindowsActionResult.Failed($"Something went wrong trying to close \"{name}\"."));
            }
        }
    }
}
