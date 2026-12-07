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
using Nova.Utilities;

namespace Nova.Orchestrator.Agent
{
    using NovaTaskStatus = Nova.Core.Agent.TaskStatus;
    using NovaTaskRiskLevel = Nova.Core.Agent.TaskRiskLevel;
    using NovaTaskResult = Nova.Core.Agent.TaskResult;

    /// <summary>
    /// Enhanced executor for autonomous tasks with verification, recovery, and progress reporting.
    /// </summary>
    public class AutonomousTaskExecutor
    {
        private readonly IAgentToolRegistry _tools;
        private readonly IConfirmationGate? _confirmationGate;
        private readonly IAgentToolContext _context;
        private readonly TaskRecoveryEngine _recoveryEngine;
        private readonly TaskVerificationEngine _verificationEngine;
        private readonly IProgressReporter _progressReporter;
        private readonly TaskContextManager _contextManager;
        private readonly ResourceController _resourceController;

        private readonly ConcurrentDictionary<Guid, AutonomousTask> _activeTasks = new ConcurrentDictionary<Guid, AutonomousTask>();
        private readonly SemaphoreSlim _concurrencySemaphore;

        public AutonomousTaskExecutor(
            IAgentToolRegistry tools,
            IConfirmationGate? confirmationGate,
            IAgentToolContext context,
            TaskRecoveryEngine recoveryEngine,
            TaskVerificationEngine verificationEngine,
            IProgressReporter progressReporter,
            TaskContextManager contextManager,
            ResourceController resourceController,
            int maxConcurrentTasks = 3)
        {
            _tools = tools ?? throw new ArgumentNullException(nameof(tools));
            _confirmationGate = confirmationGate;
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _recoveryEngine = recoveryEngine ?? throw new ArgumentNullException(nameof(recoveryEngine));
            _verificationEngine = verificationEngine ?? throw new ArgumentNullException(nameof(verificationEngine));
            _progressReporter = progressReporter ?? throw new ArgumentNullException(nameof(progressReporter));
            _contextManager = contextManager ?? throw new ArgumentNullException(nameof(contextManager));
            _resourceController = resourceController ?? throw new ArgumentNullException(nameof(resourceController));
            _concurrencySemaphore = new SemaphoreSlim(maxConcurrentTasks, maxConcurrentTasks);
        }

        public async Task<Nova.Core.Agent.TaskResult> ExecuteAsync(
            AutonomousTask task,
            CancellationToken cancellationToken = default)
        {
            if (!_activeTasks.TryAdd(task.Id, task))
            {
                throw new InvalidOperationException($"Task {task.Id} is already running.");
            }

            try
            {
                await _concurrencySemaphore.WaitAsync(cancellationToken);
                _resourceController.RegisterTask(task.Id);

                task.Status = NovaTaskStatus.Running;
                task.StartedAtUtc = DateTime.UtcNow;
                _progressReporter.ReportProgress(task.Id, "Task started", 0);

                var result = await ExecuteTaskLoopAsync(task, cancellationToken);

                task.CompletedAtUtc = DateTime.UtcNow;
                task.Status = result.IsSuccessful ? NovaTaskStatus.Completed : NovaTaskStatus.Failed;
                _progressReporter.ReportProgress(task.Id, "Task completed", 100);

                return result;
            }
            catch (OperationCanceledException)
            {
                task.Status = NovaTaskStatus.Cancelled;
                _progressReporter.ReportProgress(task.Id, "Task cancelled", 0);
                throw;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, $"AutonomousTaskExecutor.ExecuteAsync({task.Id})");
                task.Status = NovaTaskStatus.Failed;
                task.LastError = ex.Message;
                return new Nova.Core.Agent.TaskResult
                {
                    TaskId = task.Id,
                    Summary = $"Task failed: {ex.Message}",
                    Errors = new List<string> { ex.Message },
                    CompletedAtUtc = DateTime.UtcNow
                };
            }
            finally
            {
                _concurrencySemaphore.Release();
                _resourceController.UnregisterTask(task.Id);
                _activeTasks.TryRemove(task.Id, out _);
            }
        }

