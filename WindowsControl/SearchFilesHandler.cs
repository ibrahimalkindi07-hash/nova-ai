using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Utilities;

namespace Nova.WindowsControl
{
    /// <summary>
    /// Searches for files/folders by name under the user's own profile
    /// folder — never the whole disk or system folders — with a depth
    /// limit, a result cap, and common huge/irrelevant folders skipped,
    /// so this stays a quick "find my thing" lookup rather than turning
    /// into a slow full-disk scan. Purely read-only.
    /// </summary>
    public class SearchFilesHandler : IWindowsCommandHandler
    {
        private const int MaxResults = 15;
        private const int MaxDepth = 6;
        private const int MaxScanned = MaxResults * 4;

        private static readonly string[] SkipFolderNames =
        {
            "AppData", "node_modules", ".git", "$RECYCLE.BIN", "System Volume Information"
        };

        public WindowsActionType ActionType => WindowsActionType.SearchFiles;

        public Task<WindowsActionResult> ExecuteAsync(string argumentText)
        {
            var query = (argumentText ?? string.Empty).Trim();
            if (query.Length == 0)
            {
                return Task.FromResult(WindowsActionResult.Failed("Search for what, exactly?"));
            }

            return Task.Run(() =>
            {
                var root = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                var matches = new List<string>();

                try
                {
                    Search(root, query, matches, depth: 0);
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, $"Searching files for '{query}'");
                }

                if (matches.Count == 0)
                {
                    return WindowsActionResult.Failed($"I couldn't find anything matching \"{query}\".");
                }

                var shown = matches.Take(MaxResults).ToList();
                var summary = string.Join("; ", shown.Select(Path.GetFileName));
                var suffix = matches.Count > shown.Count ? $", and {matches.Count - shown.Count} more" : string.Empty;

                return WindowsActionResult.Ok($"I found {matches.Count} match(es) for \"{query}\": {summary}{suffix}.");
            });
        }

        private static void Search(string folder, string query, List<string> matches, int depth)
        {
            if (depth > MaxDepth || matches.Count >= MaxScanned)
            {
                return;
            }

            IEnumerable<string> entries;
            try
            {
                entries = Directory.EnumerateFileSystemEntries(folder);
            }
            catch (UnauthorizedAccessException)
            {
                return;
            }
            catch (IOException)
            {
                return;
            }

            foreach (var entry in entries)
            {
                var name = Path.GetFileName(entry);

                if (SkipFolderNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (name.Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    matches.Add(entry);
                    if (matches.Count >= MaxScanned)
                    {
                        return;
                    }
                }

                if (Directory.Exists(entry))
                {
                    Search(entry, query, matches, depth + 1);
                }
            }
        }
    }
}
