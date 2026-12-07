using System.Collections.Generic;

namespace Nova.Core
{
    /// <summary>
    /// The agent's view of memory. Not just "search for a keyword" —
    /// it ranks by relevance to the current objective, prefers
    /// recent + frequently-referenced memories, and surfaces
    /// project context. The planner consumes the output before
    /// generating a plan, so this directly shapes how the agent
    /// understands the user's situation.
    /// </summary>
    public interface IRelevantMemoryRetriever
    {
        IReadOnlyList<MemoryEntry> RetrieveRelevant(string query, int limit = 5);
    }
}
