using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Nova.Utilities;

namespace Nova.Core.Agent
{
    /// <summary>
    /// Persistent queue for autonomous tasks with priority support.
    /// </summary>
    public class TaskQueue : IDisposable
    {
        private readonly string _queuePath;
        private readonly ConcurrentDictionary<Guid, AutonomousTask> _tasks = new ConcurrentDictionary<Guid, AutonomousTask>();
        private readonly ConcurrentQueue<Guid> _queuedTasks = new ConcurrentQueue<Guid>();
        private readonly Timer _persistenceTimer;
        private readonly object _lock = new object();
        private bool _disposed = false;

        public TaskQueue(string dataFolder)
        {
            if (string.IsNullOrWhiteSpace(dataFolder))
                throw new ArgumentException("Data folder is required", nameof(dataFolder));

            if (!Directory.Exists(dataFolder))
                Directory.CreateDirectory(dataFolder);

            _queuePath = Path.Combine(dataFolder, "task_queue.json");
            Load();

            _persistenceTimer = new Timer(_ => Persist(), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
        }

        public void Enqueue(AutonomousTask task)
        {
            if (task == null) throw new ArgumentNullException(nameof(task));

            lock (_lock)
            {
                if (_tasks.TryAdd(task.Id, task))
                {
                    _queuedTasks.Enqueue(task.Id);
                }
            }
        }

        public bool TryDequeue(out AutonomousTask? task)
        {
            lock (_lock)
            {
                if (_queuedTasks.TryDequeue(out var id) && _tasks.TryGetValue(id, out var t))
                {
                    task = t;
                    return true;
                }

                task = null;
                return false;
            }
        }

        public AutonomousTask? Peek()
        {
            lock (_lock)
            {
                if (_queuedTasks.TryPeek(out var id) && _tasks.TryGetValue(id, out var t))
                    return t;
                return null;
            }
        }

        public void Update(AutonomousTask task)
        {
            if (task == null) throw new ArgumentNullException(nameof(task));
            _tasks[task.Id] = task;
        }

        public bool TryGet(Guid id, out AutonomousTask? task)
        {
            return _tasks.TryGetValue(id, out task);
        }

        public IReadOnlyList<AutonomousTask> GetAll()
        {
            return _tasks.Values.OrderByDescending(t => t.CreatedAtUtc).ToList();
        }

        public IReadOnlyList<AutonomousTask> GetByStatus(TaskStatus status)
        {
            return _tasks.Values.Where(t => t.Status == status).OrderByDescending(t => t.CreatedAtUtc).ToList();
        }

        public IReadOnlyList<AutonomousTask> GetPending()
        {
            return _tasks.Values.Where(t => t.Status == TaskStatus.Queued || t.Status == TaskStatus.Planning)
                .OrderByDescending(t => t.Priority)
                .ThenBy(t => t.CreatedAtUtc)
                .ToList();
        }

        public bool Remove(Guid id)
        {
            lock (_lock)
            {
                return _tasks.TryRemove(id, out _);
            }
        }

        public int Count => _tasks.Count;
        public int QueuedCount => _queuedTasks.Count;

        private void Persist()
        {
            if (_disposed) return;

            try
            {
                var tasks = _tasks.Values.Where(t => !t.IsComplete || t.CompletedAtUtc > DateTime.UtcNow.AddDays(-7)).ToList();
                var json = JsonSerializer.Serialize(tasks, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Converters = { new JsonStringEnumConverter() }
                });
                File.WriteAllText(_queuePath, json);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "TaskQueue.Persist");
            }
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_queuePath)) return;

                var json = File.ReadAllText(_queuePath);
                var tasks = JsonSerializer.Deserialize<List<AutonomousTask>>(json, new JsonSerializerOptions
                {
                    Converters = { new JsonStringEnumConverter() }
                });

                if (tasks != null)
                {
                    foreach (var task in tasks)
                    {
                        _tasks[task.Id] = task;
                        if (task.Status == TaskStatus.Queued || task.Status == TaskStatus.Planning)
                        {
                            _queuedTasks.Enqueue(task.Id);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "TaskQueue.Load");
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _persistenceTimer?.Dispose();
            Persist();
        }
    }

    /// <summary>
    /// History store for completed tasks.
    /// </summary>
    public class TaskHistory : IDisposable
    {
        private readonly string _historyPath;
        private readonly ConcurrentDictionary<Guid, TaskHistoryEntry> _entries = new ConcurrentDictionary<Guid, TaskHistoryEntry>();
        private readonly Timer _persistenceTimer;
        private bool _disposed = false;

        public TaskHistory(string dataFolder)
        {
            if (string.IsNullOrWhiteSpace(dataFolder))
                throw new ArgumentException("Data folder is required", nameof(dataFolder));

            if (!Directory.Exists(dataFolder))
                Directory.CreateDirectory(dataFolder);

            _historyPath = Path.Combine(dataFolder, "task_history.json");
            Load();

            _persistenceTimer = new Timer(_ => Persist(), null, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5));
        }

        public void Record(TaskHistoryEntry entry)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            _entries[entry.TaskId] = entry;
        }

        public TaskHistoryEntry? Get(Guid taskId)
        {
            _entries.TryGetValue(taskId, out var entry);
            return entry;
        }

        public IReadOnlyList<TaskHistoryEntry> GetAll(int limit = 100)
        {
            return _entries.Values
                .OrderByDescending(e => e.CompletedAtUtc)
                .Take(limit)
                .ToList();
        }

        public IReadOnlyList<TaskHistoryEntry> Search(string query, int limit = 20)
        {
            if (string.IsNullOrWhiteSpace(query))
                return Array.Empty<TaskHistoryEntry>();

            var q = query.ToLowerInvariant();
            return _entries.Values
                .Where(e => e.TaskName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                           e.Objective.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                           e.Summary.Contains(q, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(e => e.CompletedAtUtc)
                .Take(limit)
                .ToList();
        }

        public IReadOnlyList<TaskHistoryEntry> GetByDateRange(DateTime start, DateTime end, int limit = 50)
        {
            return _entries.Values
                .Where(e => e.CompletedAtUtc >= start && e.CompletedAtUtc <= end)
                .OrderByDescending(e => e.CompletedAtUtc)
                .Take(limit)
                .ToList();
        }

        private void Persist()
        {
            if (_disposed) return;

            try
            {
                var entries = _entries.Values
                    .OrderByDescending(e => e.CompletedAtUtc)
                    .Take(1000)
                    .ToList();

                var json = JsonSerializer.Serialize(entries, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Converters = { new JsonStringEnumConverter() }
                });
                File.WriteAllText(_historyPath, json);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "TaskHistory.Persist");
            }
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_historyPath)) return;

                var json = File.ReadAllText(_historyPath);
                var entries = JsonSerializer.Deserialize<List<TaskHistoryEntry>>(json, new JsonSerializerOptions
                {
                    Converters = { new JsonStringEnumConverter() }
                });

                if (entries != null)
                {
                    foreach (var entry in entries)
                    {
                        _entries[entry.TaskId] = entry;
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "TaskHistory.Load");
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _persistenceTimer?.Dispose();
            Persist();
        }
    }

    /// <summary>
    /// A record in the task history.
    /// </summary>
    public class TaskHistoryEntry
    {
        public Guid TaskId { get; set; }
        public string TaskName { get; set; } = string.Empty;
        public string Objective { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        public TaskStatus FinalStatus { get; set; }
        public List<string> FilesCreated { get; set; } = new List<string>();
        public List<string> ActionsPerformed { get; set; } = new List<string>();
        public List<string> Errors { get; set; } = new List<string>();
        public List<string> Warnings { get; set; } = new List<string>();
        public Dictionary<string, object?> Data { get; set; } = new Dictionary<string, object?>();
        public DateTime CreatedAtUtc { get; set; }
        public DateTime StartedAtUtc { get; set; }
        public DateTime CompletedAtUtc { get; set; }
        public TimeSpan Duration { get; set; }
        public int TotalSteps { get; set; }
        public int CompletedSteps { get; set; }
        public int FailedSteps { get; set; }
    }

    /// <summary>
    /// Result management for task outputs.
    /// </summary>
    public class TaskResultManager
    {
        private readonly TaskHistory _history;
        private readonly string _resultsFolder;

        public TaskResultManager(TaskHistory history, string dataFolder)
        {
            _history = history ?? throw new ArgumentNullException(nameof(history));

            _resultsFolder = Path.Combine(dataFolder, "task_results");
            if (!Directory.Exists(_resultsFolder))
                Directory.CreateDirectory(_resultsFolder);
        }

        public void SaveResult(TaskResult result)
        {
            if (result == null) return;

            try
            {
                var fileName = $"{result.TaskId}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.json";
                var filePath = Path.Combine(_resultsFolder, fileName);

                var json = JsonSerializer.Serialize(result, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Converters = { new JsonStringEnumConverter() }
                });
                File.WriteAllText(filePath, json);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "TaskResultManager.SaveResult");
            }
        }

        public TaskResult? GetResult(Guid taskId)
        {
            try
            {
                var files = Directory.GetFiles(_resultsFolder, $"{taskId}_*.json");
                if (files.Length == 0) return null;

                var latest = files.OrderByDescending(f => f).First();
                var json = File.ReadAllText(latest);
                return JsonSerializer.Deserialize<TaskResult>(json);
            }
            catch
            {
                return null;
            }
        }

        public List<string> GetFilesForTask(Guid taskId)
        {
            var result = GetResult(taskId);
            return result?.FilesCreated ?? new List<string>();
        }
    }
}