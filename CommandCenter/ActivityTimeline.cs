using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Nova.Utilities;

namespace Nova.CommandCenter
{
    /// <summary>
    /// Horizontal bottom-of-screen activity timeline. Subscribes
    /// to <see cref="NovaActivityBus.Published"/> and renders
    /// the most recent events as compact left-to-right tiles
    /// (time, source, message). Older events scroll off the left.
    /// </summary>
    public sealed class ActivityTimeline : FrameworkElement
    {
        private readonly List<NovaActivityBus.ActivityEvent> _events = new();
        private readonly object _lock = new();

        private static readonly Brush CardBg = Freeze(new SolidColorBrush(Color.FromRgb(0x0E, 0x14, 0x1C)));
        private static readonly Brush CardBorder = Freeze(new SolidColorBrush(Color.FromArgb(0x66, 0x4D, 0xD0, 0xE1)));
        private static readonly Brush TextPrimary = Freeze(new SolidColorBrush(Color.FromRgb(0xE0, 0xF7, 0xFA)));
        private static readonly Brush TextMuted = Freeze(new SolidColorBrush(Color.FromRgb(0x9C, 0xA8, 0xB4)));
        private static readonly Brush TextDim = Freeze(new SolidColorBrush(Color.FromArgb(0x80, 0x60, 0x6C, 0x78)));
        private static readonly Brush Accent = Freeze(new SolidColorBrush(Color.FromRgb(0x4D, 0xD0, 0xE1)));
        private static readonly Brush Sep = Freeze(new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)));
        private static readonly Brush NovaCoreBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xC0, 0x4D, 0xD0, 0xE1)));
        private static readonly Brush RouterBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xC0, 0x80, 0xE0, 0xFA)));
        private static readonly Brush NetworkBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xC0, 0x80, 0xE0, 0xFA)));
        private static readonly Brush SystemBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xC0, 0x9C, 0xD8, 0xE3)));

        private static T Freeze<T>(T b) where T : Freezable { b.Freeze(); return b; }
        private static readonly Typeface Tf = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        public ActivityTimeline()
        {
            IsHitTestVisible = false;
            NovaActivityBus.Published += OnPublished;
        }

        public void Detach() => NovaActivityBus.Published -= OnPublished;

        private void OnPublished(object? sender, NovaActivityBus.ActivityEvent e)
        {
            lock (_lock)
            {
                _events.Add(e);
                if (_events.Count > 50) _events.RemoveAt(0);
            }
            DispatcherUpdate(() => InvalidateVisual());
        }

        private void DispatcherUpdate(Action a)
        {
            var app = Application.Current;
            if (app?.Dispatcher == null || app.Dispatcher.CheckAccess()) a();
            else app.Dispatcher.BeginInvoke(a);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            dc.DrawRoundedRectangle(CardBg, new Pen(CardBorder, 1.0), new Rect(0, 0, w, h), 10, 10);

            // Header (small, top-left)
            var header = new FormattedText("NOVA ACTIVITY", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, TextMuted, 1.0);
            dc.DrawText(header, new Point(12, 8));
            // window controls (decorative ⋯ ✕)
            var dots = new FormattedText("⋯", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 12, TextDim, 1.0);
            dc.DrawText(dots, new Point(w - 60, 7));
            var close = new FormattedText("✕", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 11, TextDim, 1.0);
            dc.DrawText(close, new Point(w - 30, 8));

            // Event tiles — fit as many as we can in the remaining space.
            double y = 32;
            double tileH = h - y - 12;
            double maxTileW = 220;
            double x = 12;
            List<NovaActivityBus.ActivityEvent> snapshot;
            lock (_lock) snapshot = _events.ToList();
            // Newest first, render right-to-left so newest is on the right.
            for (int i = snapshot.Count - 1; i >= 0; i--)
            {
                if (x + maxTileW > w - 12) break;
                DrawEventTile(dc, new Rect(x, y, maxTileW, tileH), snapshot[i]);
                x += maxTileW + 8;
            }
            if (snapshot.Count == 0)
            {
                var ft = new FormattedText("Waiting for activity…", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, TextMuted, 1.0);
                dc.DrawText(ft, new Point(12, y + 4));
            }
        }

        private void DrawEventTile(DrawingContext dc, Rect r, NovaActivityBus.ActivityEvent ev)
        {
            // Tile background
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x40, 0x14, 0x1B, 0x22)), new Pen(Sep, 0.5), r, 6, 6);
            // Source label
            var srcBrush = SourceBrush(ev.Source);
            var srcFt = new FormattedText(ev.Source, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 9, srcBrush, 1.0);
            dc.DrawText(srcFt, new Point(r.X + 8, r.Y + 6));
            // Time
            var timeFt = new FormattedText(ev.Utc.ToLocalTime().ToString("HH:mm:ss"), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 9, TextDim, 1.0);
            dc.DrawText(timeFt, new Point(r.Right - timeFt.Width - 8, r.Y + 6));
            // Message
            var msgFt = new FormattedText(Trim(ev.Message, 38), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, TextPrimary, 1.0);
            dc.DrawText(msgFt, new Point(r.X + 8, r.Y + 24));
        }

        private static Brush SourceBrush(string source) => source switch
        {
            "NOVA CORE" => NovaCoreBrush,
            "ROUTER" => RouterBrush,
            "AI NETWORK" => NetworkBrush,
            "SYSTEM" => SystemBrush,
            _ => TextMuted,
        };

        private static string Trim(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        }
    }
}
