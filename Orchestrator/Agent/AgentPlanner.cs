using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Core.Agent;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent
{
    /// <summary>
    /// The AI-driven planner. Calls the existing
    /// <see cref="IAiRouter"/> (so it uses the right configured
    /// model for reasoning) to turn a natural-language objective
    /// into a JSON <see cref="AgentPlan"/>. The agent loop then
    /// executes the plan step-by-step.
    ///
    /// Plan-generation prompt structure (kept compact on purpose):
    /// <list type="bullet">
    /// <item>System: "You are Nova's planner. Output a JSON plan only."</item>
    /// <item>Available tools: name + category + description (from
    ///   <see cref="IAgentToolRegistry.DescribeForPlanner"/>)</item>
    /// <item>Relevant memories (from <see cref="IRelevantMemoryRetriever"/>)</item>
    /// <item>User objective</item>
    /// <item>Schema reminder (the JSON shape the agent expects)</item>
    /// </list>
    /// </summary>
    public class AgentPlanner : IPlanner
    {
        private const string PlanningSystemPrompt = @"You are Nova's planner. Your job is to turn a user's natural-language objective into a concrete, executable plan for an autonomous agent.

You must output a single JSON object and nothing else — no prose, no markdown fences, no explanations.

The JSON schema is:
{
  ""objective"": ""<the user's objective, echoed back>"",
  ""steps"": [
    {
      ""description"": ""<one sentence: what this step should accomplish>"",
      ""tool"": ""<exact tool name from the available tools list, snake_case>"",
      ""parameters"": { ""<param name>"": ""<param value>"", ... },
      ""expected_observation"": ""<one sentence: what success looks like for this step>""
    }
  ]
}

Rules:
- Use ONLY tools from the available tools list. Do not invent tool names.
- Keep the plan minimal: only steps that are actually required to achieve the objective.
- Parameters must be concrete values, not placeholders.
- If a single tool call can answer the user, produce a one-step plan.
- If you have no tool that can accomplish the objective, produce an empty steps array.
- Do not include conversational, planning, or meta steps.
";

        private readonly IAiRouter _aiRouter;
        private readonly IAgentToolRegistry _tools;

        public AgentPlanner(IAiRouter aiRouter, IAgentToolRegistry tools)
        {
            _aiRouter = aiRouter ?? throw new ArgumentNullException(nameof(aiRouter));
            _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        }

        public async Task<AgentPlan> CreatePlanAsync(
            string objective,
            IReadOnlyList<IAgentTool> availableTools,
            IReadOnlyList<string> relevantMemories,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(objective))
            {
                return new AgentPlan { Objective = objective ?? string.Empty };
            }

            var prompt = BuildPlannerPrompt(objective, availableTools, relevantMemories);
            var analysis = new IntentAnalysis(
                IntentCategory.Reasoning,
                ModelCapability.Reasoning | ModelCapability.Planning | ModelCapability.GeneralKnowledge,
                confidence: 0.9,
                notes: "agent planning");

            AiRouterResult result;
            try
            {
                result = await _aiRouter.RouteAsync(analysis, prompt, Array.Empty<ConversationTurn>(), cancellationToken);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Agent planner: AI call failed");
                return FallbackPlan(objective, "planner could not reach an AI model");
            }

            if (string.IsNullOrWhiteSpace(result.Reply))
            {
                return FallbackPlan(objective, "planner received an empty reply");
            }

            return ParsePlanFromReply(objective, result.Reply, availableTools);
        }

        private string BuildPlannerPrompt(string objective, IReadOnlyList<IAgentTool> tools, IReadOnlyList<string> memories)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(PlanningSystemPrompt);
            sb.AppendLine();
            sb.AppendLine("Available tools:");
            sb.AppendLine(tools.Count == 0 ? "(none)" : string.Join("\n", tools.Select(t => $"- {t.Name} [{t.Category.ToString().ToLowerInvariant()}]: {t.Description}")));
            if (memories != null && memories.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Relevant context from memory:");
                foreach (var m in memories) sb.AppendLine("- " + m);
            }
            sb.AppendLine();
            sb.AppendLine("User objective:");
            sb.AppendLine(objective);
            sb.AppendLine();
            sb.AppendLine("Output the JSON plan now.");
            return sb.ToString();
        }

        private static AgentPlan FallbackPlan(string objective, string reason)
        {
            return new AgentPlan
            {
                Objective = objective,
                Steps = new List<AgentStep>()
            }.WithNote(reason);
        }

        private AgentPlan ParsePlanFromReply(string objective, string reply, IReadOnlyList<IAgentTool> availableTools)
        {
            var json = ExtractFirstJsonObject(reply);
            if (string.IsNullOrWhiteSpace(json))
            {
                Logger.LogWarning("AgentPlanner: AI reply contained no JSON object; returning empty plan.");
                return new AgentPlan { Objective = objective };
            }

            try
            {
                var options = new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    ReadCommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                };
                var parsed = JsonSerializer.Deserialize<PlannerJsonShape>(json, options);
                if (parsed == null)
                {
                    return new AgentPlan { Objective = objective };
                }

                var plan = new AgentPlan
                {
                    Objective = string.IsNullOrWhiteSpace(parsed.objective) ? objective : parsed.objective!,
                    Steps = new List<AgentStep>()
                };

                var toolNames = availableTools.Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

                if (parsed.steps != null)
                {
                    for (int i = 0; i < parsed.steps.Count; i++)
                    {
                        var s = parsed.steps[i];
                        if (s == null || string.IsNullOrWhiteSpace(s.tool)) continue;
                        if (!toolNames.Contains(s.tool))
                        {
                            Logger.LogWarning($"AgentPlanner: AI proposed unknown tool '{s.tool}'; skipping step {i + 1}.");
                            continue;
                        }

                        var step = new AgentStep
                        {
                            Index = plan.Steps.Count + 1,
                            Description = s.description ?? string.Empty,
                            ToolName = s.tool!,
                            Parameters = s.parameters != null
                                ? new ToolParameters(s.parameters.ToDictionary(kv => kv.Key, kv => (object?)kv.Value))
                                : new ToolParameters(),
                            ExpectedObservation = s.expected_observation ?? string.Empty,
                            Status = StepStatus.Pending
                        };
                        plan.Steps.Add(step);
                    }
                }

                return plan;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "AgentPlanner: failed to parse AI reply");
                return new AgentPlan { Objective = objective };
            }
        }

        /// <summary>
        /// AI models sometimes wrap their JSON in prose or markdown
        /// fences. Find the first balanced <c>{ ... }</c> object in
        /// the reply and return just that substring.
        /// </summary>
        private static string ExtractFirstJsonObject(string reply)
        {
            if (string.IsNullOrWhiteSpace(reply)) return string.Empty;
            var trimmed = reply.Trim();
            if (trimmed.StartsWith("```"))
            {
                // Strip opening and closing ```json fences if present.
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

        // Internal DTO matching the JSON the planner prompt asks the
        // AI to produce. Snake-case property names because the prompt
        // uses snake_case.
        private sealed class PlannerJsonShape
        {
            public string? objective { get; set; }
            public List<PlannerStepJsonShape>? steps { get; set; }
        }

        private sealed class PlannerStepJsonShape
        {
            public string? description { get; set; }
            public string? tool { get; set; }
            public Dictionary<string, object?>? parameters { get; set; }
            public string? expected_observation { get; set; }
        }
    }

    internal static class AgentPlanExtensions
    {
        public static AgentPlan WithNote(this AgentPlan plan, string note)
        {
            // Attach a debugging note as a no-op first step that the
            // agent loop will skip — but it preserves the reason in
            // the plan for the architecture view to show.
            plan.Steps.Add(new AgentStep
            {
                Index = 1,
                Description = note,
                ToolName = "_note",
                Status = StepStatus.Skipped
            });
            return plan;
        }
    }
}
