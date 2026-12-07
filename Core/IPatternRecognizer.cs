using System.Collections.Generic;

namespace Nova.Core
{
    /// <summary>
    /// Contract for inspecting stored memory and surfacing recurring
    /// patterns. Swappable so the recognition strategy (simple frequency
    /// counting today, something smarter later) can change without
    /// touching whatever calls it.
    /// </summary>
    public interface IPatternRecognizer
    {
        IReadOnlyList<LearnedPattern> RecognizePatterns(IReadOnlyList<MemoryEntry> entries);
    }
}
