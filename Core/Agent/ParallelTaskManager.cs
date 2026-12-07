using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Core.Agent;
using Nova.Orchestrator.Agent;
using Nova.Utilities;

namespace Nova.Core.Agent
{
    /// <summary>
    /// Resource types that tasks can lock to prevent conflicts.
    /// </summary>
    [Flags]
    public enum TaskResource
    {
        None = 0,
        KeyboardMouse = 1 << 0,      // Exclusive keyboard/mouse control
        Browser = 1 << 1,             // Browser automation (Chrome/Edge/Firefox)
        FileSystem = 1 << 2,          // File read/write operations
        Network = 1 << 3,             // Network requests
        ScreenCapture = 1 << 4,       // Screen capture/OCR
        Audio = 1 << 5,               // Audio input/output
        SystemSettings = 1 << 6,      // System settings changes
        Clipboard = 1 << 7,           // Clipboard access
    }

    /// <summary>
    /// Information about resources a task requires.
    /// </summary>
    public sealed class TaskResourceRequirements
    {
        public TaskResource ExclusiveResources { get; set; } = TaskResource.None;
        public TaskResource SharedResources { get; set; } = TaskResource.None;
        public bool RequiresExclusivePCControl => (ExclusiveResources & (TaskResource.KeyboardMouse | TaskResource.Browser)) != TaskResource.None;
        public List<string> FilePaths { get; set; } = new();
        public List<string> URLs { get; set; } = new();
    }

    /// <summary>
    /// Central manager for parallel task execution with resource locking,
    /// dependency resolution, conflict prevention, and network resilience.
    /// </summary>
    public sealed class ParallelTaskManager : IDisposable
    {
        private readonly TaskQueue _taskQueue;
        private readonly TaskHistory _taskHistory;
        private readonly ResourceController _resourceController;
        private readonly IAgentToolRegistry _toolRegistry;
        private readonly IConfirmationGate? _confirmationGate;
        private readonly IAgentToolContext _toolContext;
        private readonly AutonomousTaskExecutor _taskExecutor;
        private readonly TaskRecoveryEngine _recoveryEngine;
        private readonly TaskVerificationEngine _verificationEngine;
        private readonly IProgressReporter _progressReporter;
        private readonly TaskContextManager _contextManager;
        private readonly IConnectivityMonitor? _connectivityMonitor;

        private readonly ConcurrentDictionary<Guid, ManagedTask> _managedTasks = new();
        private readonly ConcurrentDictionary<TaskResource, Guid?> _resourceLocks = new();
        private readonly SemaphoreSlim _executionSemaphore;
        private readonly Timer _schedulerTimer;
        private readonly Timer _networkRecoveryTimer;
        private readonly object _lock = new object();
        private bool _disposed = false;
        private int _maxConcurrentTasks = 3;
        private bool _isNetworkAvailable = true;
        private readonly Queue<Guid> _networkBlockedTasks = new Queue<Guid>();

