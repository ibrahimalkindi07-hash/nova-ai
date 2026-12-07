using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Core.Agent;
using Nova.Utilities;
using Nova.WindowsControl;

namespace Nova.Orchestrator.Agent.Tools
{
    /// <summary>
    /// Opens a Windows application by name. Wraps the existing
    /// <see cref="OpenAppHandler"/> so the agent can call it as a
    /// tool, with the same safety characteristics.
    /// </summary>
    public sealed class WindowsOpenAppTool : AgentToolBase
    {
        private readonly WindowsCommandRegistry _registry;
        public WindowsOpenAppTool(WindowsCommandRegistry registry)
            : base("windows_open_app", "Open a Windows application by name (e.g. 'notepad', 'chrome', 'spotify'). Parameter: app_name (string).", ToolCategory.Windows)
        {
            _registry = registry;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var app = p.GetString("app_name");
            if (string.IsNullOrWhiteSpace(app))
            {
                return ToolResult.Failure("Missing required parameter 'app_name'.");
            }
            var handler = _registry.Get(WindowsActionType.OpenApp);
            if (handler == null) return ToolResult.Failure("No OpenApp handler is registered.");
            var result = await handler.ExecuteAsync(app);
            return result.Success
                ? ToolResult.Ok($"Opened {app}.")
                : ToolResult.Failure($"Couldn't open {app}: {result.Message}");
        }
    }

    /// <summary>
    /// Closes a Windows application by name.
    /// </summary>
    public sealed class WindowsCloseAppTool : AgentToolBase
    {
        private readonly WindowsCommandRegistry _registry;
        public WindowsCloseAppTool(WindowsCommandRegistry registry)
            : base("windows_close_app", "Close a running Windows application by name. Parameter: app_name (string).", ToolCategory.Windows)
        {
            _registry = registry;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var app = p.GetString("app_name");
            if (string.IsNullOrWhiteSpace(app)) return ToolResult.Failure("Missing required parameter 'app_name'.");
            var handler = _registry.Get(WindowsActionType.CloseApp);
            if (handler == null) return ToolResult.Failure("No CloseApp handler is registered.");
            var result = await handler.ExecuteAsync(app);
            return result.Success
                ? ToolResult.Ok($"Closed {app}.")
                : ToolResult.Failure($"Couldn't close {app}: {result.Message}");
        }
    }

    /// <summary>
    /// Searches the file system for files matching a query.
    /// </summary>
    public sealed class FileSearchTool : AgentToolBase
    {
        private readonly WindowsCommandRegistry _registry;
        public FileSearchTool(WindowsCommandRegistry registry)
            : base("file_search", "Search the file system for files matching a name. Parameters: query (string), directory (string, optional, defaults to user profile).", ToolCategory.FileSystem, timeoutMs: 60_000)
        {
            _registry = registry;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var query = p.GetString("query");
            var directory = p.GetString("directory", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            if (string.IsNullOrWhiteSpace(query)) return ToolResult.Failure("Missing required parameter 'query'.");
            var handler = _registry.Get(WindowsActionType.SearchFiles);
            if (handler == null) return ToolResult.Failure("No SearchFiles handler is registered.");
            var arg = string.IsNullOrWhiteSpace(directory) ? query : $"{query} in {directory}";
            var result = await handler.ExecuteAsync(arg);
            return result.Success
                ? ToolResult.Ok($"Searched for '{query}'.", result.Message)
                : ToolResult.Failure($"File search failed: {result.Message}");
        }
    }

