using System;
using System.Linq;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Utilities;
using Nova.WindowsControl;

namespace Nova.Orchestrator
{
    /// <summary>
    /// Handles requests classified as PC/OS-level commands directly,
    /// inside Nova, instead of routing them to an external AI — this
    /// is the "Nova handles it directly" path.
    ///
    /// "Open X" first tries a native Nova widget, then an explicit
    /// browser request ("...in Chrome"), and only then falls through to
    /// Windows control (a file/folder path or shortcut, or an
    /// application name). "Close X", "search for X", "create a folder
    /// called X", "rename X to Y", and "copy X to Y" all go straight to
    /// Windows control. Every actual OS-level action is delegated to an
    /// IWindowsCommandHandler from WindowsCommandRegistry — this class
    /// only parses the phrase and picks which handler to call; it never
    /// touches the filesystem or a process directly itself. Anything
    /// destructive (deleting, overwriting) is intentionally not
    /// supported yet — every existing handler here refuses to overwrite
    /// an existing file/folder rather than needing a confirmation flow.
    /// Any future handler that IS sensitive/destructive opts in via
    /// IWindowsCommandHandler.RequiresConfirmation; RunHandlerAsync
    /// routes those through IConfirmationGate instead of running them
    /// immediately — see 10.1B.
    /// </summary>
    public class PcCommandHandler : ILocalCommandHandler
    {
        private static readonly string[] NamedBrowsers = { "chrome", "edge", "firefox" };
        private static readonly string[] GenericBrowserMarkers = { " in the browser", " in browser", " in a browser", " in web browser" };
        private static readonly string[] FolderShortcutWords =
        {
            "documents", "my documents", "downloads", "desktop", "pictures", "photos", "music", "videos", "folder"
        };

        private readonly IWidgetLauncher _widgetLauncher;
        private readonly IBrowserLauncher _browserLauncher;
        private readonly WindowsCommandRegistry _windowsCommands;
        private readonly IConfirmationGate _confirmationGate;
        private readonly ISessionController _sessionController;
        private readonly IDeepSearchModeController _deepSearchMode;
        private readonly IVoiceProfileController _voiceProfileController;
        private readonly IArchitectureViewController? _architectureViewController;

        private static readonly string[] SleepPhrases = { "sleep", "go to sleep", "sleep now", "put yourself to sleep" };
        private static readonly string[] WakePhrases = { "wake up", "wake up nova", "wake nova", "wake up now" };
        private static readonly string[] ShutdownPhrases = { "shut down", "shutdown", "shut down nova", "shutdown nova", "close nova", "exit nova" };
        private static readonly string[] DeepSearchOnPhrases = { "deep search", "start deep search", "enable deep search", "deep search on", "deep search mode" };
        private static readonly string[] DeepSearchOffPhrases = { "stop deep search", "disable deep search", "deep search off", "exit deep search" };
        private static readonly string[] VoiceOnePhrases = { "voice one", "voice 1", "switch to voice one", "switch to voice 1", "red voice", "use the red voice", "switch to the red voice" };
        private static readonly string[] VoiceTwoPhrases = { "voice two", "voice 2", "switch to voice two", "switch to voice 2", "green voice", "use the green voice", "switch to the green voice" };
        private static readonly string[] VoiceThreePhrases = { "voice three", "voice 3", "switch to voice three", "switch to voice 3", "orange voice", "use the orange voice", "switch to the orange voice" };
        private static readonly string[] ShowArchitecturePhrases = { "show architecture", "show the architecture", "show connection diagram", "show connections", "show nova's connections", "how are you connected", "how is nova connected", "show me how nova is connected", "show me how you're connected" };
        private static readonly string[] HideArchitecturePhrases = { "hide architecture", "hide the architecture", "hide connections", "hide the connections", "close architecture", "close the architecture" };
        private static readonly string[] ToggleArchitecturePhrases = { "toggle architecture", "toggle connections" };

        public PcCommandHandler(
            IWidgetLauncher widgetLauncher,
            IBrowserLauncher browserLauncher,
            WindowsCommandRegistry windowsCommands,
            IConfirmationGate confirmationGate,
            ISessionController sessionController,
            IDeepSearchModeController deepSearchMode,
            IVoiceProfileController voiceProfileController,
            IArchitectureViewController? architectureViewController = null)
        {
            _widgetLauncher = widgetLauncher;
            _browserLauncher = browserLauncher;
            _windowsCommands = windowsCommands;
            _confirmationGate = confirmationGate;
            _sessionController = sessionController;
            _deepSearchMode = deepSearchMode;
            _voiceProfileController = voiceProfileController;
            _architectureViewController = architectureViewController;
        }

