using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Nova.Core;
using Nova.Utilities;

namespace Nova.Memory
{
    public sealed class MemoryIndexer
    {
        private readonly ConcurrentDictionary<string, HashSet<Guid>> _invertedIndex = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<Guid, HashSet<string>> _entryTokens = new();
        private readonly object _rebuildLock = new();
        private bool _isDirty = false;

        public void AddOrUpdate(MemoryEntry entry)
        {
            var tokens = Tokenize(entry.Content).Concat(entry.Tags ?? Enumerable.Empty<string>()).Distinct().ToHashSet();

            _entryTokens.AddOrUpdate(entry.Id, tokens, (_, _) => tokens);

            foreach (var token in tokens)
            {
                _invertedIndex.AddOrUpdate(token,
                    _ => new HashSet<Guid> { entry.Id },
                    (_, existing) => { existing.Add(entry.Id); return existing; });
            }

            _isDirty = true;
        }

        public void Remove(Guid id)
        {
            if (_entryTokens.TryRemove(id, out var tokens))
            {
                foreach (var token in tokens)
                {
                    if (_invertedIndex.TryGetValue(token, out var set))
                    {
                        set.Remove(id);
                        if (set.Count == 0)
                            _invertedIndex.TryRemove(token, out _);
                    }
                }
            }
            _isDirty = true;
        }

        public IReadOnlyList<Guid> Search(string query, int limit = 50)
        {
            if (string.IsNullOrWhiteSpace(query))
                return Array.Empty<Guid>();

            var queryTokens = Tokenize(query).ToList();
            if (queryTokens.Count == 0)
                return Array.Empty<Guid>();

            var candidateCounts = new Dictionary<Guid, int>();

            foreach (var token in queryTokens)
            {
                if (_invertedIndex.TryGetValue(token, out var ids))
                {
                    foreach (var id in ids)
                    {
                        candidateCounts[id] = candidateCounts.GetValueOrDefault(id, 0) + 1;
                    }
                }
            }

            return candidateCounts
                .OrderByDescending(kv => kv.Value)
                .ThenBy(kv => kv.Key)
                .Take(limit)
                .Select(kv => kv.Key)
                .ToList();
        }

        public void Rebuild(IEnumerable<MemoryEntry> entries)
        {
            lock (_rebuildLock)
            {
                _invertedIndex.Clear();
                _entryTokens.Clear();

                foreach (var entry in entries)
                {
                    var tokens = Tokenize(entry.Content).Concat(entry.Tags ?? Enumerable.Empty<string>()).Distinct().ToHashSet();
                    _entryTokens[entry.Id] = tokens;

                    foreach (var token in tokens)
                    {
                        _invertedIndex.AddOrUpdate(token,
                            _ => new HashSet<Guid> { entry.Id },
                            (_, existing) => { existing.Add(entry.Id); return existing; });
                    }
                }

                _isDirty = false;
            }
        }

        public bool IsDirty => _isDirty;

        private static IEnumerable<string> Tokenize(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                yield break;

            var separators = new[] { ' ', '\t', '\r', '\n', '.', ',', ';', ':', '!', '?', '(', ')', '[', ']', '{', '}', '"', '\'', '/', '\\', '-', '_', '=' };
            foreach (var token in text.Split(separators, StringSplitOptions.RemoveEmptyEntries))
            {
                var cleaned = token.ToLowerInvariant().Trim();
                if (cleaned.Length >= 2 && cleaned.Length <= 50)
                    yield return cleaned;
            }
        }
    }

    public sealed class MemorySearchService
    {
        private readonly IMemoryStore _store;
        private readonly IRelevantMemoryRetriever _retriever;
        private readonly MemoryIndexer _indexer;
        private readonly Timer _rebuildTimer;
        private static readonly TimeSpan RebuildInterval = TimeSpan.FromMinutes(5);

        public MemorySearchService(IMemoryStore store, IRelevantMemoryRetriever retriever)
        {
            _store = store;
            _retriever = retriever;
            _indexer = new MemoryIndexer();

            _rebuildTimer = new Timer(_ => RebuildIndex(), null, TimeSpan.FromSeconds(10), RebuildInterval);
        }

        public IReadOnlyList<MemoryEntry> Search(string query, int limit = 20)
        {
            var ids = _indexer.Search(query, limit);
            var all = _store.GetAll();
            var dict = all.ToDictionary(e => e.Id);
            return ids.Select(id => dict.GetValueOrDefault(id)).Where(e => e != null).Cast<MemoryEntry>().ToList();
        }

        public IReadOnlyList<MemoryEntry> SearchRelevant(string query, int limit = 10)
        {
            return _retriever.RetrieveRelevant(query, limit);
        }

        public IReadOnlyList<MemoryEntry> HybridSearch(string query, int limit = 10)
        {
            var indexResults = _indexer.Search(query, limit * 2);
            var relevantResults = _retriever.RetrieveRelevant(query, limit);

            var combined = new Dictionary<Guid, (MemoryEntry Entry, double Score)>();

            for (int i = 0; i < indexResults.Count; i++)
            {
                var id = indexResults[i];
                var entry = _store.GetAll().FirstOrDefault(e => e.Id == id);
                if (entry != null)
                    combined[entry.Id] = (entry, 1.0 - (i * 0.05));
            }

            for (int i = 0; i < relevantResults.Count; i++)
            {
                var entry = relevantResults[i];
                var score = 1.0 - (i * 0.1);
                if (combined.TryGetValue(entry.Id, out var existing))
                {
                    combined[entry.Id] = (entry, Math.Max(existing.Score, score));
                }
                else
                {
                    combined[entry.Id] = (entry, score);
                }
            }

            return combined.Values
                .OrderByDescending(v => v.Score)
                .Take(limit)
                .Select(v => v.Entry)
                .ToList();
        }

        public void RebuildIndex()
        {
            var all = _store.GetAll();
            _indexer.Rebuild(all);
            Logger.LogInfo($"Memory index rebuilt: {_indexer.Search("", 1).Count} unique tokens indexed");
        }

        public void OnEntryAdded(MemoryEntry entry) => _indexer.AddOrUpdate(entry);
        public void OnEntryUpdated(MemoryEntry entry) => _indexer.AddOrUpdate(entry);
        public void OnEntryRemoved(Guid id) => _indexer.Remove(id);
    }
}