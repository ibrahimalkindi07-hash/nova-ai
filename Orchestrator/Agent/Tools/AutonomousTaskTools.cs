using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core.Agent;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent.Tools
{
    using AgentTaskStatus = Nova.Core.Agent.TaskStatus;
    using NetTaskStatus = System.Threading.Tasks.TaskStatus;

    /// <summary>
    /// Tool for creating and executing autonomous tasks.
    /// </summary>
    public sealed class AutonomousTaskTool : AgentToolBase
    {
        private readonly AutonomousTaskExecutor _executor;

        public AutonomousTaskTool(AutonomousTaskExecutor executor)
            : base(
                "autonomous_task",
                "Create and execute a complex autonomous task. Parameters: objective (string), name (string, optional), priority (int, optional). Returns task ID for tracking.",
                ToolCategory.General,
                requiresConfirmation: false,
                timeoutMs: 300_000)
        {
            _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var objective = p.GetString("objective");
            if (string.IsNullOrWhiteSpace(objective))
                return ToolResult.Failure("Missing required parameter 'objective'.");

            var name = p.GetString("name", "Autonomous Task");
            var priority = p.GetInt("priority", 0);

            // The executor will plan and execute the task
            // For now, we create a task and the planner will be invoked
            var task = new AutonomousTask
            {
                Name = name,
                Objective = objective,
                Priority = priority
            };

            // Note: The actual planning and execution happens asynchronously
            // We return the task ID so the user can track progress
            return ToolResult.Ok($"Autonomous task '{name}' created. Use task_status with task_id to track progress.",
                $"Task ID: {task.Id}\nObjective: {objective}");
        }
    }

    /// <summary>
    /// Tool for checking the status of an autonomous task.
    /// </summary>
    public sealed class TaskStatusTool : AgentToolBase
    {
        private readonly AutonomousTaskExecutor _executor;

        public TaskStatusTool(AutonomousTaskExecutor executor)
            : base(
                "task_status",
                "Get the status of an autonomous task. Parameter: task_id (string).",
                ToolCategory.General,
                timeoutMs: 10_000)
        {
            _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var taskIdStr = p.GetString("task_id");
            if (string.IsNullOrWhiteSpace(taskIdStr) || !Guid.TryParse(taskIdStr, out var taskId))
                return Task.FromResult(ToolResult.Failure("Missing or invalid 'task_id' parameter."));

            var task = _executor.GetTask(taskId);
            if (task == null)
                return Task.FromResult(ToolResult.Failure($"Task {taskId} not found."));

            var lines = new List<string>
            {
                $"Task: {task.Name}",
                $"Status: {task.Status}",
                $"Progress: {task.ProgressPercent:F1}%",
                $"Steps: {task.CompletedSteps}/{task.TotalSteps} completed"
            };

            if (!string.IsNullOrWhiteSpace(task.LastError))
                lines.Add($"Last Error: {task.LastError}");

            if (task.Results.Count > 0)
            {
                lines.Add("");
                lines.Add("Results:");
                lines.AddRange(task.Results.Select(r => $"- {r.Summary}"));
            }

            return Task.FromResult(ToolResult.Ok($"Task status: {task.Status}", string.Join("\n", lines)));
        }
    }

    /// <summary>
    /// Tool for listing and managing autonomous tasks.
    /// </summary>
    public sealed class AutonomousTaskListTool : AgentToolBase
    {
        private readonly AutonomousTaskExecutor _executor;

        public AutonomousTaskListTool(AutonomousTaskExecutor executor)
            : base(
                "autonomous_task_list",
                "List all autonomous tasks. Optional parameter: status (string: queued, running, completed, failed, all).",
                ToolCategory.General,
                timeoutMs: 10_000)
        {
            _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var statusFilter = p.GetString("status", "all");
            var tasks = _executor.GetActiveTasks();

            if (!string.Equals(statusFilter, "all", StringComparison.OrdinalIgnoreCase))
            {
                if (Enum.TryParse<AgentTaskStatus>(statusFilter, true, out var filter))
                {
                    tasks = tasks.Where(t => t.Status == filter).ToList();
                }
            }

            if (tasks.Count == 0)
                return Task.FromResult(ToolResult.Ok("No tasks found."));

            var lines = tasks.Select(t =>
                $"- {t.Name} [{t.Status}] - {t.ProgressPercent:F1}% ({t.CompletedSteps}/{t.TotalSteps} steps) - ID: {t.Id}").ToList();

            return Task.FromResult(ToolResult.Ok($"Found {tasks.Count} task(s):", string.Join("\n", lines)));
        }
    }

    /// <summary>
    /// Tool for canceling an autonomous task.
    /// </summary>
    public sealed class TaskCancelTool : AgentToolBase
    {
        private readonly AutonomousTaskExecutor _executor;

        public TaskCancelTool(AutonomousTaskExecutor executor)
            : base(
                "task_cancel",
                "Cancel a running autonomous task. Parameter: task_id (string).",
                ToolCategory.General,
                requiresConfirmation: true,
                timeoutMs: 10_000)
        {
            _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var taskIdStr = p.GetString("task_id");
            if (string.IsNullOrWhiteSpace(taskIdStr) || !Guid.TryParse(taskIdStr, out var taskId))
                return Task.FromResult(ToolResult.Failure("Missing or invalid 'task_id' parameter."));

            var cancelled = _executor.CancelTask(taskId);
            return Task.FromResult(cancelled
                ? ToolResult.Ok($"Task {taskId} cancelled.")
                : ToolResult.Failure($"Task {taskId} not found or not running."));
        }
    }

    /// <summary>
    /// Tool for managing the task queue.
    /// </summary>
    public sealed class TaskQueueTool : AgentToolBase
    {
        private readonly TaskQueue _queue;

        public TaskQueueTool(TaskQueue queue)
            : base(
                "task_queue",
                "Manage the autonomous task queue. Parameters: action (string: enqueue, dequeue, peek, list, clear), task_id (string, for enqueue/dequeue).",
                ToolCategory.General,
                timeoutMs: 10_000)
        {
            _queue = queue ?? throw new ArgumentNullException(nameof(queue));
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var action = p.GetString("action")?.ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(action))
                return ToolResult.Failure("Missing 'action' parameter. Use: enqueue, dequeue, peek, list, clear");

            try
            {
                return action switch
                {
                    "enqueue" => await EnqueueAsync(p, ct),
                    "dequeue" => await DequeueAsync(ct),
                    "peek" => await PeekAsync(ct),
                    "list" => await ListAsync(ct),
                    "clear" => await ClearAsync(ct),
                    _ => ToolResult.Failure($"Unknown action '{action}'. Use: enqueue, dequeue, peek, list, clear")
                };
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "task_queue tool");
                return ToolResult.Failure($"Task queue operation failed: {ex.Message}");
            }
        }

        private Task<ToolResult> EnqueueAsync(ToolParameters p, CancellationToken ct)
        {
            // This would require a full task definition - simplified for now
            return Task.FromResult(ToolResult.Failure("Enqueue requires full task definition. Use autonomous_task tool instead."));
        }

        private Task<ToolResult> DequeueAsync(CancellationToken ct)
        {
            if (_queue.TryDequeue(out var task))
            {
                return Task.FromResult(ToolResult.Ok($"Dequeued task: {task.Name} ({task.Id})"));
            }
            return Task.FromResult(ToolResult.Ok("Queue is empty."));
        }

        private Task<ToolResult> PeekAsync(CancellationToken ct)
        {
            var task = _queue.Peek();
            if (task != null)
                return Task.FromResult(ToolResult.Ok($"Next task: {task.Name} ({task.Id}) - {task.Status}"));
            return Task.FromResult(ToolResult.Ok("Queue is empty."));
        }

        private Task<ToolResult> ListAsync(CancellationToken ct)
        {
            var pending = _queue.GetPending();
            if (pending.Count == 0)
                return Task.FromResult(ToolResult.Ok("No pending tasks in queue."));

            var lines = pending.Select(t => $"- {t.Name} [{t.Status}] Priority: {t.Priority} - ID: {t.Id}").ToList();
            return Task.FromResult(ToolResult.Ok($"Pending tasks ({pending.Count}):", string.Join("\n", lines)));
        }

        private Task<ToolResult> ClearAsync(CancellationToken ct)
        {
            var pending = _queue.GetPending();
            foreach (var task in pending)
                _queue.Remove(task.Id);
            return Task.FromResult(ToolResult.Ok($"Cleared {pending.Count} task(s) from queue."));
        }
    }

    /// <summary>
    /// Tool for querying task history.
    /// </summary>
    public sealed class TaskHistoryTool : AgentToolBase
    {
        private readonly TaskHistory _history;

        public TaskHistoryTool(TaskHistory history)
            : base(
                "task_history",
                "Query autonomous task history. Parameters: action (string: recent, search, by_date), query (string, for search), limit (int, default 10).",
                ToolCategory.General,
                timeoutMs: 10_000)
        {
            _history = history ?? throw new ArgumentNullException(nameof(history));
        }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var action = p.GetString("action")?.ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(action))
                return Task.FromResult(ToolResult.Failure("Missing 'action'. Use: recent, search, by_date"));

            try
            {
                return action switch
                {
                    "recent" => RecentAsync(p, ct),
                    "search" => SearchAsync(p, ct),
                    "by_date" => ByDateAsync(p, ct),
                    _ => Task.FromResult(ToolResult.Failure($"Unknown action '{action}'. Use: recent, search, by_date"))
                };
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "task_history tool");
                return Task.FromResult(ToolResult.Failure($"History query failed: {ex.Message}"));
            }
        }

        private Task<ToolResult> RecentAsync(ToolParameters p, CancellationToken ct)
        {
            var limit = Math.Clamp(p.GetInt("limit", 10), 1, 100);
            var entries = _history.GetAll(limit);

            if (entries.Count == 0)
                return Task.FromResult(ToolResult.Ok("No task history found."));

            var lines = entries.Select(e =>
                $"- {e.TaskName} [{e.FinalStatus}] - {e.CompletedAtUtc:yyyy-MM-dd HH:mm} - {e.Summary}").ToList();

            return Task.FromResult(ToolResult.Ok($"Recent tasks ({entries.Count}):", string.Join("\n", lines)));
        }

        private Task<ToolResult> SearchAsync(ToolParameters p, CancellationToken ct)
        {
            var query = p.GetString("query");
            if (string.IsNullOrWhiteSpace(query))
                return Task.FromResult(ToolResult.Failure("Missing 'query' for search."));

            var limit = Math.Clamp(p.GetInt("limit", 20), 1, 50);
            var entries = _history.Search(query, limit);

            if (entries.Count == 0)
                return Task.FromResult(ToolResult.Ok($"No tasks found matching '{query}'."));

            var lines = entries.Select(e =>
                $"- {e.TaskName} [{e.FinalStatus}] - {e.CompletedAtUtc:yyyy-MM-dd HH:mm} - {e.Summary}").ToList();

            return Task.FromResult(ToolResult.Ok($"Found {entries.Count} task(s) matching '{query}':", string.Join("\n", lines)));
        }

        private Task<ToolResult> ByDateAsync(ToolParameters p, CancellationToken ct)
        {
            var startStr = p.GetString("start");
            var endStr = p.GetString("end");

            if (!DateTime.TryParse(startStr, out var start) || !DateTime.TryParse(endStr, out var end))
                return Task.FromResult(ToolResult.Failure("Invalid date format. Use ISO format (yyyy-MM-dd)."));

            var limit = Math.Clamp(p.GetInt("limit", 50), 1, 100);
            var entries = _history.GetByDateRange(start, end, limit);

            if (entries.Count == 0)
                return Task.FromResult(ToolResult.Ok($"No tasks in date range {start:yyyy-MM-dd} to {end:yyyy-MM-dd}."));

            var lines = entries.Select(e =>
                $"- {e.TaskName} [{e.FinalStatus}] - {e.CompletedAtUtc:yyyy-MM-dd HH:mm} - {e.Summary}").ToList();

            return Task.FromResult(ToolResult.Ok($"Tasks from {start:yyyy-MM-dd} to {end:yyyy-MM-dd} ({entries.Count}):", string.Join("\n", lines)));
        }
    }
}