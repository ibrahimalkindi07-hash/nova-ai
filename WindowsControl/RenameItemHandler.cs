using System;
using System.IO;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Utilities;

namespace Nova.WindowsControl
{
    /// <summary>
    /// Renames a file or folder ("rename X to Y"). Refuses to run if the
    /// new name already exists — never overwrites anything — so this
    /// needs no confirmation.
    /// </summary>
    public class RenameItemHandler : IWindowsCommandHandler
    {
        public WindowsActionType ActionType => WindowsActionType.RenameItem;

        public Task<WindowsActionResult> ExecuteAsync(string argumentText)
        {
            var (from, to) = WindowsControlTextHelpers.SplitOnTo(argumentText);
            if (from == null || to == null)
            {
                return Task.FromResult(WindowsActionResult.Failed("Rename what to what? Try \"rename X to Y\"."));
            }

            var fromPath = WindowsControlTextHelpers.ResolveInDocuments(from);

            if (!File.Exists(fromPath) && !Directory.Exists(fromPath))
            {
                return Task.FromResult(WindowsActionResult.Failed($"I couldn't find \"{from}\" to rename."));
            }

            var directory = Path.GetDirectoryName(fromPath) ?? string.Empty;
            var toPath = Path.Combine(directory, to);

            if (File.Exists(toPath) || Directory.Exists(toPath))
            {
                return Task.FromResult(WindowsActionResult.Failed($"\"{to}\" already exists — not renaming over it."));
            }

            try
            {
                if (File.Exists(fromPath))
                {
                    File.Move(fromPath, toPath);
                }
                else
                {
                    Directory.Move(fromPath, toPath);
                }

                Logger.LogInfo($"Renamed '{fromPath}' to '{toPath}'.");
                return Task.FromResult(WindowsActionResult.Ok($"Renamed \"{from}\" to \"{to}\"."));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, $"Renaming '{fromPath}'");
                return Task.FromResult(WindowsActionResult.Failed($"I couldn't rename \"{from}\"."));
            }
        }
    }
}
