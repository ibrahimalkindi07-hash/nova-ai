using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nova.Core
{
    /// <summary>
    /// Contract for a pluggable AI backend. Each provider declares which
    /// single <see cref="IntentCategory"/> it handles, so the Orchestrator
    /// can route a request to it automatically without ever asking the
    /// user which AI to use. A new provider plugs in just by
    /// implementing this and being registered with
    /// <see cref="Orchestrator.AiProviderRegistry"/> — nothing in the
    /// Orchestrator or any other provider needs to change, and removing
    /// a provider is just as simple.
    ///
    /// The optional <see cref="GetAvailableModels"/> is for the new
    /// intelligent AI router: a provider can declare the specific
    /// models it serves and their capabilities/quality, so the router
    /// can pick the best one for a given request rather than always
    /// using the same one. Providers that don't override it stay on
    /// the legacy "first match for category" routing — backwards-
    /// compatible, so this is purely additive.
    /// </summary>
    public interface IAiProvider
    {
        string Name { get; }

        IntentCategory Category { get; }

        Task<string> GetResponseAsync(string userInput, IReadOnlyList<ConversationTurn> history);

        /// <summary>
        /// The list of <see cref="IAiModel"/> instances this provider
        /// can serve, each with the metadata the AI router needs to
        /// decide when to use it. Default: empty (legacy behavior —
        /// the provider itself is used directly with no intelligent
        /// selection). Override to participate in the new routing.
        /// </summary>
        IReadOnlyList<IAiModel> GetAvailableModels() => System.Array.Empty<IAiModel>();
    }
}
