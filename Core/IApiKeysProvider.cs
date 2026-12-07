using System.Collections.Generic;

namespace Nova.Core
{
    /// <summary>
    /// The read-side view of the API-keys store. Providers depend on
    /// this interface (not on the store directly) so a future "fetch
    /// keys from a secret manager" implementation can drop in without
    /// the AI providers needing to change.
    /// </summary>
    public interface IApiKeysProvider
    {
        /// <summary>All currently usable keys for the given provider, in failover order.</summary>
        IReadOnlyList<ApiKeyEntry> GetKeys(ProviderKind kind);

        /// <summary>The first usable key for the given provider, or null if none are configured.</summary>
        ApiKeyEntry? GetPrimaryKey(ProviderKind kind);

        /// <summary>True when at least one key is configured for the given provider.</summary>
        bool HasKey(ProviderKind kind);
    }
}
