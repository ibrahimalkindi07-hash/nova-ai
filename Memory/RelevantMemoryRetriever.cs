using System;
using System.Collections.Generic;
using System.Linq;
using Nova.Core;

namespace Nova.Memory
{
    /// <summary>
    /// Concrete <see cref="IRelevantMemoryRetriever"/>. Scores
    /// every <see cref="MemoryEntry"/> by:
    /// <list type="bullet">
    /// <item>keyword overlap with the query (case-insensitive),</item>
    /// <item>recency (newer entries get a small boost),</item>
    /// <item>project-context priority (a memory with the
    /// <see cref="MemoryCategory.Project"/> tag is preferred
    /// when the query mentions "project", "continue", "where I
    /// stopped", or the project's name).</item>
    /// </list>
    /// Returns the top <c>limit</c> entries. Deliberately simple
    /// and explainable — no embeddings, no model call.
    /// </summary>
    public class RelevantMemoryRetriever : IRelevantMemoryRetriever
    {
        private static readonly string[] ProjectSignals =
        {
            "project", "continue", "resume", "where i left", "where i stopped",
            "where we left", "where we stopped", "previous", "last time"
        };

        private readonly IMemoryStore _store;

        public RelevantMemoryRetriever(IMemoryStore store)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
        }

        public IReadOnlyList<MemoryEntry> RetrieveRelevant(string query, int limit = 5)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return Array.Empty<MemoryEntry>();
            }

            var all = _store.GetAll();
            if (all.Count == 0)
            {
                return Array.Empty<MemoryEntry>();
            }

            var queryTokens = Tokenize(query);
            var queryLower = query.ToLowerInvariant();
            var projectSignalled = ProjectSignals.Any(s => queryLower.Contains(s));

            var now = DateTime.Now;
            var scored = new List<(MemoryEntry Entry, double Score)>(all.Count);

            foreach (var entry in all)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Content)) continue;
                if (entry.IsSensitive) continue; // never surface sensitive items via retrieval

                var score = 0.0;

                // Token overlap on content + tags.
                var contentTokens = Tokenize(entry.Content);
                var tagTokens = entry.Tags?.SelectMany(Tokenize) ?? Enumerable.Empty<string>();
                var intersection = queryTokens.Intersect(contentTokens.Concat(tagTokens), StringComparer.OrdinalIgnoreCase).Count();
                score += intersection * 2.0;

                // Tag match counts more — these are deliberate, hand-curated hints.
                if (entry.Tags != null)
                {
                    foreach (var tag in entry.Tags)
                    {
                        if (string.IsNullOrWhiteSpace(tag)) continue;
                        if (queryLower.Contains(tag.ToLowerInvariant()))
                        {
                            score += 3.0;
                        }
                    }
                }

                // Recency: full points for the last hour, decays to 0 over a year.
                var ageHours = Math.Max(0.0, (now - entry.CreatedAt).TotalHours);
                var recency = Math.Max(0.0, 1.0 - (ageHours / (365.0 * 24.0)));
                score += recency * 0.5;

                // Project context: if the query signals "continue my
                // project", prefer Project-category entries.
                if (projectSignalled && entry.Category == MemoryCategory.Project)
                {
                    score += 5.0;
                }
                if (entry.Category == MemoryCategory.Preference ||
                    entry.Category == MemoryCategory.ConversationContext)
                {
                    score += 1.0; // these are usually useful for planning
                }

                // Light boost for repeated references (heuristic on tag count).
                score += Math.Min(2.0, (entry.Tags?.Count ?? 0) * 0.3);

                if (score > 0)
                {
                    scored.Add((entry, score));
                }
            }

            return scored
                .OrderByDescending(x => x.Score)
                .ThenByDescending(x => x.Entry.CreatedAt)
                .Take(Math.Max(1, limit))
                .Select(x => x.Entry)
                .ToList();
        }

        private static IEnumerable<string> Tokenize(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();
            var separators = new[] { ' ', '\t', '\r', '\n', '.', ',', ';', ':', '!', '?', '(', ')', '[', ']', '{', '}', '"', '\'' };
            return text.Split(separators, StringSplitOptions.RemoveEmptyEntries)
                       .Where(t => t.Length >= 2)
                       .Select(t => t.ToLowerInvariant());
        }
    }
}
