using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Utilities;

namespace Nova.WindowsControl
{
    /// <summary>
    /// Opens a specific page of the Windows Settings app via its
    /// ms-settings: URI scheme — the supported, safe way to deep-link
    /// into Settings without simulating clicks or touching the registry.
    /// Purely navigational (nothing here changes a setting), so it never
    /// needs confirmation. Adding another page later is one dictionary
    /// entry, same pattern as OpenAppHandler's FriendlyNames table.
    /// </summary>
    public class OpenSettingsHandler : IWindowsCommandHandler
    {
        private static readonly Dictionary<string, string> Pages = new(StringComparer.OrdinalIgnoreCase)
        {
            ["wifi"] = "network-wifi",
            ["wi-fi"] = "network-wifi",
            ["bluetooth"] = "bluetooth",
            ["display"] = "display",
            ["screen"] = "display",
            ["sound"] = "sound",
            ["audio"] = "sound",
            ["volume"] = "sound",
            ["network"] = "network-status",
            ["battery"] = "batterysaver",
            ["power"] = "powersleep",
            ["update"] = "windowsupdate",
            ["windows update"] = "windowsupdate",
            ["privacy"] = "privacy",
            ["apps"] = "appsfeatures",
            ["accounts"] = "accounts",
            ["personalization"] = "personalization",
            ["storage"] = "storagesense",
            ["notifications"] = "notifications",
            ["mouse"] = "mousetouchpad",
            ["keyboard"] = "devices-typing",
            ["printers"] = "printers",
        };

        public WindowsActionType ActionType => WindowsActionType.OpenSettings;

        public Task<WindowsActionResult> ExecuteAsync(string argumentText)
        {
            var key = StripTrailingSettingsWord(argumentText ?? string.Empty);

            var page = key.Length > 0 && Pages.TryGetValue(key, out var mapped) ? mapped : null;
            var uri = page == null ? "ms-settings:" : $"ms-settings:{page}";
            var label = page == null ? "Settings" : $"{key} settings";

            try
            {
                Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
                Logger.LogInfo($"Opened Windows Settings: {uri}");
                return Task.FromResult(WindowsActionResult.Ok($"Opening {label}."));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, $"Opening Windows Settings '{uri}'");
                return Task.FromResult(WindowsActionResult.Failed($"I couldn't open {label}."));
            }
        }

        /// <summary>
        /// "wifi settings" -> "wifi", bare "settings" -> "" (home page).
        /// Lets PcCommandHandler pass the whole recognized phrase through
        /// unparsed, same as every other handler in this folder.
        /// </summary>
        private static string StripTrailingSettingsWord(string text)
        {
            var trimmed = text.Trim();
            const string suffix = " settings";

            if (trimmed.Equals("settings", StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }

            if (trimmed.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - suffix.Length).Trim();
            }

            return trimmed;
        }
    }
}
