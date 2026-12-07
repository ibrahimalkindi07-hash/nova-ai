using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Utilities;

namespace Nova.WindowsControl
{
    /// <summary>
    /// Launches an application by name. Relies on Windows resolving
    /// either a registered App Path or something on PATH — the same
    /// technique BrowserLauncher already uses for named browsers — plus
    /// a small table of everyday friendly names that don't match their
    /// executable name.
    /// </summary>
    public class OpenAppHandler : IWindowsCommandHandler
    {
        private static readonly Dictionary<string, string> FriendlyNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["notepad"] = "notepad",
            ["calculator"] = "calc",
            ["calc"] = "calc",
            ["paint"] = "mspaint",
            ["word"] = "winword",
            ["excel"] = "excel",
            ["powerpoint"] = "powerpnt",
            ["task manager"] = "taskmgr",
            ["file explorer"] = "explorer",
            ["explorer"] = "explorer",
            ["command prompt"] = "cmd",
            ["terminal"] = "wt",
        };

        public WindowsActionType ActionType => WindowsActionType.OpenApp;

        public Task<WindowsActionResult> ExecuteAsync(string argumentText)
        {
            var name = (argumentText ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                return Task.FromResult(WindowsActionResult.Failed("Open what application, exactly?"));
            }

            var target = FriendlyNames.TryGetValue(name, out var mapped) ? mapped : name;

            try
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                Logger.LogInfo($"Opened application: {target}");
                return Task.FromResult(WindowsActionResult.Ok($"Opening {name}."));
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"Couldn't open application '{name}' ({ex.Message}).");
                return Task.FromResult(WindowsActionResult.Failed($"I couldn't find or open \"{name}\"."));
            }
        }
    }
}
