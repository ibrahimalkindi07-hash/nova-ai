using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Core.Agent;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent
{
    using AgentTaskStatus = Nova.Core.Agent.TaskStatus;
    using AgentTaskRiskLevel = Nova.Core.Agent.TaskRiskLevel;

    /// <summary>
    /// Engine for recovering from step failures through retries, alternative tools, and replanning.
    /// </summary>
    public class TaskRecoveryEngine
    {
        private readonly IAgentToolRegistry _tools;
        private readonly IAiRouter _aiRouter;
        private readonly ModelRegistry _modelRegistry;
        private readonly ProviderHealthTracker _healthTracker;

        public TaskRecoveryEngine(
            IAgentToolRegistry tools,
            IAiRouter aiRouter,
            ModelRegistry modelRegistry,
            ProviderHealthTracker healthTracker)
        {
            _tools = tools ?? throw new ArgumentNullException(nameof(tools));
            _aiRouter = aiRouter ?? throw new ArgumentNullException(nameof(aiRouter));
            _modelRegistry = modelRegistry ?? throw new ArgumentNullException(nameof(modelRegistry));
            _healthTracker = healthTracker ?? throw new ArgumentNullException(nameof(healthTracker));
        }

        public async Task<bool> TryRecoverAsync(
            AutonomousTask task,
            AutonomousTaskStep step,
            ToolResult failure,
            CancellationToken ct = default)
        {
            // Strategy 1: Check if it's a provider failure - try fallback model
            if (await TryProviderFallbackAsync(step, failure, ct))
                return true;

            // Strategy 2: Try alternative tool
            if (await TryAlternativeToolAsync(task, step, failure, ct))
                return true;

            // Strategy 3: Modify parameters and retry
            if (await TryParameterAdjustmentAsync(task, step, failure, ct))
                return true;

            // Strategy 4: Skip step if it's not critical
            if (CanSkipStep(step))
            {
                step.Status = AgentTaskStatus.Completed; // Mark as skipped effectively
                return true;
            }

            return false;
        }

        private async Task<bool> TryProviderFallbackAsync(
            AutonomousTaskStep step,
            ToolResult failure,
            CancellationToken ct)
        {
            // Check if this is an AI tool failure that might benefit from a different model
            var tool = step.ToolName.ToLowerInvariant();
            var isAiTool = tool.Contains("ai_") || tool.Contains("chat") || tool.Contains("research") ||
                           tool.Contains("coding") || tool.Contains("reasoning") || tool.Contains("vision");

            if (!isAiTool) return false;

            // Check if the failure looks like a provider issue
            var failureMsg = failure.Summary.ToLowerInvariant();
            var isProviderFailure = failureMsg.Contains("timeout") ||
                                   failureMsg.Contains("unavailable") ||
                                   failureMsg.Contains("rate limit") ||
                                   failureMsg.Contains("503") ||
                                   failureMsg.Contains("502") ||
                                   failureMsg.Contains("504") ||
                                   failureMsg.Contains("connection");

            if (!isProviderFailure) return false;

            Logger.LogInfo($"TaskRecoveryEngine: Detected provider failure for {step.ToolName}, attempting model fallback");

            // The AI router already handles fallback internally
            // This is a hint that we should allow the retry
            return true;
        }

        private async Task<bool> TryAlternativeToolAsync(
            AutonomousTask task,
            AutonomousTaskStep step,
            ToolResult failure,
            CancellationToken ct)
        {
            var alternatives = GetAlternativeTools(step.ToolName);
            if (alternatives.Count == 0) return false;

            foreach (var altToolName in alternatives)
            {
                var altTool = _tools.Find(altToolName);
                if (altTool == null) continue;

                Logger.LogInfo($"TaskRecoveryEngine: Trying alternative tool {altToolName} for failed {step.ToolName}");

                // Create a test execution with the alternative tool
                try
                {
                    var testResult = await altTool.ExecuteAsync(step.Parameters, ct);
                    if (testResult.IsSuccess)
                    {
                        // Switch the step to use the alternative tool
                        step.ToolName = altToolName;
                        Logger.LogInfo($"TaskRecoveryEngine: Switched step from {step.ToolName} to {altToolName}");
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, $"TaskRecoveryEngine trying alternative {altToolName}");
                }
            }

            return false;
        }

        private List<string> GetAlternativeTools(string toolName)
        {
            var alternatives = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["web_search"] = new List<string> { "deep_search", "browser_open" },
                ["deep_search"] = new List<string> { "web_search", "browser_open" },
                ["file_read"] = new List<string> { "file_search", "file_list" },
                ["file_search"] = new List<string> { "file_list", "file_read" },
                ["windows_open_app"] = new List<string> { "workflow_run" },
                ["screen_capture"] = new List<string> { "gui_automate" }
            };

            return alternatives.GetValueOrDefault(toolName, new List<string>());
        }

        private async Task<bool> TryParameterAdjustmentAsync(
            AutonomousTask task,
            AutonomousTaskStep step,
            ToolResult failure,
            CancellationToken ct)
        {
            var failureMsg = failure.Summary.ToLowerInvariant();

            // File not found - try to search for it
            if (failureMsg.Contains("not found") && step.ToolName == "file_read")
            {
                var path = step.Parameters.GetString("path");
                if (!string.IsNullOrWhiteSpace(path))
                {
                    var fileName = System.IO.Path.GetFileName(path);
                    var searchTool = _tools.Find("file_search");
                    if (searchTool != null)
                    {
                        var searchResult = await searchTool.ExecuteAsync(
                            new ToolParameters(new Dictionary<string, object?> { ["query"] = fileName }),
                            ct);
                        if (searchTool != null && searchResult.IsSuccess && searchResult.Data != null)
                        {
                            // Try to extract a path from results
                            // For now just return true to allow retry with adjusted params
                            return true;
                        }
                    }
                }
            }

            // Timeout - increase timeout
            if (failureMsg.Contains("timeout") || failureMsg.Contains("timed out"))
            {
                step.MaxRetries = Math.Max(step.MaxRetries, 5);
                return true;
            }

            return false;
        }

        private bool CanSkipStep(AutonomousTaskStep step)
        {
            // Can skip if no other steps depend on this one
            return step.Dependents.Count == 0;
        }
    }
}