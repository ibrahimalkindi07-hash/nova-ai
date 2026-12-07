using System;
using System.IO;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Utilities;

namespace Nova.WindowsControl
{
    /// <summary>
    /// Copies a file ("copy X to Y"). Refuses to run if the destination
    /// already exists — copying never touches or removes the original,
    /// and never overwrites an existing file, so this needs no
    /// confirmation.
    /// </summary>
    public class CopyFileHandler : IWindowsCommandHandler
    {
        public WindowsActionType ActionType => WindowsActionType.CopyFile;

        public Task<WindowsActionResult> ExecuteAsync(string argumentText)
        {
            var (from, to) = WindowsControlTextHelpers.SplitOnTo(argumentText);
            if (from == null || to == null)
            {
                return Task.FromResult(WindowsActionResult.Failed("Copy what to what? Try \"copy X to Y\"."));
            }

            var fromPath = WindowsControlTextHelpers.ResolveInDocuments(from);

            if (!File.Exists(fromPath))
            {
                return Task.FromResult(WindowsActionResult.Failed($"I couldn't find the file \"{from}\" to copy."));
            }

            var toPath = Path.IsPathRooted(to) || to.Contains('\\') || to.Contains('/')
                ? to
                : Path.Combine(Path.GetDirectoryName(fromPath) ?? string.Empty, to);

            if (File.Exists(toPath))
            {
                return Task.FromResult(WindowsActionResult.Failed($"\"{to}\" already exists — not copying over it."));
            }

            try
            {
                File.Copy(fromPath, toPath, overwrite: false);
                Logger.LogInfo($"Copied '{fromPath}' to '{toPath}'.");
                return Task.FromResult(WindowsActionResult.Ok($"Copied \"{from}\" to \"{to}\"."));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, $"Copying '{fromPath}' to '{toPath}'");
                return Task.FromResult(WindowsActionResult.Failed($"I couldn't copy \"{from}\"."));
            }
        }
    }
}