        public ParallelTaskManager(
            TaskQueue taskQueue,
            TaskHistory taskHistory,
            ResourceController resourceController,
            IAgentToolRegistry toolRegistry,
            IConfirmationGate? confirmationGate,
            IAgentToolContext toolContext,
            AutonomousTaskExecutor taskExecutor,
            TaskRecoveryEngine recoveryEngine,
            TaskVerificationEngine verificationEngine,
            IProgressReporter progressReporter,
            TaskContextManager contextManager,
            IConnectivityMonitor? connectivityMonitor = null,
            int maxConcurrentTasks = 3)
        {
            _taskQueue = taskQueue ?? throw new ArgumentNullException(nameof(taskQueue));
            _taskHistory = taskHistory ?? throw new ArgumentNullException(nameof(taskHistory));
            _resourceController = resourceController ?? throw new ArgumentNullException(nameof(resourceController));
            _toolRegistry = toolRegistry ?? throw new ArgumentNullException(nameof(toolRegistry));
            _confirmationGate = confirmationGate;
            _toolContext = toolContext ?? throw new ArgumentNullException(nameof(toolContext));
            _taskExecutor = taskExecutor ?? throw new ArgumentNullException(nameof(taskExecutor));
            _recoveryEngine = recoveryEngine ?? throw new ArgumentNullException(nameof(recoveryEngine));
            _verificationEngine = verificationEngine ?? throw new ArgumentNullException(nameof(verificationEngine));
            _progressReporter = progressReporter ?? throw new ArgumentNullException(nameof(progressReporter));
            _contextManager = contextManager ?? throw new ArgumentNullException(nameof(contextManager));
            _connectivityMonitor = connectivityMonitor;

            _maxConcurrentTasks = Math.Max(1, maxConcurrentTasks);
            _executionSemaphore = new SemaphoreSlim(_maxConcurrentTasks, _maxConcurrentTasks);

            // Initialize resource locks
            foreach (TaskResource resource in Enum.GetValues(typeof(TaskResource)))
            {
                if (resource != TaskResource.None)
                    _resourceLocks[resource] = null;
            }

            // Subscribe to connectivity changes
            if (_connectivityMonitor != null)
            {
                _connectivityMonitor.StateChanged += OnConnectivityChanged;
                _isNetworkAvailable = _connectivityMonitor.CurrentState == ConnectivityState.Online;
            }

            // Network recovery timer - checks every 10 seconds when offline
            _networkRecoveryTimer = new Timer(CheckNetworkRecovery, null, Timeout.Infinite, Timeout.Infinite);

            // Start scheduler for queued tasks
            _schedulerTimer = new Timer(ProcessQueueAsync, null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
        }

        private void OnConnectivityChanged(ConnectivityState state)
        {
            var wasAvailable = _isNetworkAvailable;
            _isNetworkAvailable = state == ConnectivityState.Online;

            if (!wasAvailable && _isNetworkAvailable)
            {
                Logger.LogInfo("Network connectivity restored - resuming network-dependent tasks");
                _networkRecoveryTimer.Change(TimeSpan.Zero, TimeSpan.FromSeconds(10));
            }
            else if (wasAvailable && !_isNetworkAvailable)
            {
                Logger.LogWarning("Network connectivity lost - pausing network-dependent tasks");
                _networkRecoveryTimer.Change(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10));
            }
        }

        private void CheckNetworkRecovery(object? state)
        {
            if (_disposed) return;

            if (_connectivityMonitor != null)
            {
                var connState = _connectivityMonitor.CurrentState;
                if (connState == ConnectivityState.Online && !_isNetworkAvailable)
                {
                    _isNetworkAvailable = true;
                    Logger.LogInfo("Network recovered - unblocking tasks");
                    lock (_lock)
                    {
                        while (_networkBlockedTasks.TryDequeue(out var taskId))
                        {
                            if (_managedTasks.TryGetValue(taskId, out var managed) &&
                                managed.Task.Status == TaskStatus.Blocked)
                            {
                                managed.Task.Status = TaskStatus.Queued;
                                _taskQueue.Enqueue(managed.Task);
                            }
                        }
                    }
                    _networkRecoveryTimer.Change(Timeout.Infinite, Timeout.Infinite);
                }
            }
        }

        /// <summary>
        /// Submit a new task for execution.
        /// </summary>
        public async Task<Guid> SubmitTaskAsync(
            string name,
            string objective,
            TaskResourceRequirements? resources = null,
            List<Guid>? dependencies = null,
            int priority = 0,
            CancellationToken ct = default)
        {
            var task = new AutonomousTask
            {
                Name = name,
                Objective = objective,
                Priority = priority,
                Status = TaskStatus.Queued,
            };

            var managedTask = new ManagedTask
            {
                Task = task,
                Resources = resources ?? new TaskResourceRequirements(),
                Dependencies = dependencies ?? new List<Guid>(),
                CreatedAtUtc = DateTime.UtcNow,
            };

            _managedTasks[task.Id] = managedTask;
            _taskQueue.Enqueue(task);

            _progressReporter.ReportProgress(task.Id, $"Task queued: {name}", 0);
            return task.Id;
        }

