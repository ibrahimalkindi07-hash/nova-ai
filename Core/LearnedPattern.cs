using System;
using System.Collections.Generic;

namespace Nova.Core
{
    /// <summary>
    /// Something the learning system noticed recurring across memory —
    /// e.g. the same routine or preference coming up repeatedly. This is
    /// the foundation for future proactive behavior; nothing currently
    /// acts on a LearnedPattern automatically, and nothing here reaches
    /// beyond what's already in memory (which itself only holds what was
    /// explicitly remembered).
    /// </summary>
    public class LearnedPattern
    {
        public Guid Id { get; init; } = Guid.NewGuid();
        public MemoryCategory Category { get; init; }
        public string Description { get; init; } = string.Empty;
        public int Occurrences { get; init; }
        public DateTime FirstSeen { get; init; }
        public DateTime LastSeen { get; init; }
        public List<Guid> RelatedMemoryIds { get; init; } = new List<Guid>();
    }
}
