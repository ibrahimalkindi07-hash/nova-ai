using System.Collections.Generic;
using System.Linq;
using Nova.Core;

namespace Nova.Orchestrator
{
    /// <summary>
    /// Holds every registered IAiProvider and looks one up by
    /// IntentCategory. The Orchestrator never needs to know which
    /// concrete providers exist — only this registry does — which is
    /// what makes adding or removing an AI provider a one-line change
    /// instead of touching routing logic.
    /// </summary>
    public class AiProviderRegistry
    {
        private readonly List<IAiProvider> _providers = new List<IAiProvider>();

        public IReadOnlyList<IAiProvider> RegisteredProviders => _providers;

        public void Register(IAiProvider provider)
        {
            _providers.Add(provider);
        }

        public void Unregister(IAiProvider provider)
        {
            _providers.Remove(provider);
        }

        /// <summary>Returns the first registered provider for the given
        /// category, or null if none is registered.</summary>
        public IAiProvider? GetProvider(IntentCategory category)
        {
            return _providers.FirstOrDefault(p => p.Category == category);
        }
    }
}