        /// <summary>
        /// Submit a task with subtasks (for complex objectives).
        /// </summary>
        public async Task<Guid> SubmitCompositeTaskAsync(
            string name,
            string objective,
            List<SubtaskDefinition> subtasks,
            TaskResourceRequirements? resources = null,
            int priority = 0,
            CancellationToken ct = default)
        {
            var parentId = await SubmitTaskAsync(name, objective, resources, null, priority, ct);
            var parentTask = _managedTasks[parentId].Task;

            // Create subtasks with dependencies
            var subtaskIds = new List<Guid>();
            foreach (var subDef in subtasks)
            {
                var subId = await SubmitTaskAsync(
                    subDef.Name,
                    subDef.Objective,
                    subDef.Resources,
                    subDef.Dependencies?.Select(d => subtaskIds[d]).ToList() ?? new List<Guid>(),
                    subDef.Priority,
                    ct);
                subtaskIds.Add(subId);
            }

            // Link subtasks to parent context
            parentTask.Context["subtask_ids"] = subtaskIds;
            _taskQueue.Update(parentTask);

            return parentId;
        }

        /// <summary>
        /// Cancel a task by ID.
        /// </summary>
        public bool CancelTask(Guid taskId)
        {
            if (_managedTasks.TryGetValue(taskId, out var managed))
            {
                managed.CancellationTokenSource?.Cancel();
                managed.Task.Status = TaskStatus.Cancelled;
                ReleaseResources(taskId);
                _progressReporter.ReportProgress(taskId, "Task cancelled by user", 0);
                return true;
            }
            return false;
        }

        /// <summary>
        /// Pause a running task (if safe to do so).
        /// </summary>
        public bool PauseTask(Guid taskId)
        {
            if (_managedTasks.TryGetValue(taskId, out var managed) &&
                managed.Task.Status == TaskStatus.Running)
            {
                managed.IsPaused = true;
                managed.Task.Status = TaskStatus.Waiting; // Use Waiting for paused
                _progressReporter.ReportProgress(taskId, "Task paused", managed.Task.ProgressPercent);
                return true;
            }
            return false;
        }

        /// <summary>
        /// Resume a paused task.
        /// </summary>
        public bool ResumeTask(Guid taskId)
        {
            if (_managedTasks.TryGetValue(taskId, out var managed) &&
                managed.Task.Status == TaskStatus.Waiting && managed.IsPaused)
            {
                managed.IsPaused = false;
                managed.Task.Status = TaskStatus.Queued; // Re-queue for execution
                _taskQueue.Enqueue(managed.Task);
                _progressReporter.ReportProgress(taskId, "Task resumed", managed.Task.ProgressPercent);
                return true;
            }
            return false;
        }

        /// <summary>
        /// Schedule a task to run at a specific time or on a recurring interval.
        /// </summary>
        public Guid ScheduleTask(
            string name,
            string objective,
            DateTime runAt,
            TaskResourceRequirements? resources = null,
            List<Guid>? dependencies = null,
            int priority = 0,
            TimeSpan? repeatInterval = null)
        {
            var taskId = Guid.NewGuid();
            var delay = runAt - DateTime.UtcNow;

            if (delay <= TimeSpan.Zero)
            {
                // Run immediately if time has passed
                return SubmitTaskAsync(name, objective, resources, dependencies, priority, CancellationToken.None).Result;
            }

            var timer = new Timer(async _ =>
            {
                try
                {
                    await SubmitTaskAsync(name, objective, resources, dependencies, priority, CancellationToken.None);

                    if (repeatInterval.HasValue)
                    {
                        // Reschedule for next interval
                        ScheduleTask(name, objective, DateTime.UtcNow + repeatInterval.Value, resources, dependencies, priority, repeatInterval);
                    }
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, $"ParallelTaskManager.ScheduledTask({taskId})");
                }
            }, null, delay, Timeout.InfiniteTimeSpan);

            // Store timer reference for cleanup (simplified - in production use ConcurrentDictionary)
            _scheduledTimers[taskId] = timer;

            _progressReporter.ReportProgress(taskId, $"Task scheduled for {runAt:yyyy-MM-dd HH:mm:ss}", 0);
            return taskId;
        }