        private async Task<Nova.Core.Agent.TaskResult> ExecuteTaskLoopAsync(AutonomousTask task, CancellationToken ct)
        {
            var allResults = new List<Nova.Core.Agent.TaskResult>();
            var totalSteps = task.TotalSteps;
            var completedSteps = 0;

            while (!task.IsComplete && !ct.IsCancellationRequested)
            {
                var readySteps = task.GetReadySteps();
                if (readySteps.Count == 0)
                {
                    // No ready steps - check for blocked/failed
                    if (task.Steps.Values.Any(s => s.Status == NovaTaskStatus.Failed))
                    {
                        break;
                    }
                    // No ready steps but not complete - might be circular or all blocked
                    await Task.Delay(100, ct);
                    continue;
                }

                // Execute ready steps (in parallel if independent)
                var stepTasks = readySteps.Select(stepId => ExecuteStepAsync(task, stepId, ct)).ToList();
                var stepResults = await Task.WhenAll(stepTasks);

                foreach (var stepResult in stepResults)
                {
                    allResults.Add(stepResult);
                    completedSteps++;
                    var progress = totalSteps > 0 ? (double)completedSteps / totalSteps * 100 : 0;
                    _progressReporter.ReportProgress(task.Id, stepResult.Summary, progress);
                }
            }

            var taskResult = new Nova.Core.Agent.TaskResult
            {
                TaskId = task.Id,
                Summary = task.IsSuccessful ? "Task completed successfully" : "Task completed with errors",
                FilesCreated = allResults.SelectMany(r => r.FilesCreated).Distinct().ToList(),
                ActionsPerformed = allResults.SelectMany(r => r.ActionsPerformed).Distinct().ToList(),
                Errors = allResults.SelectMany(r => r.Errors).Distinct().ToList(),
                Warnings = allResults.SelectMany(r => r.Warnings).Distinct().ToList(),
                CompletedAtUtc = DateTime.UtcNow,
                Duration = task.CompletedAtUtc.HasValue && task.StartedAtUtc.HasValue
                    ? task.CompletedAtUtc.Value - task.StartedAtUtc.Value
                    : TimeSpan.Zero
            };

            return taskResult;
        }

