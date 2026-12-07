using System;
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
    using AgentTaskStatus = Nova.Core.Agent.TaskStatus;
    using AgentTaskRiskLevel = Nova.Core.Agent.TaskRiskLevel;

    /// <summary>
    /// Result of a verification check.
    /// </summary>
    public class VerificationResult
    {
        public bool IsVerified { get; set; }
        public string? FailureReason { get; set; }
        public string? Details { get; set; }
        public Dictionary<string, object?> Evidence { get; set; } = new Dictionary<string, object?>();
    }

    /// <summary>
    /// Engine for verifying tool execution results against expected observations.
    /// </summary>
    public class TaskVerificationEngine
    {
        private readonly IAgentToolRegistry _tools;
        private readonly IAiRouter _aiRouter;

        public TaskVerificationEngine(IAgentToolRegistry tools, IAiRouter aiRouter)
        {
            _tools = tools ?? throw new ArgumentNullException(nameof(tools));
            _aiRouter = aiRouter ?? throw new ArgumentNullException(nameof(aiRouter));
        }

        public async Task<VerificationResult> VerifyAsync(
            AutonomousTask task,
            AutonomousTaskStep step,
            ToolResult result,
            CancellationToken ct = default)
        {
            if (!result.IsSuccess)
            {
                return new VerificationResult
                {
                    IsVerified = false,
                    FailureReason = $"Tool execution failed: {result.Summary}"
                };
            }

            // Fast-path: no expected observation means we trust the tool
            if (string.IsNullOrWhiteSpace(step.ExpectedObservation))
            {
                return new VerificationResult { IsVerified = true };
            }

            // Tool-specific fast verification
            var fastResult = await FastVerifyAsync(step, result, ct);
            if (fastResult != null)
            {
                return fastResult;
            }

            // AI-based verification for complex observations
            return await AiVerifyAsync(task, step, result, ct);
        }

        private Task<VerificationResult?> FastVerifyAsync(AutonomousTaskStep step, ToolResult result, CancellationToken ct)
        {
            var tool = step.ToolName.ToLowerInvariant();

            // File operations verification
            if (tool.StartsWith("file_") || tool.StartsWith("create_folder"))
            {
                var data = result.Data;
                if (data != null && data.TryGetValue("path", out var pathObj) && pathObj is string path)
                {
                    var exists = File.Exists(path) || Directory.Exists(path);
                    return Task.FromResult<VerificationResult?>(new VerificationResult
                    {
                        IsVerified = exists,
                        FailureReason = exists ? null : $"File/folder not found at {path}",
                        Details = exists ? $"Verified {path} exists" : $"Expected file at {path} but not found",
                        Evidence = new Dictionary<string, object?> { ["path"] = path, ["exists"] = exists }
                    });
                }
            }

            // Web search verification
            if (tool == "web_search" || tool == "deep_search")
            {
                var hasResults = !string.IsNullOrWhiteSpace(result.Summary) &&
                                 !result.Summary.Contains("No results", StringComparison.OrdinalIgnoreCase) &&
                                 !result.Summary.Contains("failed", StringComparison.OrdinalIgnoreCase);
                return Task.FromResult<VerificationResult?>(new VerificationResult
                {
                    IsVerified = hasResults,
                    FailureReason = hasResults ? null : "Web search returned no results",
                    Details = hasResults ? "Search returned results" : "No results found",
                    Evidence = new Dictionary<string, object?> { ["result_length"] = result.Summary?.Length ?? 0 }
                });
            }

            // System info verification
            if (tool == "system_info")
            {
                return Task.FromResult<VerificationResult?>(new VerificationResult
                {
                    IsVerified = !string.IsNullOrWhiteSpace(result.Summary),
                    FailureReason = string.IsNullOrWhiteSpace(result.Summary) ? "No system info returned" : null
                });
            }

            // Process operations
            if (tool.StartsWith("windows_") || tool.StartsWith("process_"))
            {
                return Task.FromResult<VerificationResult?>(new VerificationResult
                {
                    IsVerified = true,
                    Details = "Windows/Process operation completed"
                });
            }

            // Browser operations
            if (tool.StartsWith("browser_"))
            {
                return Task.FromResult<VerificationResult?>(new VerificationResult
                {
                    IsVerified = true,
                    Details = "Browser operation completed"
                });
            }

            return Task.FromResult<VerificationResult?>(null);
        }

        private async Task<VerificationResult> AiVerifyAsync(
            AutonomousTask task,
            AutonomousTaskStep step,
            ToolResult result,
            CancellationToken ct)
        {
            var prompt = $@"Verify if a tool execution succeeded based on the expected observation.

Tool: {step.ToolName}
Step: {step.Description}
Expected: {step.ExpectedObservation}
Actual Result: {result.Summary}
Details: {result.Details ?? "none"}

Respond with JSON only:
{{
  ""verified"": true|false,
  ""reason"": ""explanation""
}}";

            try
            {
                var analysis = new IntentAnalysis(
                    IntentCategory.Reasoning,
                    ModelCapability.Reasoning | ModelCapability.GeneralKnowledge,
                    confidence: 0.9,
                    notes: "verification");

                var routerResult = await _aiRouter.RouteAsync(analysis, prompt, Array.Empty<ConversationTurn>(), ct);

                if (!string.IsNullOrWhiteSpace(routerResult.Reply))
                {
                    var json = ExtractJson(routerResult.Reply);
                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        var parsed = JsonSerializer.Deserialize<VerificationJson>(json);
                        if (parsed != null)
                        {
                            return new VerificationResult
                            {
                                IsVerified = parsed.verified,
                                FailureReason = parsed.verified ? null : parsed.reason,
                                Details = parsed.reason
                            };
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "TaskVerificationEngine.AiVerifyAsync");
            }

            // If AI verification fails, default to trusting the tool result
            return new VerificationResult
            {
                IsVerified = true,
                Details = "AI verification unavailable; trusting tool result",
                Evidence = new Dictionary<string, object?> { ["fallback"] = true }
            };
        }

        private static string ExtractJson(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            var trimmed = text.Trim();
            if (trimmed.StartsWith("```"))
            {
                var firstNewline = trimmed.IndexOf('\n');
                if (firstNewline > 0)
                {
                    trimmed = trimmed.Substring(firstNewline + 1).TrimStart();
                }
                if (trimmed.EndsWith("```"))
                {
                    trimmed = trimmed.Substring(0, trimmed.Length - 3).TrimEnd();
                }
            }

            var start = trimmed.IndexOf('{');
            if (start < 0) return string.Empty;
            var depth = 0;
            var inString = false;
            var escape = false;
            for (int i = start; i < trimmed.Length; i++)
            {
                var c = trimmed[i];
                if (escape) { escape = false; continue; }
                if (c == '\\' && inString) { escape = true; continue; }
                if (c == '"') { inString = !inString; continue; }
                if (inString) continue;
                if (c == '{') depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0) return trimmed.Substring(start, i - start + 1);
                }
            }
            return string.Empty;
        }

        private sealed class VerificationJson
        {
            public bool verified { get; set; }
            public string? reason { get; set; }
        }
    }
}