using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent.Tools
{
    /// <summary>
    /// A single calendar event.
    /// </summary>
    public class CalendarEvent
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Title { get; set; } = string.Empty;
        public DateTime StartUtc { get; set; }
        public DateTime EndUtc { get; set; }
        public string? Location { get; set; }
        public string? Notes { get; set; }
    }

    /// <summary>
    /// File-backed calendar store, persisted to
    /// <c>Data/calendar.json</c>. Deliberately local-only and
    /// offline — no Google / Outlook OAuth needed for a working
    /// calendar. The agent can read / add / remove events through
    /// the calendar tools.
    /// </summary>
    public class CalendarStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private readonly object _lock = new();
        private readonly string _filePath;
        private List<CalendarEvent> _events = new();

        public CalendarStore(string dataFolder)
        {
            if (string.IsNullOrWhiteSpace(dataFolder)) throw new ArgumentException("Data folder is empty.", nameof(dataFolder));
            if (!Directory.Exists(dataFolder)) Directory.CreateDirectory(dataFolder);
            _filePath = Path.Combine(dataFolder, "calendar.json");
            Load();
        }

        public IReadOnlyList<CalendarEvent> All
        {
            get { lock (_lock) return _events.OrderBy(e => e.StartUtc).ToList(); }
        }

        public IReadOnlyList<CalendarEvent> Upcoming(int max = 10)
        {
            var now = DateTime.UtcNow;
            lock (_lock) return _events.Where(e => e.EndUtc >= now).OrderBy(e => e.StartUtc).Take(max).ToList();
        }

        public IReadOnlyList<CalendarEvent> ForDay(DateTime dayLocal)
        {
            var start = dayLocal.Date;
            var end = start.AddDays(1);
            lock (_lock) return _events.Where(e => e.StartUtc.ToLocalTime() >= start && e.StartUtc.ToLocalTime() < end).OrderBy(e => e.StartUtc).ToList();
        }

        public CalendarEvent Add(CalendarEvent ev)
        {
            if (ev == null) throw new ArgumentNullException(nameof(ev));
            if (string.IsNullOrWhiteSpace(ev.Title)) throw new ArgumentException("Event title is required.", nameof(ev));
            if (ev.EndUtc < ev.StartUtc) throw new ArgumentException("End time must be after start time.", nameof(ev));
            lock (_lock) { _events.Add(ev); Persist(); }
            return ev;
        }

        public bool Remove(Guid id)
        {
            lock (_lock)
            {
                var removed = _events.RemoveAll(e => e.Id == id);
                if (removed > 0) Persist();
                return removed > 0;
            }
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_filePath)) return;
                var json = File.ReadAllText(_filePath);
                var loaded = JsonSerializer.Deserialize<List<CalendarEvent>>(json, JsonOptions);
                if (loaded != null) _events = loaded;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Loading calendar");
                _events = new();
            }
        }

        private void Persist()
        {
            try
            {
                var json = JsonSerializer.Serialize(_events, JsonOptions);
                File.WriteAllText(_filePath, json);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Saving calendar");
            }
        }
    }
}
