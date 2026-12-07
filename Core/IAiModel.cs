using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nova.Core
{
    /// <summary>
    /// A single, named AI model that Nova can route to. This is a richer
    /// abstraction than IAiProvider: it carries the metadata the AI
    /// router needs to pick the best model for the current request
    /// (capabilities, quality scores, priority) alongside the call into
    /// the underlying provider.
    ///
    /// A model is the unit of routing; a provider is the unit of API
    /// access. Several IAiModel instances can sit behind one provider
    /// (e.g. an OpenAI provider serving both gpt-4o-mini and gpt-4o
    /// through the same Chat Completions endpoint), and a single
    /// IAiModel can be served by exactly one provider. The
    /// IAiRouter picks a model; the model's <see cref="InvokeAsync"/>
    /// delegates to its provider's transport.
    ///
    /// Adding a new model is just a new IAiModel registration with
    /// <see cref="Orchestrator.ModelRegistry"/> — neither the router
    /// nor any other provider changes.
    /// </summary>
    public interface IAiModel
    {
        /// <summary>Stable, unique id (e.g. "openai/gpt-4o-mini", "anthropic/claude-3-5-sonnet").</summary>
        string Id { get; }

        /// <summary>Human-readable name shown in diagnostics / architecture view.</summary>
        string DisplayName { get; }

        /// <summary>Name of the provider that actually makes the network call for this model.</summary>
        string ProviderName { get; }

        /// <summary>What this model is good at. The router requires all flags here to match a request's needs.</summary>
        ModelCapability Capabilities { get; }

        /// <summary>How good this model is at each axis, used to pick between several models that all match the required capabilities.</summary>
        ModelQualityProfile Quality { get; }

        /// <summary>
        /// Higher = preferred when capabilities match. Used as a final
        /// tie-breaker by the router after the quality/capability scoring
        /// has already happened. A model the user explicitly marked as
        /// their favorite sits at the top; a default model sits at the
        /// bottom.
        /// </summary>
        int Priority { get; }

        /// <summary>
        /// Whether this model is currently considered usable. Defaults to
        /// true; flipped to false by the health tracker after repeated
        /// failures, and back to true after a recovery period. The setter
        /// is the hook the health tracker uses to mark a model
        /// unhealthy / restored; no other code should be writing to it
        /// in normal operation.
        /// </summary>
        bool IsAvailable { get; set; }

        /// <summary>
        /// Actually runs the model on the given input. The router calls
        /// this on the model it picked, not on the provider directly —
        /// the model knows its provider, so the indirection is invisible
        /// to anything outside the router.
        /// </summary>
        Task<string> InvokeAsync(
            string userInput,
            IReadOnlyList<ConversationTurn> history,
            CancellationToken cancellationToken = default);
    }
}
