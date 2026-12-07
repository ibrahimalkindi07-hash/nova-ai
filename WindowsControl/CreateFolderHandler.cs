using System;
using System.IO;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Utilities;

namespace Nova.WindowsControl
{
    /// <summary>
    /// Creates a new folder under Documents (or at a given rooted path).
    /// Refuses to run if something already exists at that path — purely
    /// additive, never overwrites anything, so this needs no confirmation.
    /// </summary>
    public class CreateFolderHandler : IWindowsCommandHandler
    {
        public WindowsActionType ActionType => WindowsActionType.CreateFolder;

        public Task<WindowsActionResult> ExecuteAsync(string argumentText)
        {
            var name = (argumentText ?? string.Empty).Trim().Trim('"');
            if (name.Length == 0)
            {
                return Task.FromResult(WindowsActionResult.Failed("Create a folder with what name?"));
            }

            var path = WindowsControlTextHelpers.ResolveInDocuments(name);

            if (Directory.Exists(path) || File.Exists(path))
            {
                return Task.FromResult(WindowsActionResult.Failed($"\"{name}\" already exists — not creating over it."));
            }

            try
            {
                Directory.CreateDirectory(path);
                Logger.LogInfo($"Created folder: {path}");
                return Task.FromResult(WindowsActionResult.Ok($"Created the folder \"{name}\"."));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, $"Creating folder '{path}'");
                return Task.FromResult(WindowsActionResult.Failed($"I couldn't create \"{name}\"."));
            }
        }
    }
}
