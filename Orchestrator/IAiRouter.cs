using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core;

namespace Nova.Orchestrator
{
    /// <summary>
    /// Intelligent AI router: given an <see cref="IntentAnalysis"/>, the
    /// current conversation history, and a fresh user input, picks the
    /// best <see cref="IAiModel"/> for the job, calls it, and returns
    /// the result. The user never has to say which model they want —
    /// that decision is always made here.
    ///
    /// Selection is capability-first: a request that needs Vision is
    /// never sent to a model that hasn't declared Vision, even if that
    /// model scores higher on every other axis. Capability match is a
    /// hard filter; quality, speed, cost, reliability, priority, and
    /// conversation context then break ties.
    ///
    /// If the picked model fails, the router applies a fallback policy
    /// (typically: try the next-best matching model). It also reports
    /// the model that handled the request so the caller can log / show
    /// it in diagnostics.
    /// </summary>
    public interface IAiRouter
    {
        /// <summary>
        /// Picks a model, invokes it, and returns the response. Never
        /// returns null — either a real model answered or the router
        /// returns a clear, user-friendly "no model is configured for
        /// this" message.
        /// </summary>
        Task<AiRouterResult> RouteAsync(
            IntentAnalysis analysis,
            string userInput,
            IReadOnlyList<ConversationTurn> history,
            CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// What <see cref="IAiRouter.RouteAsync"/> returns: the model's
    /// text reply plus a small record of how the router got there, so
    /// the orchestrator can log the decision and the diagnostics view
    /// can show it.
    /// </summary>
    public class AiRouterResult
    {
        public string Reply { get; }
        public string? ModelId { get; }
        public string? ProviderName { get; }
        public bool UsedFallback { get; }
        public string? FallbackReason { get; }

        public AiRouterResult(
            string reply,
            string? modelId = null,
            string? providerName = null,
            bool usedFallback = false,
            string? fallbackReason = null)
        {
            Reply = reply;
            ModelId = modelId;
            ProviderName = providerName;
            UsedFallback = usedFallback;
            FallbackReason = fallbackReason;
        }

        /// <summary>Reply that means "no model answered at all" — distinct from a real but empty response.</summary>
        public static AiRouterResult Unconfigured(string message) =>
            new AiRouterResult(message, modelId: null, providerName: null, usedFallback: true, fallbackReason: "no matching model");
    }
}
