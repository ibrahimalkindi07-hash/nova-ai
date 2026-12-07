using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Nova.Utilities;

namespace Nova.Core.Agent
{
    /// <summary>
    /// Manages structured context for long-running autonomous tasks.
    /// Prevents unbounded context growth while preserving relevant information.
    /// </summary>
    public class TaskContextManager
    {
        private readonly ConcurrentDictionary<Guid, TaskContext> _contexts = new ConcurrentDictionary<Guid, TaskContext>();
        private readonly int _maxContextSize;
        private readonly IRelevantMemoryRetriever _memoryRetriever;

        public TaskContextManager(int maxContextSize = 10000, IRelevantMemoryRetriever? memoryRetriever = null)
        {
            _maxContextSize = maxContextSize;
            _memoryRetriever = memoryRetriever!;
        }

        public TaskContext GetOrCreate(Guid taskId)
        {
            return _contexts.GetOrAdd(taskId, _ => new TaskContext
            {
                TaskId = taskId,
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        public bool TryGet(Guid taskId, out TaskContext? context)
        {
            return _contexts.TryGetValue(taskId, out context);
        }

        public void UpdateObjective(Guid taskId, string objective)
        {
            var ctx = GetOrCreate(taskId);
            ctx.Objective = objective;
            ctx.UpdatedAtUtc = DateTime.UtcNow;
        }

        public void UpdateCurrentStep(Guid taskId, Guid stepId, string stepDescription)
        {
            var ctx = GetOrCreate(taskId);
            ctx.CurrentStepId = stepId;
            ctx.CurrentStepDescription = stepDescription;
            ctx.UpdatedAtUtc = DateTime.UtcNow;
        }

        public void AddStepResult(Guid taskId, Guid stepId, string description, ToolResult result)
        {
            var ctx = GetOrCreate(taskId);
            ctx.StepResults[stepId] = new StepResultSummary
            {
                StepId = stepId,
                Description = description,
                Success = result.IsSuccess,
                Summary = result.Summary,
                Details = result.Details,
                Data = result.Data,
                CompletedAtUtc = DateTime.UtcNow
            };
            ctx.UpdatedAtUtc = DateTime.UtcNow;

            // Trim if too large
            TrimContext(ctx);
        }

        public void AddError(Guid taskId, Guid stepId, string error)
        {
            var ctx = GetOrCreate(taskId);
            ctx.Errors.Add(new TaskError
            {
                StepId = stepId,
                Message = error,
                Timestamp = DateTime.UtcNow
            });
            ctx.UpdatedAtUtc = DateTime.UtcNow;
        }

        public void AddFileCreated(Guid taskId, string filePath, string description)
        {
            var ctx = GetOrCreate(taskId);
            ctx.FilesCreated.Add(new FileRecord
            {
                Path = filePath,
                Description = description,
                CreatedAtUtc = DateTime.UtcNow
            });
            ctx.UpdatedAtUtc = DateTime.UtcNow;
        }

        public void AddActionPerformed(Guid taskId, string action)
        {
            var ctx = GetOrCreate(taskId);
            ctx.ActionsPerformed.Add(action);
            ctx.UpdatedAtUtc = DateTime.UtcNow;
        }

        public void SetVariable(Guid taskId, string key, object? value)
        {
            var ctx = GetOrCreate(taskId);
            ctx.Variables[key] = value;
            ctx.UpdatedAtUtc = DateTime.UtcNow;
        }

        public object? GetVariable(Guid taskId, string key)
        {
            if (_contexts.TryGetValue(taskId, out var ctx))
            {
                ctx.Variables.TryGetValue(key, out var value);
                return value;
            }
            return null;
        }

        public TaskContextSnapshot GetSnapshot(Guid taskId)
        {
            if (!_contexts.TryGetValue(taskId, out var ctx))
            {
                return new TaskContextSnapshot { TaskId = taskId, Objective = "Unknown" };
            }

            return new TaskContextSnapshot
            {
                TaskId = taskId,
                Objective = ctx.Objective,
                CurrentStepDescription = ctx.CurrentStepDescription,
                CurrentStepId = ctx.CurrentStepId,
                CompletedSteps = ctx.StepResults.Count(kvp => kvp.Value.Success),
                FailedSteps = ctx.StepResults.Count(kvp => !kvp.Value.Success),
                TotalSteps = ctx.StepResults.Count,
                RecentResults = ctx.StepResults.Values
                    .OrderByDescending(r => r.CompletedAtUtc)
                    .Take(5)
                    .Select(r => new StepResultSummary
                    {
                        StepId = r.StepId,
                        Description = r.Description,
                        Success = r.Success,
                        Summary = r.Summary,
                        Details = r.Details,
                        CompletedAtUtc = r.CompletedAtUtc
                    })
                    .ToList(),
                Errors = ctx.Errors.TakeLast(5).ToList(),
                FilesCreated = ctx.FilesCreated.Select(f => f.Path).ToList(),
                ActionsPerformed = ctx.ActionsPerformed.TakeLast(10).ToList(),
                Variables = new Dictionary<string, object?>(ctx.Variables)
            };
        }

        public async Task<string> GetRelevantMemoryAsync(Guid taskId, string query, int limit = 5)
        {
            if (_memoryRetriever == null) return string.Empty;

            var memories = _memoryRetriever.RetrieveRelevant(query, limit);
            if (memories.Count == 0) return string.Empty;

            return string.Join("\n", memories.Select(m => $"[{m.Category}] {m.Content}"));
        }

        public void Remove(Guid taskId)
        {
            _contexts.TryRemove(taskId, out _);
        }

        private void TrimContext(TaskContext ctx)
        {
            var estimatedSize = JsonSerializer.Serialize(ctx).Length;
            if (estimatedSize <= _maxContextSize) return;

            // Remove oldest step results first (keep last 20)
            if (ctx.StepResults.Count > 20)
            {
                var toRemove = ctx.StepResults.Keys
                    .OrderBy(k => ctx.StepResults[k].CompletedAtUtc)
                    .Take(ctx.StepResults.Count - 20)
                    .ToList();

                foreach (var key in toRemove)
                    ctx.StepResults.TryRemove(key, out _);
            }

            // Trim errors
            if (ctx.Errors.Count > 50)
            {
                ctx.Errors.RemoveRange(0, ctx.Errors.Count - 50);
            }

            // Trim actions
            if (ctx.ActionsPerformed.Count > 100)
            {
                ctx.ActionsPerformed.RemoveRange(0, ctx.ActionsPerformed.Count - 100);
            }
        }

        public void Clear(Guid taskId)
        {
            _contexts.TryRemove(taskId, out _);
        }
    }

    /// <summary>
    /// Full context for a running task.
    /// </summary>
    public class TaskContext
    {
        public Guid TaskId { get; set; }
        public string Objective { get; set; } = string.Empty;
        public Guid? CurrentStepId { get; set; }
        public string CurrentStepDescription { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
        public DateTime UpdatedAtUtc { get; set; }

        public ConcurrentDictionary<Guid, StepResultSummary> StepResults { get; set; } = new ConcurrentDictionary<Guid, StepResultSummary>();
        public List<TaskError> Errors { get; set; } = new List<TaskError>();
        public List<FileRecord> FilesCreated { get; set; } = new List<FileRecord>();
        public List<string> ActionsPerformed { get; set; } = new List<string>();
        public ConcurrentDictionary<string, object?> Variables { get; set; } = new ConcurrentDictionary<string, object?>();
    }

    /// <summary>
    /// Lightweight snapshot for progress reporting and UI.
    /// </summary>
    public class TaskContextSnapshot
    {
        public Guid TaskId { get; set; }
        public string Objective { get; set; } = string.Empty;
        public Guid? CurrentStepId { get; set; }
        public string CurrentStepDescription { get; set; } = string.Empty;
        public int CompletedSteps { get; set; }
        public int FailedSteps { get; set; }
        public int TotalSteps { get; set; }
        public List<StepResultSummary> RecentResults { get; set; } = new List<StepResultSummary>();
        public List<TaskError> Errors { get; set; } = new List<TaskError>();
        public List<string> FilesCreated { get; set; } = new List<string>();
        public List<string> ActionsPerformed { get; set; } = new List<string>();
        public Dictionary<string, object?> Variables { get; set; } = new Dictionary<string, object?>();
    }

    /// <summary>
    /// Summary of a completed step result.
    /// </summary>
    public class StepResultSummary
    {
        public Guid StepId { get; set; }
        public string Description { get; set; } = string.Empty;
        public bool Success { get; set; }
        public string Summary { get; set; } = string.Empty;
        public string? Details { get; set; }
        public IReadOnlyDictionary<string, object?> Data { get; set; } = new Dictionary<string, object?>();
        public DateTime CompletedAtUtc { get; set; }
    }

    /// <summary>
    /// Error record in task context.
    /// </summary>
    public class TaskError
    {
        public Guid StepId { get; set; }
        public string Message { get; set; } = string.Empty;
        public DateTime Timestamp { get; set; }
    }

    /// <summary>
    /// File created during task execution.
    /// </summary>
    public class FileRecord
    {
        public string Path { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
    }
}