        public Task<string> HandleAsync(string userInput)
        {
            var text = (userInput ?? string.Empty).Trim();
            var lower = text.ToLowerInvariant();

            // Exact-phrase matches only (not StartsWith) — "shut down
            // chrome" must never be read as shutting Nova itself down.
            if (Array.IndexOf(SleepPhrases, lower) >= 0)
            {
                return _sessionController.SleepAsync();
            }

            if (Array.IndexOf(WakePhrases, lower) >= 0)
            {
                return _sessionController.WakeAsync();
            }

            if (Array.IndexOf(ShutdownPhrases, lower) >= 0)
            {
                // Shutting Nova down is disruptive enough to go through
                // the same confirmation gate 10.1B built for sensitive
                // actions, rather than firing on the first utterance.
                return Task.FromResult(_confirmationGate.RequestConfirmation("shut Nova down", ShutdownConfirmedAsync));
            }

            if (Array.IndexOf(DeepSearchOnPhrases, lower) >= 0)
            {
                return Task.FromResult(_deepSearchMode.Enable());
            }

            if (Array.IndexOf(DeepSearchOffPhrases, lower) >= 0)
            {
                return Task.FromResult(_deepSearchMode.Disable());
            }

            if (Array.IndexOf(VoiceOnePhrases, lower) >= 0)
            {
                return Task.FromResult(_voiceProfileController.SelectVoice(VoiceProfile.Maroon));
            }

            if (Array.IndexOf(VoiceTwoPhrases, lower) >= 0)
            {
                return Task.FromResult(_voiceProfileController.SelectVoice(VoiceProfile.Green));
            }

            if (Array.IndexOf(VoiceThreePhrases, lower) >= 0)
            {
                return Task.FromResult(_voiceProfileController.SelectVoice(VoiceProfile.Gold));
            }

            if (_architectureViewController != null)
            {
                if (Array.IndexOf(ShowArchitecturePhrases, lower) >= 0)
                {
                    _architectureViewController.Show();
                    return Task.FromResult("Showing the Nova connection architecture.");
                }

                if (Array.IndexOf(HideArchitecturePhrases, lower) >= 0)
                {
                    _architectureViewController.Hide();
                    return Task.FromResult("Hiding the Nova connection architecture.");
                }

                if (Array.IndexOf(ToggleArchitecturePhrases, lower) >= 0)
                {
                    _architectureViewController.Toggle();
                    return Task.FromResult("Toggled the Nova connection architecture.");
                }
            }

            if (text.StartsWith("open ", StringComparison.OrdinalIgnoreCase))
            {
                return HandleOpenCommandAsync(text.Substring(5).Trim());
            }

            if (text.StartsWith("close ", StringComparison.OrdinalIgnoreCase))
            {
                return RunHandlerAsync(WindowsActionType.CloseApp, text.Substring(6).Trim());
            }

            if (TryStripAnyPrefix(text, out var searchQuery, "search files for ", "search for ", "find files ", "find file ", "find a file ", "find "))
            {
                return RunHandlerAsync(WindowsActionType.SearchFiles, searchQuery);
            }

            if (TryStripAnyPrefix(text, out var folderName, "create a folder called ", "create folder called ", "make a new folder called ", "make a folder called ", "new folder called ", "create a folder ", "create folder ", "new folder "))
            {
                return RunHandlerAsync(WindowsActionType.CreateFolder, folderName);
            }

            if (text.StartsWith("rename ", StringComparison.OrdinalIgnoreCase))
            {
                return RunHandlerAsync(WindowsActionType.RenameItem, text.Substring(7).Trim());
            }

            if (text.StartsWith("copy ", StringComparison.OrdinalIgnoreCase))
            {
                return RunHandlerAsync(WindowsActionType.CopyFile, text.Substring(5).Trim());
            }

            Logger.LogInfo($"Recognized PC command (not yet actionable): \"{userInput}\"");
            return Task.FromResult(
                "I recognized that as a PC command, but I can't act on it yet.");
        }