        private readonly ConcurrentDictionary<Guid, Timer> _scheduledTimers = new();

        /// <summary>
        /// Cancel a scheduled task.
        /// </summary>
        public bool CancelScheduledTask(Guid taskId)
        {
            if (_scheduledTimers.TryRemove(taskId, out var timer))
            {
                timer.Dispose();
                return true;
            }
            return false;
        }

        /// <summary>
        /// Get status of all active tasks.
        /// </summary>
        public IReadOnlyList<TaskStatusInfo> GetAllTaskStatus()
        {
            return _managedTasks.Values
                .Select(m => new TaskStatusInfo
                {
                    TaskId = m.Task.Id,
                    Name = m.Task.Name,
                    Objective = m.Task.Objective,
                    Status = m.Task.Status,
                    ProgressPercent = m.Task.ProgressPercent,
                    CurrentStep = m.CurrentStepDescription,
                    StartedAtUtc = m.Task.StartedAtUtc,
                    CompletedAtUtc = m.Task.CompletedAtUtc,
                    LastError = m.Task.LastError,
                    Priority = m.Task.Priority,
                    IsPaused = m.IsPaused,
                    Dependencies = m.Dependencies.ToList(),
                    Resources = m.Resources,
                })
                .OrderByDescending(t => t.Priority)
                .ThenBy(t => t.StartedAtUtc ?? DateTime.MaxValue)
                .ToList();
        }

        /// <summary>
        /// Get status of a specific task.
        /// </summary>
        public TaskStatusInfo? GetTaskStatus(Guid taskId)
        {
            if (_managedTasks.TryGetValue(taskId, out var managed))
            {
                return new TaskStatusInfo
                {
                    TaskId = managed.Task.Id,
                    Name = managed.Task.Name,
                    Objective = managed.Task.Objective,
                    Status = managed.Task.Status,
                    ProgressPercent = managed.Task.ProgressPercent,
                    CurrentStep = managed.CurrentStepDescription,
                    StartedAtUtc = managed.Task.StartedAtUtc,
                    CompletedAtUtc = managed.Task.CompletedAtUtc,
                    LastError = managed.Task.LastError,
                    Priority = managed.Task.Priority,
                    IsPaused = managed.IsPaused,
                    Dependencies = managed.Dependencies.ToList(),
                    Resources = managed.Resources,
                };
            }
            return null;
        }

        /// <summary>
        /// Get completed task history.
        /// </summary>
        public IReadOnlyList<TaskHistoryEntry> GetCompletedTasks(int limit = 50)
        {
            return _taskHistory.GetAll(limit);
        }

