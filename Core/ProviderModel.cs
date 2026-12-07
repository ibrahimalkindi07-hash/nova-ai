using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nova.Core
{
    /// <summary>
    /// Default <see cref="IAiModel"/> implementation that adapts an
    /// existing <see cref="IAiProvider"/> to the new routing model. Each
    /// model entry describes one of the models a provider can serve
    /// (its capabilities, quality profile, priority) and delegates the
    /// actual network call to the provider when the router picks it.
    ///
    /// This is what lets the four pre-existing providers (OpenAI Coding,
    /// Anthropic Reasoning, Gemini Conversation, OpenAI Image) participate
    /// in the new intelligent router without being rewritten — the
    /// provider still owns the transport, the model entry owns the
    /// metadata the router needs to choose between them.
    /// </summary>
    public class ProviderModel : IAiModel
    {
        private readonly IAiProvider _provider;

        public string Id { get; }
        public string DisplayName { get; }
        public string ProviderName => _provider.Name;
        public ModelCapability Capabilities { get; }
        public ModelQualityProfile Quality { get; }
        public int Priority { get; }

        /// <summary>
        /// Availability flag, separately from <see cref="IAiProvider"/>
        /// because the router's health tracker is per-model, not per-
        /// provider — one specific model can be marked unhealthy while
        /// the rest of the same provider's lineup stays live.
        /// </summary>
        public bool IsAvailable { get; set; } = true;

        public ProviderModel(
            string id,
            string displayName,
            IAiProvider provider,
            ModelCapability capabilities,
            ModelQualityProfile? quality = null,
            int priority = 0)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("Model id cannot be empty.", nameof(id));
            }
            if (provider == null)
            {
                throw new ArgumentNullException(nameof(provider));
            }
            if (capabilities == ModelCapability.None)
            {
                throw new ArgumentException(
                    "A model must declare at least one capability so the router can match it to requests.",
                    nameof(capabilities));
            }

            Id = id;
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? id : displayName;
            _provider = provider;
            Capabilities = capabilities;
            Quality = quality ?? new ModelQualityProfile();
            Priority = priority;
        }

        public Task<string> InvokeAsync(
            string userInput,
            IReadOnlyList<ConversationTurn> history,
            CancellationToken cancellationToken = default)
        {
            // IAiProvider doesn't accept a CancellationToken today; the
            // token is honored at the router level (by selecting a
            // different model if the original was cancelled) and via the
            // surrounding HttpClient timeout. Keeping this in the
            // signature makes the IAiModel contract future-proof without
            // forcing an immediate break of the existing providers.
            return _provider.GetResponseAsync(userInput ?? string.Empty, history ?? Array.Empty<ConversationTurn>());
        }
    }
}
