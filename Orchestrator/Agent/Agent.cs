using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Core.Agent;
using Nova.CommandCenter;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent
{
    /// <summary>
    /// The actual agent loop. Receives a natural-language objective,
    /// pulls relevant memories, asks the planner for a plan, then
    /// runs plan → act → observe → verify → replan until either the
    /// objective is met, the budget is exhausted, or the user
    /// cancels.
    ///
    /// Limits are explicit and bounded:
    /// <list type="bullet">
    /// <item>MaxSteps (default 20): hard cap on the total number of
    ///   tool invocations across the whole task.</item>
    /// <item>MaxRetriesPerStep (default 2): how many times a single
    ///   step is re-attempted before being marked Failed.</item>
    /// <item>MaxReplans (default 1): how many times the agent
    ///   abandons a partially-failed plan and generates a new one
    ///   for the remaining work.</item>
    /// <item>Per-tool timeout: each tool's <c>TimeoutMs</c> enforced
    ///   via <see cref="CancellationTokenSource.CancelAfter"/>.</item>
    /// </list>
    /// </summary>
    public class Agent : IAgent
    {
        public const int DefaultMaxSteps = 20;
        public const int DefaultMaxRetriesPerStep = 2;
        public const int DefaultMaxReplans = 1;

        private readonly IPlanner _planner;
        private readonly IAgentToolRegistry _tools;
        private readonly IRelevantMemoryRetriever _memories;
        private readonly IConfirmationGate? _confirmationGate;
        private readonly IAgentToolContext _context;
        private readonly AgentTaskState _state = new();

        public AgentTaskState CurrentState => _state;

        public Agent(
            IPlanner planner,
            IAgentToolRegistry tools,
            IRelevantMemoryRetriever memories,
            IAgentToolContext context,
            IConfirmationGate? confirmationGate = null)
        {
            _planner = planner ?? throw new ArgumentNullException(nameof(planner));
            _tools = tools ?? throw new ArgumentNullException(nameof(tools));
            _memories = memories ?? throw new ArgumentNullException(nameof(memories));
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _confirmationGate = confirmationGate;
        }

        public async Task<string> RunAsync(string objective, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(objective))
            {
                return "I didn't catch an objective — what would you like me to do?";
            }

            _state.Objective = objective;
            _state.Plan = null;
            _state.Phase = AgentPhase.Planning;
            _state.ProgressHistory.Clear();
            _state.LastError = null;
            _state.StartedAtUtc = DateTime.UtcNow;
            _state.LastUpdatedUtc = DateTime.UtcNow;
            _state.AddProgress("Planning…");

            NovaActivityBus.Publish("AGENT", $"Starting: {objective}");

            try
            {
                // --- 1. Retrieve relevant memories
                var memories = _memories.RetrieveRelevant(objective, limit: 5);
                var memoryText = memories
                    .Select(m => $"[{m.Category}] {m.Content}" + (m.Tags?.Count > 0 ? $" (tags: {string.Join(", ", m.Tags)})" : ""))
                    .ToList();

                _state.AddProgress(memoryText.Count == 0
                    ? "No prior context for this objective."
                    : $"Pulled {memoryText.Count} relevant memor{(memoryText.Count == 1 ? "y" : "ies")}.");

                // --- 2. Build initial plan
                var plan = await _planner.CreatePlanAsync(objective, _tools.Available, memoryText, cancellationToken);
                plan.Objective = string.IsNullOrWhiteSpace(plan.Objective) ? objective : plan.Objective;
                _state.Plan = plan;

                if (plan.Steps.Count == 0)
                {
                    _state.Phase = AgentPhase.Completed;
                    _state.AddProgress("No plan could be created for this objective.");
                    NovaActivityBus.Publish("AGENT", "No plan created");
                    return BuildNoPlanReply(objective);
                }

                _state.AddProgress($"Plan has {plan.Steps.Count} step(s).");
                NovaActivityBus.Publish("AGENT", $"Plan created with {plan.Steps.Count} steps");

                // --- 3. Run the loop
                var totalStepsExecuted = 0;
                var replanCount = 0;

                while (!plan.IsComplete && !cancellationToken.IsCancellationRequested)
                {
                    if (totalStepsExecuted >= DefaultMaxSteps)
                    {
                        _state.LastError = "Maximum number of tool steps reached.";
                        _state.AddProgress(_state.LastError);
                        NovaActivityBus.Publish("AGENT", "Max steps reached");
                        break;
                    }

                    var step = plan.Steps.FirstOrDefault(s => s.Status == StepStatus.Pending || s.Status == StepStatus.Retry);
                    if (step == null)
                    {
                        // Nothing left to attempt; either we succeeded
                        // or the plan has unrunnable failures.
                        break;
                    }

                    _state.Phase = AgentPhase.Working;
                    _state.AddProgress($"Step {step.Index}/{plan.Steps.Count}: {step.Description}");
                    NovaActivityBus.Publish("AGENT", $"Executing step {step.Index}: {step.Description}");

                    var tool = _tools.Find(step.ToolName);
                    if (tool == null)
                    {
                        step.Status = StepStatus.Failed;
                        step.LastError = $"Unknown tool: {step.ToolName}";
                        _state.AddProgress($"  -> tool '{step.ToolName}' is not registered.");
                        NovaActivityBus.Publish("AGENT", $"Tool not found: {step.ToolName}");
                        continue;
                    }

                    if (tool.RequiresConfirmation && _confirmationGate != null)
                    {
                        _state.Phase = AgentPhase.AwaitingConfirmation;
                        var summary = $"{step.Description} ({step.ToolName})";
                        // The gate's pending-action delegate returns
                        // Task<WindowsActionResult>; we wrap the tool
                        // invocation so it does.
                        var pendingAction = new Func<Task<WindowsActionResult>>(async () =>
                        {
                            var toolResult = await ExecuteStepAsync(tool, step, cancellationToken);
                            return toolResult.IsSuccess
                                ? WindowsActionResult.Ok(toolResult.Summary)
                                : WindowsActionResult.Failed(toolResult.Summary);
                        });
                        var prompt = _confirmationGate.RequestConfirmation(summary, pendingAction);
                        _state.AddProgress($"  -> awaiting confirmation: {prompt}");
                        // Mark the step Running so the next loop pass
                        // sees it as in-flight. The confirmation gate
                        // will resolve on a later turn via the
                        // orchestrator.
                        step.Status = StepStatus.Running;
                        step.StartedAtUtc = DateTime.UtcNow;
                        totalStepsExecuted++;
                        // The agent doesn't poll the gate itself — it
                        // returns control to the orchestrator so the
                        // user's "yes"/"no" reply is processed
                        // normally. The next RunAsync call with the
                        // remaining work will continue from here.
                        _state.Phase = AgentPhase.AwaitingConfirmation;
                        return prompt;
                    }

                    var result = await ExecuteStepAsync(tool, step, cancellationToken);
                    totalStepsExecuted++;

                    if (result.IsSuccess)
                    {
                        _state.AddProgress($"  -> {result.Summary}");
                        NovaActivityBus.Publish("AGENT", $"Step completed: {step.Description}");
                    }
                    else
                    {
                        step.Attempts++;
                        if (step.Attempts <= DefaultMaxRetriesPerStep)
                        {
                            step.Status = StepStatus.Retry;
                            step.LastError = result.Summary;
                            _state.AddProgress($"  -> attempt {step.Attempts} failed: {result.Summary}. Will retry.");
                        }
                        else
                        {
                            step.Status = StepStatus.Failed;
                            step.LastError = result.Summary;
                            _state.AddProgress($"  -> step failed after {step.Attempts} attempts: {result.Summary}");
                        }
                    }
                }

                // --- 4. Replan if necessary (capped)
                if (plan.FailedCount > 0 && replanCount < DefaultMaxReplans && !cancellationToken.IsCancellationRequested)
                {
                    replanCount++;
                    _state.AddProgress($"Replanning around {plan.FailedCount} failed step(s)…");
                    var newPlan = await ReplanAsync(plan, memoryText, cancellationToken);
                    if (newPlan.Steps.Count > 0)
                    {
                        newPlan.Objective = plan.Objective;
                        // Append the new steps to the existing plan
                        // (preserves history) and continue.
                        foreach (var s in newPlan.Steps)
                        {
                            s.Index = plan.Steps.Count + 1;
                            plan.Steps.Add(s);
                        }
                        // Retry the failed step by flipping it back to Pending
                        foreach (var f in plan.Steps.Where(x => x.Status == StepStatus.Failed).ToList())
                        {
                            f.Status = StepStatus.Pending;
                            f.Attempts = 0;
                            f.LastError = null;
                        }
                        // Loop again on the augmented plan.
                        goto continueLoop;
                    }
                }

                continueLoop: ;

                // --- 5. Done
                if (plan.IsSuccessful)
                {
                    _state.Phase = AgentPhase.Completed;
                    _state.AddProgress("All steps completed.");
                    NovaActivityBus.Publish("AGENT", "All steps completed successfully");
                    return BuildSuccessReply(plan);
                }
                else
                {
                    _state.Phase = AgentPhase.Error;
                    var failures = plan.Steps.Where(s => s.Status == StepStatus.Failed).ToList();
                    _state.LastError = string.Join("; ", failures.Select(f => f.LastError ?? f.Description));
                    _state.AddProgress("Objective not fully completed.");
                    NovaActivityBus.Publish("AGENT", $"Completed with {failures.Count} failed step(s)");
                    return BuildPartialReply(plan);
                }
            }
            catch (OperationCanceledException)
            {
                _state.Phase = AgentPhase.Idle;
                _state.AddProgress("Cancelled.");
                NovaActivityBus.Publish("AGENT", "Task cancelled");
                return "Okay — I stopped.";
            }
            catch (Exception ex)
            {
                _state.Phase = AgentPhase.Error;
                _state.LastError = ex.Message;
                ErrorHandler.Handle(ex, "Agent run");
                NovaActivityBus.Publish("ERROR", $"Agent error: {ex.Message}");
                return "Something went wrong while I was working on that. The log has the details.";
            }
        }

        private async Task<ToolResult> ExecuteStepAsync(IAgentTool tool, AgentStep step, CancellationToken outerToken)
        {
            step.Status = StepStatus.Running;
            step.StartedAtUtc = DateTime.UtcNow;

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(outerToken);
            cts.CancelAfter(Math.Max(1000, tool.TimeoutMs));

            try
            {
                var result = await tool.ExecuteAsync(step.Parameters, cts.Token);
                step.Result = result;
                step.CompletedAtUtc = DateTime.UtcNow;
                step.Status = result.IsSuccess ? StepStatus.Completed : StepStatus.Retry;
                return result;
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested && !outerToken.IsCancellationRequested)
            {
                step.CompletedAtUtc = DateTime.UtcNow;
                step.LastError = $"Tool '{tool.Name}' timed out after {tool.TimeoutMs}ms.";
                return ToolResult.Failure(step.LastError);
            }
            catch (Exception ex)
            {
                step.CompletedAtUtc = DateTime.UtcNow;
                step.LastError = ex.Message;
                ErrorHandler.Handle(ex, $"Agent tool '{tool.Name}'");
                return ToolResult.Failure(ex.Message);
            }
        }

        private async Task<AgentPlan> ReplanAsync(AgentPlan current, IReadOnlyList<string> memories, CancellationToken ct)
        {
            var remainingObjective = current.Objective + "\n\nThe previous plan had these failures:\n" +
                string.Join("\n", current.Steps.Where(s => s.Status == StepStatus.Failed)
                    .Select(s => $"- Step {s.Index} ({s.ToolName}): {s.LastError ?? "unknown error"}"));
            return await _planner.CreatePlanAsync(remainingObjective, _tools.Available, memories, ct);
        }

        private static string BuildSuccessReply(AgentPlan plan)
        {
            var lines = new List<string> { "Done." };
            foreach (var s in plan.Steps.Where(s => s.Status == StepStatus.Completed))
            {
                if (!string.IsNullOrWhiteSpace(s.Result?.Summary))
                {
                    lines.Add($"• {s.Description}: {s.Result.Summary}");
                }
            }
            return string.Join("\n", lines);
        }

        private static string BuildPartialReply(AgentPlan plan)
        {
            var lines = new List<string> { "I got partway through this — here's the state:" };
            foreach (var s in plan.Steps)
            {
                var mark = s.Status switch
                {
                    StepStatus.Completed => "✓",
                    StepStatus.CompletedWithDoubt => "~",
                    StepStatus.Skipped => "—",
                    StepStatus.Failed => "✗",
                    _ => "·"
                };
                lines.Add($"{mark} {s.Description}{(s.Result != null ? " — " + s.Result.Summary : "")}");
            }
            var failures = plan.Steps.Where(s => s.Status == StepStatus.Failed).ToList();
            if (failures.Count > 0)
            {
                lines.Add("");
                lines.Add("What's blocking:");
                foreach (var f in failures)
                {
                    lines.Add($"  • {f.Description}: {f.LastError ?? "no detail"}");
                }
            }
            return string.Join("\n", lines);
        }

        private static string BuildNoPlanReply(string objective)
        {
            return $"I don't currently have a tool that can handle \"{objective}\".";
        }
    }

    /// <summary>
    /// A side-band the agent can use to read the live system
    /// (processes, working directory, current project, etc.)
    /// without each tool reaching out on its own. Tools depend on
    /// this; the agent constructs it.
    /// </summary>
    public interface IAgentToolContext
    {
        string CurrentWorkingDirectory { get; }
        string? CurrentProjectName { get; }
        string? CurrentProjectPath { get; }
    }
}