        /// <summary>
        /// Check if resources are available for a task.
        /// </summary>
        public bool CanAcquireResources(TaskResourceRequirements requirements, Guid excludeTaskId = default)
        {
            // Check network availability first
            if ((requirements.ExclusiveResources | requirements.SharedResources).HasFlag(TaskResource.Network) && !_isNetworkAvailable)
            {
                return false;
            }

            // Convert TaskResource to ResourceType for ResourceController
            var resourceType = ConvertToResourceType(requirements.ExclusiveResources | requirements.SharedResources);
            if (!_resourceController.IsResourceAvailable(resourceType, excludeTaskId))
                return false;

            // Check file path conflicts
            foreach (var path in requirements.FilePaths)
            {
                foreach (var other in _managedTasks.Values)
                {
                    if (other.Task.Id == excludeTaskId) continue;
                    if (other.Task.Status == TaskStatus.Running && other.Resources.FilePaths.Any(p => PathsConflict(p, path)))
                        return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Acquire resource locks for a task.
        /// </summary>
        public bool TryAcquireResources(Guid taskId, TaskResourceRequirements requirements)
        {
            lock (_lock)
            {
                if (!CanAcquireResources(requirements, taskId))
                    return false;

                // Acquire via ResourceController
                var resourceType = ConvertToResourceType(requirements.ExclusiveResources);
                if (!_resourceController.TryAcquireResource(taskId, resourceType))
                {
                    return false;
                }

                // Also track in legacy locks for compatibility
                foreach (var resource in Enum.GetValues<TaskResource>())
                {
                    if (resource == TaskResource.None) continue;

                    if (requirements.ExclusiveResources.HasFlag(resource))
                    {
                        _resourceLocks[resource] = taskId;
                    }
                }
                return true;
            }
        }

        /// <summary>
        /// Release resource locks for a task.
        /// </summary>
        public void ReleaseResources(Guid taskId)
        {
            lock (_lock)
            {
                foreach (var kvp in _resourceLocks)
                {
                    if (kvp.Value == taskId)
                        _resourceLocks[kvp.Key] = null;
                }
            }
            _resourceController.ReleaseAllResources(taskId);
        }

        /// <summary>
        /// Get current resource lock status.
        /// </summary>
        public Dictionary<TaskResource, Guid?> GetResourceLocks()
        {
            return _resourceLocks.ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
        }

        /// <summary>
        /// Set maximum concurrent tasks.
        /// </summary>
        public void SetMaxConcurrentTasks(int max)
        {
            _maxConcurrentTasks = Math.Max(1, max);
        }

        /// <summary>
        /// Convert TaskResource enum to ResourceType for ResourceController.
        /// </summary>
        private static ResourceType ConvertToResourceType(TaskResource taskResource)
        {
            var result = ResourceType.None;
            if (taskResource.HasFlag(TaskResource.KeyboardMouse)) result |= ResourceType.KeyboardMouse;
            if (taskResource.HasFlag(TaskResource.Browser)) result |= ResourceType.Browser;
            if (taskResource.HasFlag(TaskResource.FileSystem)) result |= ResourceType.FileSystem;
            if (taskResource.HasFlag(TaskResource.Network)) result |= ResourceType.Network;
            if (taskResource.HasFlag(TaskResource.ScreenCapture)) result |= ResourceType.ScreenCapture;
            if (taskResource.HasFlag(TaskResource.Audio)) result |= ResourceType.Audio;
            if (taskResource.HasFlag(TaskResource.SystemSettings)) result |= ResourceType.SystemSettings;
            if (taskResource.HasFlag(TaskResource.Clipboard)) result |= ResourceType.Clipboard;
            return result;
        }

        /// <summary>
        /// Process the task queue - start ready tasks.
        /// </summary>
        private async void ProcessQueueAsync(object? state)
        {
            if (_disposed) return;

            try
            {
                var pendingTasks = _taskQueue.GetPending()
                    .Where(t => !_managedTasks.TryGetValue(t.Id, out var m) || m.Task.Status == TaskStatus.Queued)
                    .ToList();

                foreach (var task in pendingTasks)
                {
                    if (_disposed) break;

                    if (!_managedTasks.TryGetValue(task.Id, out var managed))
                        continue;

                    // Check if paused
                    if (managed.IsPaused)
                        continue;

                    // Check dependencies
                    if (!DependenciesMet(managed))
                    {
                        managed.Task.Status = TaskStatus.Waiting;
                        continue;
                    }

                    // Check resource availability
                    if (!CanAcquireResources(managed.Resources, task.Id))
                    {
                        managed.Task.Status = TaskStatus.Blocked;

                        // If blocked on network, queue for recovery
                        if ((managed.Resources.ExclusiveResources | managed.Resources.SharedResources).HasFlag(TaskResource.Network) && !_isNetworkAvailable)
                        {
                            lock (_lock)
                            {
                                if (!_networkBlockedTasks.Contains(task.Id))
                                    _networkBlockedTasks.Enqueue(task.Id);
                            }
                        }
                        continue;
                    }

                    // Check concurrency limit
                    if (!_executionSemaphore.Wait(0))
                    {
                        managed.Task.Status = TaskStatus.Waiting;
                        continue;
                    }

                    // Start task execution
                    _ = ExecuteManagedTaskAsync(managed);
                }
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "ParallelTaskManager.ProcessQueueAsync");
            }
        }

        private bool DependenciesMet(ManagedTask managed)
        {
            foreach (var depId in managed.Dependencies)
            {
                if (_managedTasks.TryGetValue(depId, out var dep))
                {
                    if (dep.Task.Status != TaskStatus.Completed)
                        return false;
                }
                else
                {
                    // Dependency not in our manager - check history
                    var history = _taskHistory.Get(depId);
                    if (history == null || history.FinalStatus != TaskStatus.Completed)
                        return false;
                }
            }
            return true;
        }

        private async Task ExecuteManagedTaskAsync(ManagedTask managed)
        {
            var task = managed.Task;
            var cts = CancellationTokenSource.CreateLinkedTokenSource(managed.CancellationTokenSource?.Token ?? CancellationToken.None);
            managed.CancellationTokenSource = cts;

            // Register with ResourceController for runtime tracking
            var resourceType = ConvertToResourceType(managed.Resources.ExclusiveResources | managed.Resources.SharedResources);
            _resourceController.RegisterTask(task.Id, resourceType);

            try
            {
                // Acquire resources
                if (!TryAcquireResources(task.Id, managed.Resources))
                {
                    task.Status = TaskStatus.Blocked;
                    _executionSemaphore.Release();
                    _resourceController.UnregisterTask(task.Id);
                    _taskQueue.Enqueue(task); // Re-queue
                    return;
                }

                managed.Task.Status = TaskStatus.Running;
                managed.Task.StartedAtUtc = DateTime.UtcNow;
                _progressReporter.ReportProgress(task.Id, "Task started", 0);

                // Execute using the existing executor
                var result = await _taskExecutor.ExecuteAsync(task, cts.Token);

                // Record in history with sanitized data
                var historyEntry = new TaskHistoryEntry
                {
                    TaskId = task.Id,
                    TaskName = task.Name,
                    Objective = SanitizeForHistory(task.Objective),
                    Summary = SanitizeForHistory(result.Summary),
                    FinalStatus = task.Status,
                    FilesCreated = result.FilesCreated,
                    ActionsPerformed = SanitizeStrings(result.ActionsPerformed),
                    Errors = SanitizeStrings(result.Errors),
                    Warnings = SanitizeStrings(result.Warnings),
                    Data = SanitizeDictionary(result.Data),
                    CreatedAtUtc = task.CreatedAtUtc,
                    StartedAtUtc = task.StartedAtUtc ?? DateTime.UtcNow,
                    CompletedAtUtc = task.CompletedAtUtc ?? DateTime.UtcNow,
                    Duration = task.CompletedAtUtc.HasValue && task.StartedAtUtc.HasValue
                        ? task.CompletedAtUtc.Value - task.StartedAtUtc.Value
                        : TimeSpan.Zero,
                    TotalSteps = task.TotalSteps,
                    CompletedSteps = task.CompletedSteps,
                    FailedSteps = task.FailedSteps,
                };
                _taskHistory.Record(historyEntry);

                _progressReporter.ReportProgress(task.Id, result.Summary, 100);
            }
            catch (OperationCanceledException)
            {
                task.Status = TaskStatus.Cancelled;
                _progressReporter.ReportProgress(task.Id, "Task cancelled", 0);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, $"ParallelTaskManager.ExecuteManagedTaskAsync({task.Id})");
                task.Status = TaskStatus.Failed;
                task.LastError = SanitizeForHistory(ex.Message);
                _progressReporter.ReportProgress(task.Id, $"Task failed: {SanitizeForHistory(ex.Message)}", 0);
            }
            finally
            {
                ReleaseResources(task.Id);
                _resourceController.UnregisterTask(task.Id);
                _executionSemaphore.Release();

                // Check if this unblocks any dependent tasks
                foreach (var other in _managedTasks.Values)
                {
                    if (other.Dependencies.Contains(task.Id) && other.Task.Status == TaskStatus.Waiting)
                    {
                        other.Task.Status = TaskStatus.Queued;
                        _taskQueue.Enqueue(other.Task);
                    }
                }
            }
        }

        /// <summary>
        /// Sanitize a string to remove potential secrets before logging/history.
        /// </summary>
        private static string SanitizeForHistory(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return input;

            var sanitized = input;
            // Common secret patterns
            var patterns = new[]
            {
                @"(?i)(api[_-]?key|secret|password|token|auth|credential)[\s:=]+[\w\-\.]+",
                @"(?i)bearer\s+[\w\-\.]+",
                @"sk-[\w\-]{20,}",
                @"xoxb-[\w\-]{20,}",
                @"ya29\.[\w\-]+",
                @"[\w\-\.]+@[\w\-\.]+\.[\w]+", // email addresses
            };

            foreach (var pattern in patterns)
            {
                sanitized = System.Text.RegularExpressions.Regex.Replace(sanitized, pattern, m =>
                    m.Value.Substring(0, Math.Min(8, m.Value.Length)) + "***REDACTED***");
            }

            return sanitized;
        }

        private static List<string> SanitizeStrings(List<string> strings)
        {
            return strings?.Select(SanitizeForHistory).ToList() ?? new List<string>();
        }

        private static Dictionary<string, object?> SanitizeDictionary(Dictionary<string, object?> dict)
        {
            if (dict == null) return new Dictionary<string, object?>();

            var result = new Dictionary<string, object?>();
            foreach (var kvp in dict)
            {
                if (kvp.Value is string str)
                    result[kvp.Key] = SanitizeForHistory(str);
                else if (kvp.Value is Dictionary<string, object?> nested)
                    result[kvp.Key] = SanitizeDictionary(nested);
                else if (kvp.Value is List<string> strList)
                    result[kvp.Key] = SanitizeStrings(strList);
                else
                    result[kvp.Key] = kvp.Value;
            }
            return result;
        }

        private static bool PathsConflict(string path1, string path2)
        {
            try
            {
                var full1 = Path.GetFullPath(path1).TrimEnd(Path.DirectorySeparatorChar).ToLowerInvariant();
                var full2 = Path.GetFullPath(path2).TrimEnd(Path.DirectorySeparatorChar).ToLowerInvariant();

                return full1 == full2 ||
                       full1.StartsWith(full2 + Path.DirectorySeparatorChar) ||
                       full2.StartsWith(full1 + Path.DirectorySeparatorChar);
            }
            catch
            {
                return false;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _schedulerTimer?.Dispose();
            _networkRecoveryTimer?.Dispose();
            _executionSemaphore?.Dispose();

            // Unsubscribe from connectivity changes
            if (_connectivityMonitor != null)
            {
                _connectivityMonitor.StateChanged -= OnConnectivityChanged;
            }

            // Cancel all running tasks
            foreach (var managed in _managedTasks.Values)
            {
                managed.CancellationTokenSource?.Cancel();
            }
        }

        /// <summary>
        /// Internal managed task wrapper.
        /// </summary>
        private sealed class ManagedTask
        {
            public AutonomousTask Task { get; set; } = new();
            public TaskResourceRequirements Resources { get; set; } = new();
            public List<Guid> Dependencies { get; set; } = new();
            public DateTime CreatedAtUtc { get; set; }
            public CancellationTokenSource? CancellationTokenSource { get; set; }
            public bool IsPaused { get; set; } = false;
            public string CurrentStepDescription { get; set; } = string.Empty;
        }
    }

    /// <summary>
    /// Definition for a subtask in a composite task.
    /// </summary>
    public sealed class SubtaskDefinition
    {
        public string Name { get; set; } = string.Empty;
        public string Objective { get; set; } = string.Empty;
        public TaskResourceRequirements? Resources { get; set; }
        public List<int>? Dependencies { get; set; } // Indices into the subtask list
        public int Priority { get; set; } = 0;
    }

    /// <summary>
    /// Status information for a task.
    /// </summary>
    public sealed class TaskStatusInfo
    {
        public Guid TaskId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Objective { get; set; } = string.Empty;
        public TaskStatus Status { get; set; }
        public double ProgressPercent { get; set; }
        public string CurrentStep { get; set; } = string.Empty;
        public DateTime? StartedAtUtc { get; set; }
        public DateTime? CompletedAtUtc { get; set; }
        public string? LastError { get; set; }
        public int Priority { get; set; }
        public bool IsPaused { get; set; }
        public List<Guid> Dependencies { get; set; } = new();
        public TaskResourceRequirements? Resources { get; set; }
    }
}