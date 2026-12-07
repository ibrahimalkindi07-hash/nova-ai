using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nova.Configuration;
using Nova.Core;
using Nova.Utilities;

namespace Nova.Memory
{
    /// <summary>
    /// File-backed implementation of IMemoryStore. Persists to a single
    /// JSON file under PathConfig.DataFolder — local disk only, nothing
    /// here ever calls out to the network or touches anything outside
    /// that one file. Entries only ever enter memory through Remember;
    /// nothing in this class scans the filesystem, browser, other
    /// applications, or a phone to populate itself.
    /// </summary>
    public class MemoryStore : IMemoryStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private readonly object _lock = new object();
        private readonly string _filePath;
        private readonly List<MemoryEntry> _entries = new List<MemoryEntry>();
        private MemorySearchService? _searchService;

        public MemoryStore(PathConfig pathConfig)
        {
            var folder = pathConfig.DataFolder;
            if (!Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
            }

            _filePath = Path.Combine(folder, "memory.json");
            Load();
        }

        public void SetSearchService(MemorySearchService searchService)
        {
            _searchService = searchService;
            _searchService.RebuildIndex();
        }

        public MemoryEntry Remember(MemoryCategory category, string content, IEnumerable<string>? tags = null, bool isSensitive = false)
        {
            var entry = new MemoryEntry
            {
                Category = category,
                Content = content,
                Tags = tags?.ToList() ?? new List<string>(),
                IsSensitive = isSensitive
            };

            lock (_lock)
            {
                _entries.Add(entry);
                Save();
            }

            _searchService?.OnEntryAdded(entry);
            Logger.LogInfo($"Memory: remembered {category} entry ({entry.Id}).");
            return entry;
        }

        public bool UpdateContent(Guid id, string newContent)
        {
            MemoryEntry? updatedEntry = null;
            lock (_lock)
            {
                var index = _entries.FindIndex(e => e.Id == id);
                if (index < 0)
                {
                    return false;
                }

                var existing = _entries[index];
                updatedEntry = new MemoryEntry
                {
                    Id = existing.Id,
                    Category = existing.Category,
                    Content = newContent,
                    Tags = existing.Tags,
                    CreatedAt = existing.CreatedAt,
                    UpdatedAt = DateTime.Now,
                    IsSensitive = existing.IsSensitive
                };
                _entries[index] = updatedEntry;

                Save();
            }

            if (updatedEntry != null)
                _searchService?.OnEntryUpdated(updatedEntry);

            return true;
        }

        public bool Forget(Guid id)
        {
            lock (_lock)
            {
                var removed = _entries.RemoveAll(e => e.Id == id) > 0;
                if (removed)
                {
                    Save();
                    Logger.LogInfo($"Memory: forgot entry ({id}).");
                }

                if (removed)
                    _searchService?.OnEntryRemoved(id);

                return removed;
            }
        }

        public IReadOnlyList<MemoryEntry> GetAll()
        {
            lock (_lock)
            {
                return _entries.ToList();
            }
        }

        public IReadOnlyList<MemoryEntry> GetByCategory(MemoryCategory category)
        {
            lock (_lock)
            {
                return _entries.Where(e => e.Category == category).ToList();
            }
        }

        public IReadOnlyList<MemoryEntry> Search(string query, MemoryCategory? category = null)
        {
            if (_searchService != null)
            {
                var results = _searchService.Search(query);
                if (category != null)
                    results = results.Where(e => e.Category == category).ToList();
                return results;
            }

            if (string.IsNullOrWhiteSpace(query))
            {
                return Array.Empty<MemoryEntry>();
            }

            var normalized = query.Trim();

            lock (_lock)
            {
                return _entries
                    .Where(e => category == null || e.Category == category)
                    .Where(e =>
                        e.Content.Contains(normalized, StringComparison.OrdinalIgnoreCase) ||
                        e.Tags.Any(t => t.Contains(normalized, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
            }
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_filePath))
                {
                    return;
                }

                var json = File.ReadAllText(_filePath);
                var loaded = JsonSerializer.Deserialize<List<MemoryEntry>>(json, JsonOptions);
                if (loaded != null)
                {
                    _entries.AddRange(loaded);
                }
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Loading memory from disk");
            }
        }

        private void Save()
        {
            try
            {
                var json = JsonSerializer.Serialize(_entries, JsonOptions);
                File.WriteAllText(_filePath, json);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Saving memory to disk");
            }
        }
    }
}
