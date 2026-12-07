using System;
using System.Collections.Generic;

namespace Nova.Core
{
    /// <summary>
    /// Contract for Nova's memory. Deliberately narrow: the only way
    /// anything enters memory is through Remember, called explicitly by
    /// whatever module decided something is worth keeping. There is no
    /// method here that reaches out and pulls in data on its own — no
    /// filesystem scan, no device access, nothing autonomous. Swappable
    /// later for a different storage backend without anything that uses
    /// memory needing to change.
    /// </summary>
    public interface IMemoryStore
    {
        MemoryEntry Remember(MemoryCategory category, string content, IEnumerable<string>? tags = null, bool isSensitive = false);

        /// <summary>Corrects an existing entry's content in place (e.g. a date that changed).</summary>
        bool UpdateContent(Guid id, string newContent);

        /// <summary>Explicit, permanent removal — the only way something leaves memory.</summary>
        bool Forget(Guid id);

        IReadOnlyList<MemoryEntry> GetAll();

        IReadOnlyList<MemoryEntry> GetByCategory(MemoryCategory category);

        /// <summary>Case-insensitive search over content and tags, optionally scoped to one category.</summary>
        IReadOnlyList<MemoryEntry> Search(string query, MemoryCategory? category = null);
    }
}
