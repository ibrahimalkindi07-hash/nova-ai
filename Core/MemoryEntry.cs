using System;
using System.Collections.Generic;

namespace Nova.Core
{
    /// <summary>
    /// A single remembered fact. Memory only ever contains what was
    /// explicitly handed to it through IMemoryStore.Remember, called by
    /// something acting on the user's actual words — nothing populates
    /// this by scanning files, disk, other applications, or a phone.
    /// That boundary is what keeps memory from becoming uncontrolled
    /// access to private data.
    /// </summary>
    public class MemoryEntry
    {
        public Guid Id { get; init; } = Guid.NewGuid();
        public MemoryCategory Category { get; init; }
        public string Content { get; init; } = string.Empty;
        public List<string> Tags { get; init; } = new List<string>();
        public DateTime CreatedAt { get; init; } = DateTime.Now;
        public DateTime UpdatedAt { get; set; } = DateTime.Now;

        /// <summary>
        /// Marks an entry as sensitive so a future retrieval step (e.g.
        /// handing context to a cloud AI provider) can choose to exclude
        /// it rather than surfacing it by default. Nothing currently
        /// reads this flag — it exists so callers have a place to record
        /// the distinction as soon as they need to.
        /// </summary>
        public bool IsSensitive { get; init; }
    }
}