        private async Task<string> HandleOpenCommandAsync(string remainder)
        {
            var (topic, isBrowserRequest, specificBrowser) = ExtractTopicAndBrowser(remainder);

            if (string.IsNullOrWhiteSpace(topic))
            {
                return "Open what, exactly?";
            }

            if (isBrowserRequest)
            {
                var url = _browserLauncher.ResolveUrlForTopic(topic);
                var opened = _browserLauncher.OpenUrl(url, specificBrowser);
                var where = specificBrowser ?? "your browser";

                return opened
                    ? $"Opening {topic} in {where}."
                    : $"I tried to open {topic} in {where}, but couldn't launch it.";
            }

            // Checked before the widget/app fallback since "X settings"
            // is a distinctive, unambiguous phrase — it should never be
            // shadowed by a same-named widget or misread as an app name.
            if (LooksLikeSettingsTarget(topic))
            {
                return await RunHandlerAsync(WindowsActionType.OpenSettings, topic);
            }

            if (_widgetLauncher.TryShowWidget(topic))
            {
                return $"Opening the {topic} widget.";
            }

            // Not a widget or an explicit browser request — hand off to
            // Windows control: either a file/folder path (or a known
            // shortcut like "documents"), or otherwise treated as an
            // application name to launch.
            var actionType = LooksLikeFileOrFolderTarget(topic)
                ? WindowsActionType.OpenFileOrFolder
                : WindowsActionType.OpenApp;

            return await RunHandlerAsync(actionType, topic);
        }

        private async Task<string> RunHandlerAsync(WindowsActionType actionType, string argumentText)
        {
            var handler = _windowsCommands.Get(actionType);
            if (handler == null)
            {
                Logger.LogWarning($"No Windows command handler registered for {actionType}.");
                return "I don't have a way to do that yet.";
            }

            if (handler.RequiresConfirmation)
            {
                var summary = DescribeForConfirmation(actionType, argumentText);
                return _confirmationGate.RequestConfirmation(summary, () => handler.ExecuteAsync(argumentText));
            }

            var result = await handler.ExecuteAsync(argumentText);
            return result.Message;
        }

        /// <summary>
        /// Generic enough to cover any handler that opts into
        /// RequiresConfirmation later, without this class needing to
        /// know the specifics of what each action type does.
        /// </summary>
        private static string DescribeForConfirmation(WindowsActionType actionType, string argumentText)
        {
            var target = (argumentText ?? string.Empty).Trim();
            return target.Length > 0 ? $"{actionType} \"{target}\"" : actionType.ToString();
        }

        /// <summary>
        /// Adapts ISessionController.ShutdownAsync's string result to
        /// the WindowsActionResult shape IConfirmationGate's pending
        /// action needs — kept here rather than changing the gate's
        /// contract for one caller.
        /// </summary>
        private async Task<WindowsActionResult> ShutdownConfirmedAsync()
        {
            var message = await _sessionController.ShutdownAsync();
            return WindowsActionResult.Ok(message);
        }

        private static bool LooksLikeSettingsTarget(string text)
        {
            var lower = text.Trim().ToLowerInvariant();
            return lower.Equals("settings", StringComparison.Ordinal) ||
                   lower.EndsWith(" settings", StringComparison.Ordinal);
        }

        private static bool LooksLikeFileOrFolderTarget(string text)
        {
            if (text.Contains('\\') || text.Contains('/') ||
                (text.Length >= 2 && char.IsLetter(text[0]) && text[1] == ':'))
            {
                return true;
            }

            var lower = text.ToLowerInvariant();
            return FolderShortcutWords.Any(lower.Contains);
        }

        private static bool TryStripAnyPrefix(string text, out string remainder, params string[] prefixes)
        {
            foreach (var prefix in prefixes)
            {
                if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    remainder = text.Substring(prefix.Length).Trim();
                    return true;
                }
            }

            remainder = string.Empty;
            return false;
        }

        /// <summary>
        /// Splits "X in Chrome" / "X in the browser" into (topic,
        /// isBrowserRequest, specificBrowserOrNull). Anything without an
        /// explicit platform mention returns (X, false, null) — default
        /// = Nova widget, per the routing rule this handler exists for.
        /// </summary>
        private static (string Topic, bool IsBrowserRequest, string? SpecificBrowser) ExtractTopicAndBrowser(string remainder)
        {
            var lower = remainder.ToLowerInvariant();

            foreach (var name in NamedBrowsers)
            {
                var marker = $" in {name}";
                var index = lower.IndexOf(marker, StringComparison.Ordinal);
                if (index >= 0)
                {
                    return (remainder.Substring(0, index).Trim(), true, name);
                }
            }

            foreach (var marker in GenericBrowserMarkers)
            {
                var index = lower.IndexOf(marker, StringComparison.Ordinal);
                if (index >= 0)
                {
                    return (remainder.Substring(0, index).Trim(), true, null);
                }
            }

            return (remainder, false, null);
        }
    }
}
