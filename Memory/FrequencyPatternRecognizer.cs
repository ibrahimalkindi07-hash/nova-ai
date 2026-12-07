using System.Collections.Generic;
using System.Linq;
using Nova.Core;

namespace Nova.Memory
{
    /// <summary>
    /// A deliberately simple first pass at pattern recognition: counts
    /// how often the same tag or near-identical content recurs across
    /// stored memory and flags anything crossing a small threshold. This
    /// is the foundation the prompt asked for — acting on a pattern,
    /// weighting it, or letting it decay over time is future work, not
    /// implemented here. Lives entirely behind IPatternRecognizer so a
    /// smarter recognizer can replace it later without anything else
    /// changing. Only ever looks at what's already in memory — it has
    /// no access of its own to anything else.
    /// </summary>
    public class FrequencyPatternRecognizer : IPatternRecognizer
    {
        private const int TagRepetitionThreshold = 3;
        private const int ContentRepetitionThreshold = 2;

        public IReadOnlyList<LearnedPattern> RecognizePatterns(IReadOnlyList<MemoryEntry> entries)
        {
            var patterns = new List<LearnedPattern>();
            patterns.AddRange(RecognizeTagPatterns(entries));
            patterns.AddRange(RecognizeRepeatedContentPatterns(entries));
            return patterns;
        }

        private static IEnumerable<LearnedPattern> RecognizeTagPatterns(IReadOnlyList<MemoryEntry> entries)
        {
            var groups = entries
                .SelectMany(e => e.Tags.Select(tag => (Tag: tag.Trim().ToLowerInvariant(), Entry: e)))
                .Where(x => !string.IsNullOrEmpty(x.Tag))
                .GroupBy(x => (x.Entry.Category, x.Tag));

            foreach (var group in groups)
            {
                if (group.Count() < TagRepetitionThreshold)
                {
                    continue;
                }

                var related = group.Select(x => x.Entry).ToList();

                yield return new LearnedPattern
                {
                    Category = group.Key.Category,
                    Description = $"\"{group.Key.Tag}\" keeps coming up under {group.Key.Category} ({related.Count} times).",
                    Occurrences = related.Count,
                    FirstSeen = related.Min(e => e.CreatedAt),
                    LastSeen = related.Max(e => e.CreatedAt),
                    RelatedMemoryIds = related.Select(e => e.Id).ToList()
                };
            }
        }

        private static IEnumerable<LearnedPattern> RecognizeRepeatedContentPatterns(IReadOnlyList<MemoryEntry> entries)
        {
            var groups = entries.GroupBy(e => (e.Category, Normalized: e.Content.Trim().ToLowerInvariant()));

            foreach (var group in groups)
            {
                if (group.Count() < ContentRepetitionThreshold)
                {
                    continue;
                }

                var related = group.ToList();

                yield return new LearnedPattern
                {
                    Category = group.Key.Category,
                    Description = $"Mentioned {group.Key.Category} \"{related[0].Content}\" {related.Count} separate times.",
                    Occurrences = related.Count,
                    FirstSeen = related.Min(e => e.CreatedAt),
                    LastSeen = related.Max(e => e.CreatedAt),
                    RelatedMemoryIds = related.Select(e => e.Id).ToList()
                };
            }
        }
    }
}
