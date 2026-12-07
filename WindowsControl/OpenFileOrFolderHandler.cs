using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Utilities;

namespace Nova.WindowsControl
{
    /// <summary>
    /// Opens a file or folder — a literal path, or a handful of common
    /// friendly folder names (documents, downloads, desktop, ...).
    /// Opening a folder launches File Explorer there; opening a file
    /// launches its default associated application — both via the same
    /// shell-execute call.
    /// </summary>
    public class OpenFileOrFolderHandler : IWindowsCommandHandler
    {
        private static readonly Dictionary<string, Func<string>> KnownFolders = new(StringComparer.OrdinalIgnoreCase)
        {
            ["documents"] = () => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            ["my documents"] = () => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            ["desktop"] = () => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            ["pictures"] = () => Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            ["photos"] = () => Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            ["music"] = () => Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            ["videos"] = () => Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            ["downloads"] = () => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
        };

        public WindowsActionType ActionType => WindowsActionType.OpenFileOrFolder;

        public Task<WindowsActionResult> ExecuteAsync(string argumentText)
        {
            var target = (argumentText ?? string.Empty).Trim().Trim('"');
            if (target.Length == 0)
            {
                return Task.FromResult(WindowsActionResult.Failed("Open what, exactly?"));
            }

            var path = KnownFolders.TryGetValue(target, out var resolver) ? resolver() : target;

            if (!File.Exists(path) && !Directory.Exists(path))
            {
                return Task.FromResult(WindowsActionResult.Failed($"I couldn't find \"{target}\"."));
            }

            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                Logger.LogInfo($"Opened: {path}");
                return Task.FromResult(WindowsActionResult.Ok($"Opening {target}."));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, $"Opening '{path}'");
                return Task.FromResult(WindowsActionResult.Failed($"I found \"{target}\", but couldn't open it."));
            }
        }
    }
}
