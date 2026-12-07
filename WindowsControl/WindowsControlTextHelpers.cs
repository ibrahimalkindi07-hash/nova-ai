using System;
using System.IO;

namespace Nova.WindowsControl
{
    /// <summary>
    /// Small shared parsing helpers for the "X to Y" phrasing that both
    /// RenameItemHandler and CopyFileHandler need, so neither one depends
    /// on the other.
    /// </summary>
    internal static class WindowsControlTextHelpers
    {
        public static (string? From, string? To) SplitOnTo(string text)
        {
            var normalized = (text ?? string.Empty).Trim();
            var index = normalized.IndexOf(" to ", StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                return (null, null);
            }

            var from = normalized.Substring(0, index).Trim().Trim('"');
            var to = normalized.Substring(index + 4).Trim().Trim('"');

            return from.Length == 0 || to.Length == 0 ? (null, null) : (from, to);
        }

        /// <summary>
        /// A bare filename (no path) is resolved relative to Documents,
        /// since that's the one safe, predictable default location for
        /// "basic" file actions rather than guessing at the user's intent
        /// across the whole disk.
        /// </summary>
        public static string ResolveInDocuments(string name)
        {
            return Path.IsPathRooted(name)
                ? name
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), name);
        }
    }
}
