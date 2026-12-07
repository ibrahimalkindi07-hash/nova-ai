using System;
using System.Collections.Generic;
using System.Linq;
using Nova.Utilities;

namespace Nova.CommandCenter
{
    /// <summary>
    /// Single-fire-and-forget event bus the rest of Nova
    /// publishes activity to. The bottom activity timeline
    /// subscribes and renders a rolling window of the most
    /// recent ~30 events.
    ///
    /// Design intent: cheap to call, no required subscriber,
    /// no allocations on the hot path beyond a single
    /// immutable record. Producers pass
    /// <see cref="Publish(string, string)"/> from anywhere;
    /// the bus does the rest.
    /// </summary>
    public static class NovaActivityBus
    {
        public sealed record ActivityEvent(DateTime Utc, string Source, string Message);

        private const int MaxEvents = 60;
        private static readonly LinkedList<ActivityEvent> _events = new();
        private static readonly object _lock = new();

        public static event EventHandler<ActivityEvent>? Published;

        public static void Publish(string source, string message)
        {
            var ev = new ActivityEvent(DateTime.UtcNow, source ?? "Nova", message ?? string.Empty);
            lock (_lock)
            {
                _events.AddFirst(ev);
                while (_events.Count > MaxEvents) _events.RemoveLast();
            }
            try { Published?.Invoke(null, ev); }
            catch (Exception ex) { Logger.LogWarning($"NovaActivityBus subscriber: {ex.Message}"); }
        }

        public static IReadOnlyList<ActivityEvent> Snapshot()
        {
            lock (_lock)
            {
                return _events.ToList();
            }
        }
    }
}