        private async Task<Nova.Core.Agent.TaskResult> ExecuteStepAsync(AutonomousTask task, Guid stepId, CancellationToken ct)
        {
            var step = task.GetStep(stepId);
            if (step == null)
            {
                return new Nova.Core.Agent.TaskResult
                {
                    TaskId = task.Id,
                    Summary = $"Step {stepId} not found",
                    Errors = new List<string> { $"Step {stepId} not found" }
                };
            }

            step.Status = NovaTaskStatus.Running;
            step.StartedAtUtc = DateTime.UtcNow;
            _progressReporter.ReportStepProgress(task.Id, stepId, "Starting", 0);

            // Check confirmation for high-risk steps
            if (step.RequiresConfirmation && _confirmationGate != null)
            {
                var confirmed = await RequestConfirmationAsync(task, step, ct);
                if (!confirmed)
                {
                    step.Status = NovaTaskStatus.Cancelled;
                    step.LastError = "User cancelled";
                    return new Nova.Core.Agent.TaskResult
                    {
                        TaskId = task.Id,
                        Summary = $"Step cancelled by user: {step.Description}",
                        Warnings = new List<string> { "Step cancelled by user confirmation" }
                    };
                }
            }

            var tool = _tools.Find(step.ToolName);
            if (tool == null)
            {
                step.Status = NovaTaskStatus.Failed;
                step.LastError = $"Unknown tool: {step.ToolName}";
                return new Nova.Core.Agent.TaskResult
                {
                    TaskId = task.Id,
                    Summary = $"Unknown tool: {step.ToolName}",
                    Errors = new List<string> { $"Tool '{step.ToolName}' not found" }
                };
            }

            // Execute with retries
            ToolResult result = null;
            for (int attempt = 0; attempt <= step.MaxRetries; attempt++)
            {
                step.Attempts = attempt;
                _progressReporter.ReportStepProgress(task.Id, stepId, $"Executing (attempt {attempt + 1})", attempt * 25);

                using var stepCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                stepCts.CancelAfter(Math.Max(1000, tool.TimeoutMs));

                try
                {
                    result = await tool.ExecuteAsync(step.Parameters, stepCts.Token);
                    break;
                }
                catch (OperationCanceledException) when (stepCts.IsCancellationRequested && !ct.IsCancellationRequested)
                {
                    result = ToolResult.Failure($"Tool timed out after {tool.TimeoutMs}ms");
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, $"AutonomousTaskExecutor step {step.ToolName}");
                    result = ToolResult.Failure(ex.Message);
                }

                if (result.IsSuccess) break;

                if (attempt < step.MaxRetries)
                {
                    await _recoveryEngine.TryRecoverAsync(task, step, result, ct);
                    await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), ct);
                }
            }

            step.Result = result;
            step.CompletedAtUtc = DateTime.UtcNow;

            if (result.IsSuccess)
            {
                // Verify the result
                var verification = await _verificationEngine.VerifyAsync(task, step, result, ct);
                if (verification.IsVerified)
                {
                    step.Status = NovaTaskStatus.Completed;
                    _progressReporter.ReportStepProgress(task.Id, stepId, "Verified", 100);
                    return new Nova.Core.Agent.TaskResult
                    {
                        TaskId = task.Id,
                        Summary = $"Step completed: {step.Description}",
                        ActionsPerformed = new List<string> { step.Description },
                        Data = new Dictionary<string, object?>(result.Data)
                    };
                }
                else
                {
                    step.Status = NovaTaskStatus.Failed;
                    step.LastError = $"Verification failed: {verification.FailureReason}";
                    return new Nova.Core.Agent.TaskResult
                    {
                        TaskId = task.Id,
                        Summary = $"Verification failed: {verification.FailureReason}",
                        Errors = new List<string> { verification.FailureReason }
                    };
                }
            }
            else
            {
                step.Status = NovaTaskStatus.Failed;
                step.LastError = result.Summary;
                return new Nova.Core.Agent.TaskResult
                {
                    TaskId = task.Id,
                    Summary = $"Step failed: {result.Summary}",
                    Errors = new List<string> { result.Summary }
                };
            }
        }

        private async Task<bool> RequestConfirmationAsync(AutonomousTask task, AutonomousTaskStep step, CancellationToken ct)
        {
            var summary = $"{step.Description} ({step.ToolName})";
            var pendingAction = new Func<Task<WindowsActionResult>>(async () =>
            {
                var tool = _tools.Find(step.ToolName);
                if (tool == null) return WindowsActionResult.Failed("Tool not found");
                var result = await tool.ExecuteAsync(step.Parameters, ct);
                return result.IsSuccess
                    ? WindowsActionResult.Ok(result.Summary)
                    : WindowsActionResult.Failed(result.Summary);
            });

            var prompt = _confirmationGate.RequestConfirmation(summary, pendingAction);
            // In a real implementation, this would wait for user response
            // For now, we'll auto-approve low/medium risk and require manual for high
            return step.RiskLevel != NovaTaskRiskLevel.High;
        }

        public IReadOnlyList<AutonomousTask> GetActiveTasks() => _activeTasks.Values.ToList();

        public AutonomousTask? GetTask(Guid id) => _activeTasks.TryGetValue(id, out var task) ? task : null;

        public bool CancelTask(Guid id)
        {
            if (_activeTasks.TryGetValue(id, out var task))
            {
                task.Status = NovaTaskStatus.Cancelled;
                return true;
            }
            return false;
        }
    }
}