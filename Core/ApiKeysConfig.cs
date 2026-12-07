using System.Collections.Generic;
using System.Linq;

namespace Nova.Core
{
    /// <summary>
    /// The full set of API keys Nova has been configured with, grouped
    /// by <see cref="ProviderKind"/>. Persisted as
    /// <c>Data/api_keys.json</c> by <see cref="Data.ApiKeysStore"/>
    /// and consulted at runtime by the AI / voice providers.
    ///
    /// Deliberately separate from <see cref="Configuration.ModelConfig"/>:
    /// model names are code-level config (checked into source), keys
    /// are user-level secrets (kept out of source and out of any
    /// future source control).
    /// </summary>
    public class ApiKeysConfig
    {
        /// <summary>
        /// Per-provider list of keys. The order in the list is the
        /// failover order — providers try the first usable key, then
        /// the second, and so on. A provider with no usable keys is
        /// reported as Unavailable in the startup diagnostics and
        /// skipped by the AI router.
        /// </summary>
        public Dictionary<ProviderKind, List<ApiKeyEntry>> Providers { get; set; }
            = new Dictionary<ProviderKind, List<ApiKeyEntry>>();

        public IReadOnlyList<ApiKeyEntry> For(ProviderKind kind)
        {
            return Providers.TryGetValue(kind, out var list)
                ? list.Where(e => e.IsUsable).ToList()
                : (IReadOnlyList<ApiKeyEntry>)System.Array.Empty<ApiKeyEntry>();
        }

        /// <summary>First usable key for the provider, or null if none.</summary>
        public ApiKeyEntry? Primary(ProviderKind kind)
        {
            var list = For(kind);
            return list.Count == 0 ? null : list[0];
        }

        public void Set(ProviderKind kind, IEnumerable<ApiKeyEntry> entries)
        {
            Providers[kind] = entries.Where(e => e.IsUsable).ToList();
        }

        public bool HasAnyUsableKey =>
            Providers.Values.Any(list => list.Any(e => e.IsUsable));
    }
}