    /// <summary>
    /// Lists the files / directories in a path.
    /// </summary>
    public sealed class FileListTool : AgentToolBase
    {
        public FileListTool()
            : base("file_list", "List the immediate contents of a directory. Parameter: path (string, optional — defaults to current directory or user profile).", ToolCategory.FileSystem)
        { }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            try
            {
                var path = p.GetString("path");
                if (string.IsNullOrWhiteSpace(path)) path = Environment.CurrentDirectory;
                if (!Directory.Exists(path)) return Task.FromResult(ToolResult.Failure($"Directory not found: {path}"));
                var entries = new List<string>();
                foreach (var d in Directory.EnumerateDirectories(path)) entries.Add("[DIR]  " + Path.GetFileName(d));
                foreach (var f in Directory.EnumerateFiles(path)) entries.Add("[FILE] " + Path.GetFileName(f));
                if (entries.Count == 0) return Task.FromResult(ToolResult.Ok($"{path} is empty."));
                var data = new Dictionary<string, object?> { ["path"] = path, ["count"] = entries.Count };
                return Task.FromResult(ToolResult.Ok($"{entries.Count} entries in {path}.", string.Join("\n", entries.Take(200)), data));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "file_list tool");
                return Task.FromResult(ToolResult.Failure(ex.Message));
            }
        }
    }

    /// <summary>
    /// Reads the contents of a text file (capped at 64KB so a
    /// runaway tool call can't dump a 2 GB log into the agent's
    /// context).
    /// </summary>
    public sealed class FileReadTool : AgentToolBase
    {
        private const int MaxBytes = 64 * 1024;
        public FileReadTool()
            : base("file_read", "Read the text contents of a file. Parameter: path (string).", ToolCategory.FileSystem)
        { }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            try
            {
                var path = p.GetString("path");
                if (string.IsNullOrWhiteSpace(path)) return Task.FromResult(ToolResult.Failure("Missing required parameter 'path'."));
                if (!File.Exists(path)) return Task.FromResult(ToolResult.Failure($"File not found: {path}"));
                var info = new FileInfo(path);
                var size = info.Length;
                if (size > MaxBytes)
                {
                    return Task.FromResult(ToolResult.Ok($"{path} is {size} bytes — too large to read in full. Use a targeted tool or specify a smaller range."));
                }
                var content = File.ReadAllText(path);
                return Task.FromResult(ToolResult.Ok($"Read {size} bytes from {path}.", content));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "file_read tool");
                return Task.FromResult(ToolResult.Failure(ex.Message));
            }
        }
    }

    /// <summary>
    /// Creates a folder (idempotent — succeeds if the folder
    /// already exists, which matches the existing handler's
    /// behavior).
    /// </summary>
    public sealed class CreateFolderTool : AgentToolBase
    {
        private readonly WindowsCommandRegistry _registry;
        public CreateFolderTool(WindowsCommandRegistry registry)
            : base("create_folder", "Create a folder at the given path. Parameter: path (string).", ToolCategory.FileSystem)
        {
            _registry = registry;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var path = p.GetString("path");
            if (string.IsNullOrWhiteSpace(path)) return ToolResult.Failure("Missing required parameter 'path'.");
            var handler = _registry.Get(WindowsActionType.CreateFolder);
            if (handler == null) return ToolResult.Failure("No CreateFolder handler is registered.");
            var result = await handler.ExecuteAsync(path);
            return result.Success
                ? ToolResult.Ok($"Folder ready: {path}.", result.Message)
                : ToolResult.Failure($"Create folder failed: {result.Message}");
        }
    }

    /// <summary>
    /// Opens a URL or topic in the browser via the existing
    /// <see cref="Nova.Browser.BrowserLauncher"/>.
    /// </summary>
    public sealed class BrowserOpenTool : AgentToolBase
    {
        private readonly Nova.Browser.BrowserLauncher _launcher;
        public BrowserOpenTool(Nova.Browser.BrowserLauncher launcher)
            : base("browser_open", "Open a URL or named topic in the default browser. Parameter: url_or_topic (string), browser (string, optional, e.g. 'chrome').", ToolCategory.Browser)
        {
            _launcher = launcher;
        }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var topic = p.GetString("url_or_topic");
            if (string.IsNullOrWhiteSpace(topic)) return Task.FromResult(ToolResult.Failure("Missing required parameter 'url_or_topic'."));
            var browser = p.GetString("browser");
            var url = _launcher.ResolveUrlForTopic(topic);
            var opened = _launcher.OpenUrl(url, string.IsNullOrWhiteSpace(browser) ? null : browser);
            return Task.FromResult(opened
                ? ToolResult.Ok($"Opened {topic} in {(string.IsNullOrWhiteSpace(browser) ? "default browser" : browser)}.", $"URL: {url}")
                : ToolResult.Failure($"Browser failed to open {topic}."));
        }
    }

    /// <summary>
    /// Stores a piece of information into Nova's long-term memory.
    /// </summary>
    public sealed class MemoryRememberTool : AgentToolBase
    {
        private readonly IMemoryStore _store;
        public MemoryRememberTool(IMemoryStore store)
            : base("memory_remember", "Remember a fact for future reference. Parameters: content (string), category (string — one of: Name, Preference, Project, Routine, ImportantDate, ExamDate, Task, ConversationContext), tags (string, optional, comma-separated).", ToolCategory.Memory)
        {
            _store = store;
        }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var content = p.GetString("content");
            if (string.IsNullOrWhiteSpace(content)) return Task.FromResult(ToolResult.Failure("Missing required parameter 'content'."));
            var categoryText = p.GetString("category", "ConversationContext");
            if (!Enum.TryParse<MemoryCategory>(categoryText, true, out var category)) category = MemoryCategory.ConversationContext;
            var tagsText = p.GetString("tags");
            var tags = string.IsNullOrWhiteSpace(tagsText)
                ? null
                : tagsText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var entry = _store.Remember(category, content, tags);
            return Task.FromResult(ToolResult.Ok($"Remembered [{entry.Category}]: {content}"));
        }
    }

    /// <summary>
    /// Recalls memories relevant to a query — the agent uses this
    /// when it needs to look up prior context (e.g. "what project
    /// was I working on?").
    /// </summary>
    public sealed class MemoryRecallTool : AgentToolBase
    {
        private readonly IRelevantMemoryRetriever _retriever;
        public MemoryRecallTool(IRelevantMemoryRetriever retriever)
            : base("memory_recall", "Search long-term memory for facts relevant to a query. Parameters: query (string), limit (int, optional, default 5).", ToolCategory.Memory)
        {
            _retriever = retriever;
        }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var query = p.GetString("query");
            if (string.IsNullOrWhiteSpace(query)) return Task.FromResult(ToolResult.Failure("Missing required parameter 'query'."));
            var limit = Math.Max(1, Math.Min(20, p.GetInt("limit", 5)));
            var hits = _retriever.RetrieveRelevant(query, limit);
            if (hits.Count == 0) return Task.FromResult(ToolResult.Ok($"No memories matched '{query}'."));
            var summary = string.Join("\n", hits.Select(h => $"- [{h.Category}] {h.Content}"));
            return Task.FromResult(ToolResult.Ok($"Found {hits.Count} relevant memor{(hits.Count == 1 ? "y" : "ies")}.", summary));
        }
    }

    /// <summary>
    /// Returns system information: OS, time, CPU, memory, current
    /// user, current working directory. Used by the agent to make
    /// informed decisions (e.g. "what's the time", "where am I").
    /// </summary>
    public sealed class SystemInfoTool : AgentToolBase
    {
        public SystemInfoTool()
            : base("system_info", "Get current system information: OS, time, memory, disk, current working directory. No parameters required.", ToolCategory.SystemInfo)
        { }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            try
            {
                var lines = new List<string>
                {
                    $"OS: {Environment.OSVersion}",
                    $"Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss zzz}",
                    $"User: {Environment.UserName}",
                    $"Machine: {Environment.MachineName}",
                    $"Working dir: {Environment.CurrentDirectory}",
                    $"64-bit OS: {Environment.Is64BitOperatingSystem}, 64-bit process: {Environment.Is64BitProcess}",
                };
                return Task.FromResult(ToolResult.Ok("System info collected.", string.Join("\n", lines)));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "system_info tool");
                return Task.FromResult(ToolResult.Failure(ex.Message));
            }
        }
    }

    /// <summary>
    /// Lists running processes — agent can use it to "see what's
    /// open" before deciding what to close.
    /// </summary>
    public sealed class ProcessListTool : AgentToolBase
    {
        public ProcessListTool()
            : base("process_list", "List currently running processes. Optional parameter: name_contains (string) to filter by name.", ToolCategory.Process, timeoutMs: 15_000)
        { }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            try
            {
                var filter = p.GetString("name_contains");
                var procs = Process.GetProcesses();
                IEnumerable<Process> filtered = procs;
                if (!string.IsNullOrWhiteSpace(filter))
                {
                    var f = filter.ToLowerInvariant();
                    filtered = procs.Where(x => x.ProcessName.ToLowerInvariant().Contains(f));
                }
                var lines = filtered
                    .OrderBy(x => x.ProcessName)
                    .Take(200)
                    .Select(x => $"{x.Id,6}  {x.ProcessName}")
                    .ToList();
                if (lines.Count == 0) return Task.FromResult(ToolResult.Ok($"No processes matched '{filter}'."));
                return Task.FromResult(ToolResult.Ok($"{lines.Count} process(es).", string.Join("\n", lines)));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "process_list tool");
                return Task.FromResult(ToolResult.Failure(ex.Message));
            }
        }
    }

    /// <summary>
    /// Shows a widget in the Nova UI by name. The widget must be
    /// registered with <see cref="IWidgetLauncher"/>; currently
    /// only the News placeholder is.
    /// </summary>
    public sealed class WidgetOpenTool : AgentToolBase
    {
        private readonly IWidgetLauncher _launcher;
        public WidgetOpenTool(IWidgetLauncher launcher)
            : base("widget_open", "Open a widget inside Nova (e.g. 'news'). Parameter: name (string).", ToolCategory.Widget)
        {
            _launcher = launcher;
        }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var name = p.GetString("name");
            if (string.IsNullOrWhiteSpace(name)) return Task.FromResult(ToolResult.Failure("Missing required parameter 'name'."));
            var ok = _launcher.TryShowWidget(name);
            return Task.FromResult(ok
                ? ToolResult.Ok($"Opened the {name} widget.")
                : ToolResult.Failure($"No widget named '{name}' is registered."));
        }
    }

    /// <summary>
    /// Runs a named automation workflow via the existing
    /// <see cref="IAutomationEngine"/>.
    /// </summary>
    public sealed class WorkflowRunTool : AgentToolBase
    {
        private readonly IAutomationEngine _engine;
        public WorkflowRunTool(IAutomationEngine engine)
            : base("workflow_run", "Run a named automation workflow (e.g. 'coding'). Parameter: name (string).", ToolCategory.Automation, timeoutMs: 120_000)
        {
            _engine = engine;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var name = p.GetString("name");
            if (string.IsNullOrWhiteSpace(name)) return ToolResult.Failure("Missing required parameter 'name'.");
            var reply = await _engine.HandleAutomationRequestAsync("start " + name);
            return ToolResult.Ok(reply);
        }
    }

    /// <summary>
    /// Triggers an emergency stop on whatever automation is
    /// currently running. The agent uses this if a step seems to
    /// be hanging or a workflow is going wrong.
    /// </summary>
    public sealed class AutomationStopTool : AgentToolBase
    {
        private readonly IAutomationEngine _engine;
        public AutomationStopTool(IAutomationEngine engine)
            : base("automation_stop", "Trigger an emergency stop on the currently-running workflow, if any. No parameters required.", ToolCategory.Automation)
        {
            _engine = engine;
        }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var reply = _engine.EmergencyStop();
            return Task.FromResult(ToolResult.Ok(reply));
        }
    }

    /// <summary>
    /// Controls Nova's own operating mode — sleep / wake / shutdown.
    /// Confirmation required for shutdown.
    /// </summary>
    public sealed class SessionControlTool : AgentToolBase
    {
        private readonly ISessionController _session;
        public SessionControlTool(ISessionController session)
            : base("session_control", "Change Nova's operating mode. Parameter: action (string — 'sleep', 'wake', or 'shutdown').", ToolCategory.General, requiresConfirmation: true)
        {
            _session = session;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var action = p.GetString("action").ToLowerInvariant();
            return action switch
            {
                "sleep" => ToolResult.Ok(await _session.SleepAsync()),
                "wake" => ToolResult.Ok(await _session.WakeAsync()),
                "shutdown" => ToolResult.Ok(await _session.ShutdownAsync()),
                _ => ToolResult.Failure($"Unknown session action '{action}'. Use 'sleep', 'wake', or 'shutdown'.")
            };
        }
    }
}
