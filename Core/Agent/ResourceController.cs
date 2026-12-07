using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Nova.Utilities;

namespace Nova.Core.Agent
{
    /// <summary>
    /// Resource types that tasks can require - sync with TaskResource in ParallelTaskManager.
    /// </summary>
    [Flags]
    public enum ResourceType
    {
        None = 0,
        KeyboardMouse = 1 << 0,
        Browser = 1 << 1,
        FileSystem = 1 << 2,
        Network = 1 << 3,
        ScreenCapture = 1 << 4,
        Audio = 1 << 5,
        SystemSettings = 1 << 6,
        Clipboard = 1 << 7,
    }

    /// <summary>
    /// Controls resource usage for autonomous tasks with runtime detection.
    /// </summary>
    public class ResourceController : IDisposable
    {
        private readonly int _maxConcurrentTasks;
        private readonly long _maxMemoryBytes;
        private readonly int _maxConcurrentNetworkRequests;
        private readonly int _maxConcurrentFileOperations;
        private readonly int _maxConcurrentBrowserInstances;
        private readonly int _maxConcurrentScreenCaptures;

        private readonly ConcurrentDictionary<Guid, TaskResourceUsage> _taskUsage = new ConcurrentDictionary<Guid, TaskResourceUsage>();
        private readonly SemaphoreSlim _networkSemaphore;
        private readonly SemaphoreSlim _fileOpSemaphore;
        private readonly SemaphoreSlim _browserSemaphore;
        private readonly SemaphoreSlim _screenCaptureSemaphore;
        private readonly ConcurrentDictionary<ResourceType, HashSet<Guid>> _resourceHolders = new ConcurrentDictionary<ResourceType, HashSet<Guid>>();
        private readonly Timer _monitoringTimer;
        private readonly Process _currentProcess = Process.GetCurrentProcess();
        private bool _disposed = false;

