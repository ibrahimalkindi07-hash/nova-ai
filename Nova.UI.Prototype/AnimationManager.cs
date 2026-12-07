using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace Nova.UI
{
    /// <summary>
    /// Central animation loop for Nova's UI.
    /// Future animations (the orb, widgets, etc.) register a callback here
    /// instead of each creating its own timer. Everything stays synced to
    /// the same render frame, and new animations can be added independently
    /// without touching existing ones. The callback receives the elapsed
    /// time since the previous frame, so motion stays smooth regardless
    /// of frame rate.
    /// </summary>
    public static class AnimationManager
    {
        private static readonly List<Action<TimeSpan>> _subscribers = new List<Action<TimeSpan>>();
        private static bool _isRunning;
        private static TimeSpan _lastRenderingTime;

        public static void Register(Action<TimeSpan> onFrame)
        {
            _subscribers.Add(onFrame);
            EnsureRunning();
        }

        public static void Unregister(Action<TimeSpan> onFrame)
        {
            _subscribers.Remove(onFrame);
        }

        private static void EnsureRunning()
        {
            if (_isRunning)
            {
                return;
            }

            _isRunning = true;
            CompositionTarget.Rendering += OnRendering;
        }

        private static void OnRendering(object? sender, EventArgs e)
        {
            var currentTime = ((RenderingEventArgs)e).RenderingTime;

            var delta = _lastRenderingTime == TimeSpan.Zero
                ? TimeSpan.Zero
                : currentTime - _lastRenderingTime;

            _lastRenderingTime = currentTime;

            foreach (var subscriber in _subscribers.ToArray())
            {
                subscriber(delta);
            }
        }
    }
}
