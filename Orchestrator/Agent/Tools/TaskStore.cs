using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent.Tools
{
    /// <summary>
    /// A single to-do / task item. Kept deliberately small — the
    /// agent builds higher-level structures on top (projects,
    /// priority, due dates, etc.) when it needs them.
    /// </summary>
    public class TaskItem
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Title { get; set; } = string.Empty;
        public string? Project { get; set; }
        public DateTime? DueUtc { get; set; }
        public bool Completed { get; set; }
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime? CompletedAtUtc { get; set; }
    }

    /// <summary>
    /// File-backed task store, persisted to <c>Data/tasks.json</c>.
    /// Same offline-first philosophy as the calendar — no OAuth,
    /// no remote API. The agent uses this for "show me my tasks",
    /// "add 'review PR' to my tasks", "mark X as done", etc.
    /// </summary>
    public class TaskStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private readonly object _lock = new();
        private readonly string _filePath;
        private List<TaskItem> _items = new();

        public TaskStore(string dataFolder)
        {
            if (string.IsNullOrWhiteSpace(dataFolder)) throw new ArgumentException("Data folder is empty.", nameof(dataFolder));
            if (!Directory.Exists(dataFolder)) Directory.CreateDirectory(dataFolder);
            _filePath = Path.Combine(dataFolder, "tasks.json");
            Load();
        }

        public IReadOnlyList<TaskItem> All
        {
            get { lock (_lock) return _items.OrderBy(t => t.Completed).ThenBy(t => t.DueUtc ?? DateTime.MaxValue).ToList(); }
        }

        public IReadOnlyList<TaskItem> Open
        {
            get { lock (_lock) return _items.Where(t => !t.Completed).OrderBy(t => t.DueUtc ?? DateTime.MaxValue).ToList(); }
        }

        public IReadOnlyList<TaskItem> Completed
        {
            get { lock (_lock) return _items.Where(t => t.Completed).OrderByDescending(t => t.CompletedAtUtc).ToList(); }
        }

        public TaskItem Add(string title, string? project = null, DateTime? dueUtc = null)
        {
            if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Task title is required.", nameof(title));
            var item = new TaskItem { Title = title.Trim(), Project = project, DueUtc = dueUtc };
            lock (_lock) { _items.Add(item); Persist(); }
            return item;
        }

        public bool Complete(Guid id)
        {
            lock (_lock)
            {
                var item = _items.FirstOrDefault(t => t.Id == id);
                if (item == null || item.Completed) return false;
                item.Completed = true;
                item.CompletedAtUtc = DateTime.UtcNow;
                Persist();
                return true;
            }
        }

        public bool Remove(Guid id)
        {
            lock (_lock)
            {
                var removed = _items.RemoveAll(t => t.Id == id);
                if (removed > 0) Persist();
                return removed > 0;
            }
        }

        public IReadOnlyList<TaskItem> ForProject(string project)
        {
            if (string.IsNullOrWhiteSpace(project)) return All;
            lock (_lock) return _items.Where(t => string.Equals(t.Project, project, StringComparison.OrdinalIgnoreCase))
                .OrderBy(t => t.Completed).ThenBy(t => t.DueUtc ?? DateTime.MaxValue).ToList();
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_filePath)) return;
                var json = File.ReadAllText(_filePath);
                var loaded = JsonSerializer.Deserialize<List<TaskItem>>(json, JsonOptions);
                if (loaded != null) _items = loaded;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Loading tasks");
                _items = new();
            }
        }

        private void Persist()
        {
            try
            {
                var json = JsonSerializer.Serialize(_items, JsonOptions);
                File.WriteAllText(_filePath, json);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Saving tasks");
            }
        }
    }
}
