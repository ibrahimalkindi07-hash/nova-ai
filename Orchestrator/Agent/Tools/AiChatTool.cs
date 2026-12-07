using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Core.Agent;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent.Tools
{
    /// <summary>
    /// Routes a single chat message through the existing
    /// <see cref="IAiRouter"/>, so the agent can answer with a
    /// real AI model. The agent's planner uses this for any
    /// objective whose reply is "I need to think and reply in
    /// natural language" (e.g. "explain this to me", "what is
    /// X?"). For anything tool-driven the planner picks the
    /// matching tool directly.
    ///
    /// History is read live through the supplied
    /// <see cref="Func{TResult}"/> so the AI sees whatever
    /// conversation has happened *up to this turn*, not the
    /// snapshot from when Nova started.
    /// </summary>
    public sealed class AiChatTool : AgentToolBase
    {
        private readonly IAiRouter _router;
        private readonly Func<IReadOnlyList<ConversationTurn>> _historyProvider;

        public AiChatTool(IAiRouter router, Func<IReadOnlyList<ConversationTurn>> historyProvider)
            : base("ai_chat", "Get a natural-language response from the best available AI model. Parameter: prompt (string).", ToolCategory.General, timeoutMs: 60_000)
        {
            _router = router;
            _historyProvider = historyProvider;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var prompt = p.GetString("prompt");
            if (string.IsNullOrWhiteSpace(prompt)) return ToolResult.Failure("Missing 'prompt'.");

            var analysis = new IntentAnalysis(
                IntentCategory.Conversation,
                ModelCapability.Conversation | ModelCapability.GeneralKnowledge,
                confidence: 0.8,
                notes: "agent chat fallback");

            try
            {
                var history = _historyProvider?.Invoke() ?? (IReadOnlyList<ConversationTurn>)Array.Empty<ConversationTurn>();
                var result = await _router.RouteAsync(analysis, prompt, history, ct);
                return !string.IsNullOrWhiteSpace(result.Reply)
                    ? ToolResult.Ok(result.Reply)
                    : ToolResult.Failure(result.FallbackReason ?? "AI returned no reply.");
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "ai_chat tool");
                return ToolResult.Failure(ex.Message);
            }
        }
    }
}
