using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core.Agent;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent.Tools
{
    /// <summary>
    /// Adds a calendar event. Parameters: title (string),
    /// start (ISO local time, e.g. "2026-08-25 14:00"), end
    /// (ISO local time, optional — defaults to start+1h),
    /// location (string, optional), notes (string, optional).
    /// </summary>
    public sealed class CalendarAddTool : AgentToolBase
    {
        private readonly CalendarStore _store;
        public CalendarAddTool(CalendarStore store) : base("calendar_add", "Add a calendar event. Parameters: title (string), start (string, ISO local datetime), end (string, optional), location (string, optional), notes (string, optional).", ToolCategory.Memory, timeoutMs: 5_000) { _store = store; }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            try
            {
                var title = p.GetString("title");
                var startText = p.GetString("start");
                if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(startText))
                    return Task.FromResult(ToolResult.Failure("Missing 'title' or 'start'."));
                if (!DateTime.TryParse(startText, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var startLocal))
                    return Task.FromResult(ToolResult.Failure($"Couldn't parse start time '{startText}'."));
                var endText = p.GetString("end");
                if (!DateTime.TryParse(endText, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var endLocal))
                    endLocal = startLocal.AddHours(1);
                var ev = new CalendarEvent
                {
                    Title = title,
                    StartUtc = startLocal.ToUniversalTime(),
                    EndUtc = endLocal.ToUniversalTime(),
                    Location = p.GetString("location"),
                    Notes = p.GetString("notes")
                };
                _store.Add(ev);
                return Task.FromResult(ToolResult.Ok($"Added '{title}' on {startLocal:yyyy-MM-dd HH:mm}."));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "calendar_add tool");
                return Task.FromResult(ToolResult.Failure(ex.Message));
            }
        }
    }

    /// <summary>
    /// Lists upcoming calendar events.
    /// </summary>
    public sealed class CalendarListTool : AgentToolBase
    {
        private readonly CalendarStore _store;
        public CalendarListTool(CalendarStore store) : base("calendar_list", "List upcoming calendar events. Optional parameter: max (int, default 10).", ToolCategory.Memory) { _store = store; }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var max = Math.Max(1, Math.Min(50, p.GetInt("max", 10)));
            var events = _store.Upcoming(max);
            if (events.Count == 0) return Task.FromResult(ToolResult.Ok("No upcoming events."));
            var lines = events.Select(e => $"- {e.StartUtc.ToLocalTime():yyyy-MM-dd HH:mm}  {e.Title}" + (string.IsNullOrWhiteSpace(e.Location) ? "" : $" @ {e.Location}"));
            return Task.FromResult(ToolResult.Ok($"{events.Count} upcoming event(s).", string.Join("\n", lines)));
        }
    }

    /// <summary>
    /// Adds a task to the local task list. Parameters: title
    /// (string), project (string, optional), due (string, optional
    /// ISO local datetime).
    /// </summary>
    public sealed class TaskAddTool : AgentToolBase
    {
        private readonly TaskStore _store;
        public TaskAddTool(TaskStore store) : base("task_add", "Add a task to the to-do list. Parameters: title (string), project (string, optional), due (string, optional, ISO local datetime).", ToolCategory.Memory) { _store = store; }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var title = p.GetString("title");
            if (string.IsNullOrWhiteSpace(title)) return Task.FromResult(ToolResult.Failure("Missing 'title'."));
            DateTime? dueUtc = null;
            var dueText = p.GetString("due");
            if (!string.IsNullOrWhiteSpace(dueText) && DateTime.TryParse(dueText, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var parsed))
            {
                dueUtc = parsed.ToUniversalTime();
            }
            var project = p.GetString("project");
            var item = _store.Add(title, string.IsNullOrWhiteSpace(project) ? null : project, dueUtc);
            return Task.FromResult(ToolResult.Ok($"Added task '{item.Title}'."));
        }
    }

    /// <summary>
    /// Lists open tasks. Optional parameter: project (string) to
    /// filter by project name.
    /// </summary>
    public sealed class TaskListTool : AgentToolBase
    {
        private readonly TaskStore _store;
        public TaskListTool(TaskStore store) : base("task_list", "List open tasks. Optional parameter: project (string) to filter.", ToolCategory.Memory) { _store = store; }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var project = p.GetString("project");
            var items = string.IsNullOrWhiteSpace(project) ? (IReadOnlyList<TaskItem>)_store.Open : _store.ForProject(project);
            if (items.Count == 0)
            {
                return Task.FromResult(ToolResult.Ok(string.IsNullOrWhiteSpace(project) ? "No open tasks." : $"No open tasks in project '{project}'."));
            }
            var lines = items.Select(t => $"- [{(t.Completed ? "x" : " ")}] {t.Title}" + (string.IsNullOrWhiteSpace(t.Project) ? "" : $" (project: {t.Project})") + (t.DueUtc.HasValue ? $" (due {t.DueUtc.Value.ToLocalTime():yyyy-MM-dd})" : ""));
            return Task.FromResult(ToolResult.Ok($"{items.Count} open task(s).", string.Join("\n", lines)));
        }
    }

    /// <summary>
    /// Marks a task as completed. Parameter: title_contains
    /// (string) — the first open task whose title contains the
    /// given text is completed. (Avoids requiring the agent to
    /// know / pass a guid.)
    /// </summary>
    public sealed class TaskCompleteTool : AgentToolBase
    {
        private readonly TaskStore _store;
        public TaskCompleteTool(TaskStore store) : base("task_complete", "Mark a task as completed by matching a fragment of its title. Parameter: title_contains (string).", ToolCategory.Memory) { _store = store; }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var fragment = p.GetString("title_contains");
            if (string.IsNullOrWhiteSpace(fragment)) return Task.FromResult(ToolResult.Failure("Missing 'title_contains'."));
            var open = _store.Open;
            var match = open.FirstOrDefault(t => t.Title.Contains(fragment, StringComparison.OrdinalIgnoreCase));
            if (match == null) return Task.FromResult(ToolResult.Failure($"No open task matches '{fragment}'."));
            _store.Complete(match.Id);
            return Task.FromResult(ToolResult.Ok($"Completed '{match.Title}'."));
        }
    }

    /// <summary>
    /// Music control. Backed by the real Spotify Web API
    /// (see <see cref="Nova.Spotify.SpotifyPlayerService"/>).
    /// All actions route through the user's authorized
    /// Spotify account — no fake browser playback, no media-
    /// key simulation. The <c>open_spotify</c> action stays
    /// as a small "launch desktop" affordance for the case
    /// when no Spotify device is currently active.
    /// </summary>
    public sealed class MusicControlTool : AgentToolBase
    {
        private readonly Nova.Browser.BrowserLauncher _browser;
        private readonly Nova.Spotify.SpotifyPlayerService _player;
        public MusicControlTool(Nova.Browser.BrowserLauncher browser, Nova.Spotify.SpotifyPlayerService player)
            : base("music_control", "Control Spotify playback via the Web API. Parameter: action (string — 'play', 'pause', 'next', 'previous', 'open_spotify'). 'play' with a 'query' parameter searches Spotify for a track and starts it on the active device.", ToolCategory.General, timeoutMs: 10_000)
        {
            _browser = browser;
            _player = player;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var actionRaw = p.GetString("action");
            if (string.IsNullOrWhiteSpace(actionRaw))
            {
                return ToolResult.Failure("Missing 'action'.");
            }
            var action = actionRaw.ToLowerInvariant();
            switch (action)
            {
                case "open_spotify":
                {
                    // Use this as a last-resort launcher for the
                    // Spotify desktop app when no device is
                    // available. The primary flow is the Web API
                    // (which requires a Client ID set in Settings).
                    var opened = _browser.OpenUrl("https://open.spotify.com", "chrome");
                    return opened
                        ? ToolResult.Ok("Opened Spotify in the browser as a fallback (no active Web API device was found).")
                        : ToolResult.Failure("Couldn't open Spotify.");
                }
                case "play":
                {
                    var query = p.GetString("query");
                    if (string.IsNullOrWhiteSpace(query))
                    {
                        // No query → just resume current playback.
                        var ok = await _player.PlayAsync();
                        return ok
                            ? ToolResult.Ok("Resumed Spotify playback.")
                            : ToolResult.Failure("Couldn't start playback — is Spotify desktop open with an active device?");
                    }
                    var searched = await _player.SearchAndPlayAsync(query, ct);
                    return searched
                        ? ToolResult.Ok($"Searched Spotify for '{query}' and started the top result.")
                        : ToolResult.Failure($"Couldn't start '{query}' on Spotify (no active device, or not authorized).");
                }
                case "pause":
                {
                    var ok = await _player.PauseAsync();
                    return ok ? ToolResult.Ok("Paused Spotify.") : ToolResult.Failure("Couldn't pause Spotify.");
                }
                case "next":
                {
                    var ok = await _player.NextAsync();
                    return ok ? ToolResult.Ok("Skipped to next track.") : ToolResult.Failure("Couldn't skip — no active device.");
                }
                case "previous":
                {
                    var ok = await _player.PreviousAsync();
                    return ok ? ToolResult.Ok("Went back to previous track.") : ToolResult.Failure("Couldn't go back — no active device.");
                }
                default:
                    return ToolResult.Failure($"Unknown music action '{action}'. Use play, pause, next, previous, or open_spotify.");
            }
        }
    }
}
