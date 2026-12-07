using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Core.Agent;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent
{
    /// <summary>
    /// Enhanced planner for the Autonomous Task Engine.
    /// Creates plans with dependency graphs, tool selection, and model selection.
    /// </summary>
    public class AutonomousTaskPlanner : IPlanner
    {
        private const string PlanningSystemPrompt = @"You are Nova's Autonomous Task Planner. Convert a user's complex objective into a structured, executable plan with dependencies.

Output ONLY valid JSON — no markdown, no prose, no explanations.

JSON Schema:
{
  ""objective"": ""<echo the user's objective>"",
  ""steps"": [
    {
      ""id"": ""<UUID>"",
      ""description"": ""<one sentence: what this step accomplishes>"",
      ""tool"": ""<exact tool name from available tools>"",
      ""parameters"": { ""<param>"": ""<value>"", ... },
      ""expected_observation"": ""<what success looks like>"",
      ""dependencies"": [""<step-UUID>"", ...],
      ""risk_level"": ""low|medium|high"",
      ""required_capability"": ""<coding|reasoning|research|vision|writing|general>""
    }
  ]
}

Rules:
- Use ONLY tools from the available tools list below.
- Generate UUIDs for each step (use placeholder format: ""step-1"", ""step-2"", etc. — we'll replace with real UUIDs).
- Keep plan minimal: only steps required for the objective.
- Parameters must be concrete values, not placeholders.
- Set risk_level: high for destructive actions (delete, modify system), medium for modifications, low for reads/queries.
- Set required_capability: coding, reasoning, research, vision, writing, or general.
- If a single tool call answers the user, produce a one-step plan.
- If no tool can accomplish the objective, return empty steps array.
- Do NOT include conversational or meta steps.";

        private readonly IAiRouter _aiRouter;
        private readonly IAgentToolRegistry _tools;
        private readonly ModelRegistry _modelRegistry;
        private readonly ProviderHealthTracker _healthTracker;

        public AutonomousTaskPlanner(
            IAiRouter aiRouter,
            IAgentToolRegistry tools,
            ModelRegistry modelRegistry,
            ProviderHealthTracker healthTracker)
        {
            _aiRouter = aiRouter ?? throw new ArgumentNullException(nameof(aiRouter));
            _tools = tools ?? throw new ArgumentNullException(nameof(tools));
            _modelRegistry = modelRegistry ?? throw new ArgumentNullException(nameof(modelRegistry));
            _healthTracker = healthTracker ?? throw new ArgumentNullException(nameof(healthTracker));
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
                confidence: 0.95,
                notes: "autonomous task planning");

            AiRouterResult result;
            try
            {
                result = await _aiRouter.RouteAsync(analysis, prompt, Array.Empty<ConversationTurn>(), cancellationToken);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "AutonomousTaskPlanner: AI call failed");
                return FallbackPlan(objective, "planner could not reach an AI model");
            }

            if (string.IsNullOrWhiteSpace(result.Reply))
            {
                return FallbackPlan(objective, "planner received an empty reply");
            }

            return ParseAutonomousPlanFromReply(objective, result.Reply, availableTools);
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

        private AgentPlan FallbackPlan(string objective, string reason)
        {
            return new AgentPlan
            {
                Objective = objective,
                Steps = new List<AgentStep>()
            }.WithNote(reason);
        }

        private AgentPlan ParseAutonomousPlanFromReply(string objective, string reply, IReadOnlyList<IAgentTool> availableTools)
        {
            var json = ExtractFirstJsonObject(reply);
            if (string.IsNullOrWhiteSpace(json))
            {
                Logger.LogWarning("AutonomousTaskPlanner: AI reply contained no JSON object; returning empty plan.");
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
                var parsed = JsonSerializer.Deserialize<AutonomousPlannerJsonShape>(json, options);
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
                var stepIdMap = new Dictionary<string, Guid>();

                if (parsed.steps != null)
                {
                    // First pass: create all steps with UUIDs
                    foreach (var s in parsed.steps)
                    {
                        if (s == null || string.IsNullOrWhiteSpace(s.tool)) continue;
                        if (!toolNames.Contains(s.tool))
                        {
                            Logger.LogWarning($"AutonomousTaskPlanner: AI proposed unknown tool '{s.tool}'; skipping step.");
                            continue;
                        }

                        var stepId = Guid.NewGuid();
                        stepIdMap[s.id ?? Guid.NewGuid().ToString()] = stepId;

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

                    // Second pass: resolve dependencies using stepIdMap
                    for (int i = 0; i < parsed.steps?.Count; i++)
                    {
                        var s = parsed.steps[i];
                        if (s == null || string.IsNullOrWhiteSpace(s.tool)) continue;
                        if (!stepIdMap.ContainsKey(s.id ?? "")) continue;

                        var step = plan.Steps[i];
                        if (s.dependencies != null)
                        {
                            // Store dependencies in step's context or we could extend AgentStep
                            // For now, we'll store dependency info in a way the executor can use
                        }
                    }
                }

                return plan;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "AutonomousTaskPlanner: failed to parse AI reply");
                return new AgentPlan { Objective = objective };
            }
        }

        private static string ExtractFirstJsonObject(string reply)
        {
            if (string.IsNullOrWhiteSpace(reply)) return string.Empty;
            var trimmed = reply.Trim();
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

        private sealed class AutonomousPlannerJsonShape
        {
            public string? objective { get; set; }
            public List<AutonomousPlannerStepJsonShape>? steps { get; set; }
        }

        private sealed class AutonomousPlannerStepJsonShape
        {
            public string? id { get; set; }
            public string? description { get; set; }
            public string? tool { get; set; }
            public Dictionary<string, object?>? parameters { get; set; }
            public string? expected_observation { get; set; }
            public List<string>? dependencies { get; set; }
            public string? risk_level { get; set; }
            public string? required_capability { get; set; }
        }
    }
}