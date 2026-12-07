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
    /// Foundation for Nova's learning system: re-scans memory with an
    /// IPatternRecognizer on request and keeps the resulting
    /// LearnedPatterns, persisted alongside memory itself. Nothing calls
    /// Refresh automatically yet and nothing acts on a pattern once
    /// found — this only recognizes and records them so a future module
    /// has something to build proactive behavior on. Reads exclusively
    /// through IMemoryStore, so it only ever sees what was explicitly
    /// remembered.
    /// </summary>
    public class LearningEngine
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private readonly object _lock = new object();
        private readonly IMemoryStore _memoryStore;
        private readonly IPatternRecognizer _recognizer;
        private readonly string _filePath;
        private List<LearnedPattern> _patterns = new List<LearnedPattern>();

        public LearningEngine(IMemoryStore memoryStore, IPatternRecognizer recognizer, PathConfig pathConfig)
        {
            _memoryStore = memoryStore;
            _recognizer = recognizer;

            var folder = pathConfig.DataFolder;
            if (!Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
            }

            _filePath = Path.Combine(folder, "patterns.json");
            Load();
        }

        public IReadOnlyList<LearnedPattern> Patterns
        {
            get
            {
                lock (_lock)
                {
                    return _patterns.ToList();
                }
            }
        }

        /// <summary>Re-runs pattern recognition over everything currently in memory.</summary>
        public IReadOnlyList<LearnedPattern> Refresh()
        {
            try
            {
                var entries = _memoryStore.GetAll();
                var found = _recognizer.RecognizePatterns(entries);

                lock (_lock)
                {
                    _patterns = found.ToList();
                    Save();
                }

                Logger.LogInfo($"Learning engine found {found.Count} pattern(s) across {entries.Count} memory entries.");
                return found;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Running pattern recognition");
                return Array.Empty<LearnedPattern>();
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
                var loaded = JsonSerializer.Deserialize<List<LearnedPattern>>(json, JsonOptions);
                if (loaded != null)
                {
                    _patterns = loaded;
                }
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Loading learned patterns from disk");
            }
        }

        private void Save()
        {
            try
            {
                var json = JsonSerializer.Serialize(_patterns, JsonOptions);
                File.WriteAllText(_filePath, json);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Saving learned patterns to disk");
            }
        }
    }
}
