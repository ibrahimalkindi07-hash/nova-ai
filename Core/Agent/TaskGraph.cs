using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Text.Json.Serialization;
using Nova.Utilities;

namespace Nova.Core.Agent
{
    /// <summary>
    /// Status of a task in the autonomous task engine.
    /// </summary>
    public enum TaskStatus
    {
        Queued,
        Planning,
        Running,
        Waiting,
        Completed,
        Failed,
        Cancelled,
        Blocked
    }

    /// <summary>
    /// Risk level of a task step for confirmation boundary.
    /// </summary>
    public enum TaskRiskLevel
    {
        Low,
        Medium,
        High
    }

    /// <summary>
    /// Represents a single task step in the autonomous task engine.
    /// Extends the existing AgentStep with autonomous engine features.
    /// </summary>
    public class AutonomousTaskStep
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public int Index { get; set; }
        public string Description { get; set; } = string.Empty;
        public string ToolName { get; set; } = string.Empty;
        public ToolParameters Parameters { get; set; } = new ToolParameters();
        public string ExpectedObservation { get; set; } = string.Empty;

        public TaskStatus Status { get; set; } = TaskStatus.Queued;
        public TaskRiskLevel RiskLevel { get; set; } = TaskRiskLevel.Low;
        public bool RequiresConfirmation => RiskLevel >= TaskRiskLevel.High;

        public List<Guid> Dependencies { get; set; } = new List<Guid>();
        public List<Guid> Dependents { get; set; } = new List<Guid>();

        public int Attempts { get; set; }
        public int MaxRetries { get; set; } = 3;
        public string? LastError { get; set; }
        public ToolResult? Result { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime? StartedAtUtc { get; set; }
        public DateTime? CompletedAtUtc { get; set; }

        [JsonIgnore]
        public TimeSpan? Duration => CompletedAtUtc.HasValue && StartedAtUtc.HasValue
            ? CompletedAtUtc.Value - StartedAtUtc.Value
            : null;

        public bool IsReadyToExecute(IReadOnlyDictionary<Guid, AutonomousTaskStep> allSteps)
        {
            if (Status != TaskStatus.Queued && Status != TaskStatus.Waiting)
                return false;

            foreach (var depId in Dependencies)
            {
                if (allSteps.TryGetValue(depId, out var dep))
                {
                    if (dep.Status != TaskStatus.Completed)
                        return false;
                }
                else
                {
                    return false;
                }
            }
            return true;
        }

        public bool IsTerminal => Status == TaskStatus.Completed || Status == TaskStatus.Failed || Status == TaskStatus.Cancelled;
    }

    /// <summary>
    /// Represents a complete autonomous task with multiple steps and dependencies.
    /// </summary>
    public class AutonomousTask
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Objective { get; set; } = string.Empty;

        public TaskStatus Status { get; set; } = TaskStatus.Queued;
        public int Priority { get; set; } = 0;

        public ConcurrentDictionary<Guid, AutonomousTaskStep> Steps { get; set; } = new ConcurrentDictionary<Guid, AutonomousTaskStep>();

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime? StartedAtUtc { get; set; }
        public DateTime? CompletedAtUtc { get; set; }

        public string? LastError { get; set; }
        public int RetryCount { get; set; } = 0;
        public int MaxRetries { get; set; } = 3;

        public Dictionary<string, object?> Context { get; set; } = new Dictionary<string, object?>();

        public List<TaskResult> Results { get; set; } = new List<TaskResult>();

        [JsonIgnore]
        public int TotalSteps => Steps.Count;
        [JsonIgnore]
        public int CompletedSteps => Steps.Values.Count(s => s.Status == TaskStatus.Completed);
        [JsonIgnore]
        public int FailedSteps => Steps.Values.Count(s => s.Status == TaskStatus.Failed);
        [JsonIgnore]
        public double ProgressPercent => TotalSteps > 0 ? (double)CompletedSteps / TotalSteps * 100 : 0;

        public bool IsComplete => TotalSteps > 0 && Steps.Values.All(s => s.IsTerminal);
        public bool IsSuccessful => IsComplete && FailedSteps == 0;

        public List<Guid> GetReadySteps()
        {
            var ready = new List<Guid>();
            foreach (var step in Steps.Values)
            {
                if (step.IsReadyToExecute(Steps))
                    ready.Add(step.Id);
            }
            return ready;
        }

        public void AddStep(AutonomousTaskStep step)
        {
            Steps[step.Id] = step;
            foreach (var depId in step.Dependencies)
            {
                if (Steps.TryGetValue(depId, out var dep))
                {
                    dep.Dependents.Add(step.Id);
                }
            }
        }

        public AutonomousTaskStep? GetStep(Guid id) => Steps.TryGetValue(id, out var step) ? step : null;
    }

    /// <summary>
    /// Result of a completed autonomous task.
    /// </summary>
    public class TaskResult
    {
        public Guid TaskId { get; set; }
        public string Summary { get; set; } = string.Empty;
        public List<string> FilesCreated { get; set; } = new List<string>();
        public List<string> ActionsPerformed { get; set; } = new List<string>();
        public List<string> Errors { get; set; } = new List<string>();
        public List<string> Warnings { get; set; } = new List<string>();
        public Dictionary<string, object?> Data { get; set; } = new Dictionary<string, object?>();
        public DateTime CompletedAtUtc { get; set; } = DateTime.UtcNow;
        public TimeSpan Duration { get; set; }

        public bool IsSuccessful => Errors.Count == 0 && Warnings.Count == 0;
    }

    /// <summary>
    /// Graph operations for the task dependency graph.
    /// </summary>
    public static class TaskGraphOperations
    {
        public static bool HasCycles(IEnumerable<AutonomousTaskStep> steps)
        {
            var visited = new HashSet<Guid>();
            var recStack = new HashSet<Guid>();

            foreach (var step in steps)
            {
                if (HasCycleDFS(step.Id, steps, visited, recStack))
                    return true;
            }
            return false;
        }

        private static bool HasCycleDFS(Guid nodeId, IEnumerable<AutonomousTaskStep> allSteps, HashSet<Guid> visited, HashSet<Guid> recStack)
        {
            if (recStack.Contains(nodeId)) return true;
            if (visited.Contains(nodeId)) return false;

            visited.Add(nodeId);
            recStack.Add(nodeId);

            var step = allSteps.FirstOrDefault(s => s.Id == nodeId);
            if (step != null)
            {
                foreach (var depId in step.Dependencies)
                {
                    if (HasCycleDFS(depId, allSteps, visited, recStack))
                        return true;
                }
            }

            recStack.Remove(nodeId);
            return false;
        }

        public static List<List<Guid>> GetExecutionLayers(IEnumerable<AutonomousTaskStep> steps)
        {
            var stepDict = steps.ToDictionary(s => s.Id);
            var layers = new List<List<Guid>>();
            var processed = new HashSet<Guid>();
            var remaining = new HashSet<Guid>(stepDict.Keys);

            while (remaining.Count > 0)
            {
                var layer = new List<Guid>();
                foreach (var id in remaining.ToList())
                {
                    var step = stepDict[id];
                    bool depsMet = step.Dependencies.All(d => processed.Contains(d));
                    if (depsMet)
                        layer.Add(id);
                }

                if (layer.Count == 0 && remaining.Count > 0)
                {
                    Logger.LogWarning("TaskGraph: Circular dependency detected, breaking cycle");
                    layer.Add(remaining.First());
                }

                foreach (var id in layer)
                {
                    remaining.Remove(id);
                    processed.Add(id);
                }
                layers.Add(layer);
            }

            return layers;
        }
    }
}