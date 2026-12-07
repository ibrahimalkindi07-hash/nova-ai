using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core.Agent;
using Nova.Orchestrator.Agent;
using Nova.Orchestrator.Agent.Tools;
using Nova.Utilities;
using Nova.WindowsControl;

namespace Nova.Core
{
    public sealed class OfflineCore : IOfflineCore
    {
        private readonly IMemoryStore _memoryStore;
        private readonly IRelevantMemoryRetriever _memoryRetriever;
        private readonly WindowsCommandRegistry _windowsCommands;
        private readonly IAgentToolRegistry _toolRegistry;
        private readonly IConnectivityMonitor _connectivity;

        public bool IsOfflineMode => _connectivity.CurrentState == ConnectivityState.Offline;

        public OfflineCore(
            IMemoryStore memoryStore,
            IRelevantMemoryRetriever memoryRetriever,
            WindowsCommandRegistry windowsCommands,
            IAgentToolRegistry toolRegistry,
            IConnectivityMonitor connectivity)
        {
            _memoryStore = memoryStore;
            _memoryRetriever = memoryRetriever;
            _windowsCommands = windowsCommands;
            _toolRegistry = toolRegistry;
            _connectivity = connectivity;
        }

        public async Task<string> HandleOfflineRequestAsync(string userInput, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(userInput))
                return string.Empty;

            var lower = userInput.ToLowerInvariant();

            var memories = _memoryRetriever.RetrieveRelevant(userInput, 3);
            var memoryContext = memories.Count > 0
                ? $"\n[Context from memory: {string.Join("; ", memories.Select(m => $"{m.Category}: {m.Content}"))}]"
                : string.Empty;

            if (ContainsAny(lower, "open", "launch", "start") && ContainsAny(lower, "app", "application", "program"))
            {
                return await ExecuteWindowsCommandAsync("open", userInput);
            }

            if (ContainsAny(lower, "close", "exit", "quit", "kill") && ContainsAny(lower, "app", "application", "program"))
            {
                return await ExecuteWindowsCommandAsync("close", userInput);
            }

            if (ContainsAny(lower, "search", "find", "look for") && ContainsAny(lower, "file", "folder", "document"))
            {
                return await ExecuteWindowsCommandAsync("search", userInput);
            }

            if (ContainsAny(lower, "create", "make", "new") && ContainsAny(lower, "folder", "directory"))
            {
                return await ExecuteWindowsCommandAsync("create_folder", userInput);
            }

            if (ContainsAny(lower, "list", "show") && ContainsAny(lower, "file", "folder", "directory", "contents"))
            {
                return await ExecuteFileListAsync(userInput);
            }

            if (ContainsAny(lower, "read", "open") && ContainsAny(lower, "file", "text", "document"))
            {
                return await ExecuteFileReadAsync(userInput);
            }

            if (ContainsAny(lower, "system", "cpu", "ram", "memory", "disk", "storage", "network", "process"))
            {
                return await ExecuteSystemInfoAsync(userInput);
            }

            if (ContainsAny(lower, "task", "todo", "remind"))
            {
                return await ExecuteTaskCommandAsync(userInput);
            }

            if (ContainsAny(lower, "calendar", "event", "appointment", "meeting"))
            {
                return await ExecuteCalendarCommandAsync(userInput);
            }

            if (ContainsAny(lower, "calculate", "math", "compute", "+", "-", "*", "/", "="))
            {
                return ExecuteCalculation(userInput);
            }

            if (ContainsAny(lower, "time", "date", "clock"))
            {
                return $"Current time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}";
            }

            if (ContainsAny(lower, "memory", "remember", "recall", "what did i"))
            {
                return ExecuteMemoryCommand(userInput, memories);
            }

            return $"I'm currently offline and can't use AI models. I can still help with: {string.Join(", ", GetAvailableOfflineCapabilities())}. {memoryContext}";
        }