        public ResourceController(
            int maxConcurrentTasks = 3,
            long maxMemoryMB = 500,
            int maxConcurrentNetworkRequests = 5,
            int maxConcurrentFileOperations = 10,
            int maxConcurrentBrowserInstances = 2,
            int maxConcurrentScreenCaptures = 2)
        {
            _maxConcurrentTasks = maxConcurrentTasks;
            _maxMemoryBytes = maxMemoryMB * 1024 * 1024;
            _maxConcurrentNetworkRequests = maxConcurrentNetworkRequests;
            _maxConcurrentFileOperations = maxConcurrentFileOperations;
            _maxConcurrentBrowserInstances = maxConcurrentBrowserInstances;
            _maxConcurrentScreenCaptures = maxConcurrentScreenCaptures;

            _networkSemaphore = new SemaphoreSlim(maxConcurrentNetworkRequests, maxConcurrentNetworkRequests);
            _fileOpSemaphore = new SemaphoreSlim(maxConcurrentFileOperations, maxConcurrentFileOperations);
            _browserSemaphore = new SemaphoreSlim(maxConcurrentBrowserInstances, maxConcurrentBrowserInstances);
            _screenCaptureSemaphore = new SemaphoreSlim(maxConcurrentScreenCaptures, maxConcurrentScreenCaptures);

            // Initialize resource holder sets
            foreach (ResourceType rt in Enum.GetValues(typeof(ResourceType)))
            {
                if (rt != ResourceType.None)
                    _resourceHolders[rt] = new HashSet<Guid>();
            }

            // Start monitoring timer for runtime detection
            _monitoringTimer = new Timer(MonitorResourceUsage, null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
        }

        public void RegisterTask(Guid taskId, ResourceType requiredResources = ResourceType.None)
        {
            var usage = new TaskResourceUsage
            {
                TaskId = taskId,
                StartTime = DateTime.UtcNow,
                RequiredResources = requiredResources
            };
            _taskUsage[taskId] = usage;

            // Pre-acquire exclusive resources
            if (requiredResources != ResourceType.None)
            {
                foreach (ResourceType rt in Enum.GetValues(typeof(ResourceType)))
                {
                    if (rt != ResourceType.None && requiredResources.HasFlag(rt))
                    {
                        _resourceHolders[rt].Add(taskId);
                    }
                }
            }
        }

        public void UnregisterTask(Guid taskId)
        {
            if (_taskUsage.TryRemove(taskId, out var usage))
            {
                // Release all held resources
                foreach (var rt in usage.HeldResources)
                {
                    _resourceHolders[rt].Remove(taskId);
                }
                ReleaseSemaphoresForTask(usage);
            }
        }

        public bool TryAcquireResource(Guid taskId, ResourceType resource, CancellationToken ct = default)
        {
            if (!_taskUsage.TryGetValue(taskId, out var usage))
                return false;

            // Check if already held
            if (usage.HeldResources.Contains(resource))
                return true;

            // Check if another task holds it exclusively
            var holders = _resourceHolders[resource];
            lock (holders)
            {
                if (holders.Count > 0 && !holders.Contains(taskId))
                    return false;

                holders.Add(taskId);
                usage.HeldResources.Add(resource);
            }

            // Acquire corresponding semaphore
            return AcquireSemaphore(resource, ct);
        }

        public void ReleaseResource(Guid taskId, ResourceType resource)
        {
            if (!_taskUsage.TryGetValue(taskId, out var usage))
                return;

            var holders = _resourceHolders[resource];
            lock (holders)
            {
                holders.Remove(taskId);
            }
            usage.HeldResources.Remove(resource);
            ReleaseSemaphore(resource);
        }

        public void ReleaseAllResources(Guid taskId)
        {
            if (!_taskUsage.TryGetValue(taskId, out var usage))
                return;

            foreach (var resource in usage.HeldResources.ToList())
            {
                ReleaseResource(taskId, resource);
            }
        }

        public bool IsResourceAvailable(ResourceType resource, Guid? excludeTaskId = null)
        {
            var holders = _resourceHolders[resource];
            lock (holders)
            {
                if (holders.Count == 0) return true;
                if (holders.Count == 1 && excludeTaskId.HasValue && holders.Contains(excludeTaskId.Value)) return true;
                return false;
            }
        }

        public IReadOnlySet<Guid> GetResourceHolders(ResourceType resource)
        {
            return _resourceHolders.TryGetValue(resource, out var holders) ? holders : new HashSet<Guid>();
        }

        public void RecordMemoryUsage(Guid taskId, long bytes)
        {
            if (_taskUsage.TryGetValue(taskId, out var usage))
            {
                usage.CurrentMemoryBytes = bytes;
                usage.PeakMemoryBytes = Math.Max(usage.PeakMemoryBytes, bytes);
            }
        }

        public void RecordNetworkRequest(Guid taskId)
        {
            if (_taskUsage.TryGetValue(taskId, out var usage))
            {
                usage.NetworkRequestCount++;
            }
        }

        public void RecordFileOperation(Guid taskId)
        {
            if (_taskUsage.TryGetValue(taskId, out var usage))
            {
                usage.FileOperationCount++;
            }
        }

        public void RecordBrowserInstance(Guid taskId)
        {
            if (_taskUsage.TryGetValue(taskId, out var usage))
            {
                usage.BrowserInstanceCount++;
            }
        }

        public void RecordScreenCapture(Guid taskId)
        {
            if (_taskUsage.TryGetValue(taskId, out var usage))
            {
                usage.ScreenCaptureCount++;
            }
        }

        public async Task<bool> WaitForNetworkSlotAsync(CancellationToken ct = default)
        {
            try
            {
                await _networkSemaphore.WaitAsync(ct);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        public void ReleaseNetworkSlot()
        {
            _networkSemaphore.Release();
        }

        public async Task<bool> WaitForFileOpSlotAsync(CancellationToken ct = default)
        {
            try
            {
                await _fileOpSemaphore.WaitAsync(ct);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        public void ReleaseFileOpSlot()
        {
            _fileOpSemaphore.Release();
        }

        public async Task<bool> WaitForBrowserSlotAsync(CancellationToken ct = default)
        {
            try
            {
                await _browserSemaphore.WaitAsync(ct);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        public void ReleaseBrowserSlot()
        {
            _browserSemaphore.Release();
        }

        public async Task<bool> WaitForScreenCaptureSlotAsync(CancellationToken ct = default)
        {
            try
            {
                await _screenCaptureSemaphore.WaitAsync(ct);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        public void ReleaseScreenCaptureSlot()
        {
            _screenCaptureSemaphore.Release();
        }

        public bool CanStartTask()
        {
            return _taskUsage.Count(t => t.Value.IsActive) < _maxConcurrentTasks;
        }

        public bool IsMemoryPressure()
        {
            var totalMemory = _taskUsage.Values.Where(u => u.IsActive).Sum(u => u.CurrentMemoryBytes);
            return totalMemory > _maxMemoryBytes * 0.8;
        }

        public TaskResourceUsage? GetUsage(Guid taskId)
        {
            _taskUsage.TryGetValue(taskId, out var usage);
            return usage;
        }

        public IReadOnlyList<TaskResourceUsage> GetAllUsage()
        {
            return _taskUsage.Values.ToList();
        }

        public ResourceSnapshot GetSnapshot()
        {
            var activeTasks = _taskUsage.Values.Where(u => u.IsActive).ToList();
            var totalMemory = activeTasks.Sum(t => t.CurrentMemoryBytes);
            var totalNetwork = activeTasks.Sum(t => t.NetworkRequestCount);
            var totalFileOps = activeTasks.Sum(t => t.FileOperationCount);
            var totalBrowsers = activeTasks.Sum(t => t.BrowserInstanceCount);
            var totalScreenCaptures = activeTasks.Sum(t => t.ScreenCaptureCount);

            return new ResourceSnapshot
            {
                ActiveTaskCount = activeTasks.Count,
                MaxConcurrentTasks = _maxConcurrentTasks,
                TotalMemoryBytes = totalMemory,
                MaxMemoryBytes = _maxMemoryBytes,
                MemoryPressurePercent = _maxMemoryBytes > 0 ? (double)totalMemory / _maxMemoryBytes * 100 : 0,
                ActiveNetworkRequests = _maxConcurrentNetworkRequests - _networkSemaphore.CurrentCount,
                MaxNetworkRequests = _maxConcurrentNetworkRequests,
                ActiveFileOperations = _maxConcurrentFileOperations - _fileOpSemaphore.CurrentCount,
                MaxFileOperations = _maxConcurrentFileOperations,
                ActiveBrowserInstances = _maxConcurrentBrowserInstances - _browserSemaphore.CurrentCount,
                MaxBrowserInstances = _maxConcurrentBrowserInstances,
                ActiveScreenCaptures = _maxConcurrentScreenCaptures - _screenCaptureSemaphore.CurrentCount,
                MaxScreenCaptures = _maxConcurrentScreenCaptures,
                TaskUsages = activeTasks,
                ResourceHolders = _resourceHolders.ToDictionary(kvp => kvp.Key, kvp => (IReadOnlySet<Guid>)kvp.Value)
            };
        }

        private void MonitorResourceUsage(object? state)
        {
            if (_disposed) return;

            try
            {
                // Update current process memory
                _currentProcess.Refresh();
                var currentMemory = _currentProcess.WorkingSet64;

                foreach (var usage in _taskUsage.Values.Where(u => u.IsActive))
                {
                    usage.CurrentMemoryBytes = currentMemory / Math.Max(1, _taskUsage.Values.Count(u => u.IsActive));
                    usage.PeakMemoryBytes = Math.Max(usage.PeakMemoryBytes, usage.CurrentMemoryBytes);
                    usage.LastActivityUtc = DateTime.UtcNow;
                }
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "ResourceController.MonitorResourceUsage");
            }
        }

        private bool AcquireSemaphore(ResourceType resource, CancellationToken ct)
        {
            try
            {
                return resource switch
                {
                    ResourceType.Network => _networkSemaphore.Wait(0) || _networkSemaphore.Wait(5000, ct),
                    ResourceType.FileSystem => _fileOpSemaphore.Wait(0) || _fileOpSemaphore.Wait(5000, ct),
                    ResourceType.Browser => _browserSemaphore.Wait(0) || _browserSemaphore.Wait(5000, ct),
                    ResourceType.ScreenCapture => _screenCaptureSemaphore.Wait(0) || _screenCaptureSemaphore.Wait(5000, ct),
                    _ => true
                };
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        private void ReleaseSemaphore(ResourceType resource)
        {
            try
            {
                switch (resource)
                {
                    case ResourceType.Network: _networkSemaphore.Release(); break;
                    case ResourceType.FileSystem: _fileOpSemaphore.Release(); break;
                    case ResourceType.Browser: _browserSemaphore.Release(); break;
                    case ResourceType.ScreenCapture: _screenCaptureSemaphore.Release(); break;
                }
            }
            catch (SemaphoreFullException) { }
        }

        private void ReleaseSemaphoresForTask(TaskResourceUsage usage)
        {
            foreach (var resource in usage.HeldResources)
            {
                ReleaseSemaphore(resource);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _monitoringTimer?.Dispose();
            _networkSemaphore?.Dispose();
            _fileOpSemaphore?.Dispose();
            _browserSemaphore?.Dispose();
            _screenCaptureSemaphore?.Dispose();
        }
    }

    /// <summary>
    /// Resource usage for a single task.
    /// </summary>
    public class TaskResourceUsage
    {
        public Guid TaskId { get; set; }
        public DateTime StartTime { get; set; }
        public ResourceType RequiredResources { get; set; } = ResourceType.None;
        public HashSet<ResourceType> HeldResources { get; set; } = new HashSet<ResourceType>();
        public long CurrentMemoryBytes { get; set; }
        public long PeakMemoryBytes { get; set; }
        public int NetworkRequestCount { get; set; }
        public int FileOperationCount { get; set; }
        public int BrowserInstanceCount { get; set; }
        public int ScreenCaptureCount { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime LastActivityUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Snapshot of current resource usage.
    /// </summary>
    public class ResourceSnapshot
    {
        public int ActiveTaskCount { get; set; }
        public int MaxConcurrentTasks { get; set; }
        public long TotalMemoryBytes { get; set; }
        public long MaxMemoryBytes { get; set; }
        public double MemoryPressurePercent { get; set; }
        public int ActiveNetworkRequests { get; set; }
        public int MaxNetworkRequests { get; set; }
        public int ActiveFileOperations { get; set; }
        public int MaxFileOperations { get; set; }
        public int ActiveBrowserInstances { get; set; }
        public int MaxBrowserInstances { get; set; }
        public int ActiveScreenCaptures { get; set; }
        public int MaxScreenCaptures { get; set; }
        public List<TaskResourceUsage> TaskUsages { get; set; } = new List<TaskResourceUsage>();
        public Dictionary<ResourceType, IReadOnlySet<Guid>> ResourceHolders { get; set; } = new();
    }
}