        private async Task<string> ExecuteWindowsCommandAsync(string action, string input)
        {
            try
            {
                var handler = action switch
                {
                    "open" => _windowsCommands.Get(WindowsActionType.OpenApp),
                    "close" => _windowsCommands.Get(WindowsActionType.CloseApp),
                    "search" => _windowsCommands.Get(WindowsActionType.SearchFiles),
                    "create_folder" => _windowsCommands.Get(WindowsActionType.CreateFolder),
                    _ => null
                };

                if (handler == null)
                    return $"Offline: {action} command not available.";

                var arg = ExtractArgument(input, action);
                var result = await handler.ExecuteAsync(arg);
                return result.Success ? $"Offline: {result.Message}" : $"Offline: Failed - {result.Message}";
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, $"OfflineCore {action}");
                return $"Offline: Error executing {action}: {ex.Message}";
            }
        }

        private async Task<string> ExecuteFileListAsync(string input)
        {
            try
            {
                var path = ExtractPath(input) ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!Directory.Exists(path))
                    return $"Offline: Directory not found: {path}";

                var entries = new List<string>();
                foreach (var d in Directory.EnumerateDirectories(path).Take(50))
                    entries.Add($"[DIR]  {Path.GetFileName(d)}");
                foreach (var f in Directory.EnumerateFiles(path).Take(50))
                    entries.Add($"[FILE] {Path.GetFileName(f)}");

                return entries.Count == 0
                    ? $"Offline: {path} is empty."
                    : $"Offline: {entries.Count} entries in {path}.\n{string.Join("\n", entries)}";
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "OfflineCore file_list");
                return $"Offline: Error listing files: {ex.Message}";
            }
        }

        private async Task<string> ExecuteFileReadAsync(string input)
        {
            try
            {
                var path = ExtractPath(input);
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                    return $"Offline: File not found: {path}";

                const int maxBytes = 64 * 1024;
                var info = new FileInfo(path);
                if (info.Length > maxBytes)
                    return $"Offline: {path} is {info.Length} bytes — too large to read in full.";

                var content = File.ReadAllText(path);
                return $"Offline: Read {info.Length} bytes from {path}.\n{content}";
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "OfflineCore file_read");
                return $"Offline: Error reading file: {ex.Message}";
            }
        }

        private async Task<string> ExecuteSystemInfoAsync(string input)
        {
            try
            {
                var drives = DriveInfo.GetDrives().Where(d => d.IsReady).ToList();
                var storageInfo = drives.Select(d => $"{d.Name} {d.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0):0.0} GB free of {d.TotalSize / (1024.0 * 1024.0 * 1024.0):0.0} GB");

                var lines = new List<string>
                {
                    $"OS: {Environment.OSVersion}",
                    $"Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                    $"User: {Environment.UserName}",
                    $"Machine: {Environment.MachineName}",
                    $"Working dir: {Environment.CurrentDirectory}",
                    $"Processes: {Process.GetProcesses().Length}",
                    "Storage:",
                    string.Join("\n", storageInfo)
                };

                return "Offline System Info:\n" + string.Join("\n", lines);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "OfflineCore system_info");
                return $"Offline: Error getting system info: {ex.Message}";
            }
        }

        private async Task<string> ExecuteTaskCommandAsync(string input)
        {
            return "Offline: Task management requires the TaskStore. Use the sidebar or chat when online for full task features.";
        }

        private async Task<string> ExecuteCalendarCommandAsync(string input)
        {
            return "Offline: Calendar requires the CalendarStore. Use the sidebar or chat when online for full calendar features.";
        }

        private string ExecuteCalculation(string input)
        {
            try
            {
                var expr = ExtractExpression(input);
                if (string.IsNullOrWhiteSpace(expr))
                    return "Offline: Could not parse calculation.";

                var result = new System.Data.DataTable().Compute(expr, null);
                return $"Offline: {expr} = {result}";
            }
            catch
            {
                return "Offline: Could not compute that expression.";
            }
        }

        private string ExecuteMemoryCommand(string input, IReadOnlyList<MemoryEntry> memories)
        {
            if (memories.Count == 0)
                return "Offline: No relevant memories found.";

            var lines = memories.Select(m => $"- [{m.Category}] {m.Content}").ToList();
            return $"Offline: Found {memories.Count} relevant memor{(memories.Count == 1 ? "y" : "ies")}:\n{string.Join("\n", lines)}";
        }

        public IEnumerable<string> GetAvailableOfflineCapabilities()
        {
            return new[]
            {
                "Open/close applications",
                "File search, list, read, create folders",
                "System information (CPU, RAM, disk, network, processes)",
                "Basic calculations",
                "Time/date",
                "Memory search/recall",
                "Local task/calendar viewing (limited)"
            };
        }

        private static bool ContainsAny(string text, params string[] keywords)
        {
            return keywords.Any(k => text.Contains(k, StringComparison.OrdinalIgnoreCase));
        }

        private static string? ExtractArgument(string input, string action)
        {
            var lower = input.ToLowerInvariant();
            var idx = lower.IndexOf(action, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                var after = input.Substring(idx + action.Length).Trim();
                var words = after.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length > 0)
                    return string.Join(" ", words.SkipWhile(w => w.Equals("the", StringComparison.OrdinalIgnoreCase) || w.Equals("app", StringComparison.OrdinalIgnoreCase) || w.Equals("application", StringComparison.OrdinalIgnoreCase)));
            }
            return input;
        }

        private static string? ExtractPath(string input)
        {
            var words = input.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var word in words)
            {
                if (word.Contains(":") || word.Contains("\\") || word.Contains("/"))
                    return word.Trim('"', '\'');
                if (Directory.Exists(word) || File.Exists(word))
                    return word;
            }
            return null;
        }

        private static string ExtractExpression(string input)
        {
            var lower = input.ToLowerInvariant();
            var keywords = new[] { "calculate", "compute", "math", "what is", "what's" };
            foreach (var kw in keywords)
            {
                var idx = lower.IndexOf(kw, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0)
                {
                    return input.Substring(idx + kw.Length).Trim().Trim('?', '.');
                }
            }
            return input;
        }
    }
}