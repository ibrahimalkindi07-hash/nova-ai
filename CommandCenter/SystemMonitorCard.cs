using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Nova.Utilities;

namespace Nova.CommandCenter
{
    /// <summary>
    /// Left-side System Monitor panel. Professional monitoring-dashboard
    /// style: each row shows a label, the current value, and a
    /// continuous line graph of the last ~40 samples. All values come
    /// from <see cref="SystemMonitorService"/> — no fake data, no
    /// hard-coded gauges.
    /// </summary>
    public sealed class SystemMonitorCard : FrameworkElement
    {
        private readonly SystemMonitorService? _service;
        private readonly DispatcherTimer _timer;
        private readonly Typeface _typefaceHeader = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private readonly Typeface _typefaceValue = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private readonly Typeface _typefaceLabel = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private WidgetMenu? _menu;

        // Vibe: widgets blend into the dark environment.
        // Background is translucent near-black so the grid shows
        // through subtly. Border is an extremely faint cool gray
        // (NOT gold) — the gold accent only shows up in the
        // active data lines and the section header divider.
        private static readonly Brush CardBg = Freeze(new SolidColorBrush(Color.FromArgb(0xB0, 0x0A, 0x0C, 0x10)));
        private static readonly Brush CardBorder = Freeze(new SolidColorBrush(Color.FromArgb(0x40, 0x4A, 0x50, 0x58)));
        private static readonly Brush CardTopHighlight = Freeze(new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)));
        private static readonly Brush Separator = Freeze(new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xBF, 0x3B)));
        private static readonly Brush HeaderText = Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0xE0, 0xF7, 0xFA)));
        private static readonly Brush SubtleText = Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0x9C, 0xA8, 0xB4)));
        private static readonly Brush DimText = Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0x60, 0x6C, 0x78)));
        private static readonly Brush ValueText = Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0xE0, 0xF7, 0xFA)));
        private static readonly Brush AccentGold = Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xBF, 0x3B)));
        private static readonly Brush LineFill = Freeze(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xBF, 0x3B)));
        private static readonly Brush LineStroke = Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xBF, 0x3B)));
        private static readonly Brush GraphTrack = Freeze(new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)));
        private static readonly Brush GraphGrid = Freeze(new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xBF, 0x3B)));
        private static readonly Brush BarTrack = Freeze(new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)));

        private static T Freeze<T>(T b) where T : Freezable { b.Freeze(); return b; }

        public SystemMonitorCard()
            : this(null, selfStart: true)
        {
        }

        public SystemMonitorCard(SystemMonitorService? service)
            : this(service, selfStart: false)
        {
        }

        private SystemMonitorCard(SystemMonitorService? service, bool selfStart)
        {
            SystemMonitorService? s = service;
            if (s == null && selfStart)
            {
                try { s = new SystemMonitorService(); s.Start(); }
                catch (Exception ex)
                {
                    Logger.LogWarning($"SystemMonitorCard: failed to start telemetry — {ex.Message}");
                }
            }
            else if (s != null)
            {
                try { s.Start(); }
                catch (Exception ex)
                {
                    Logger.LogWarning($"SystemMonitorCard: failed to start telemetry — {ex.Message}");
                }
            }
            _service = s;
            ClipToBounds = false;
            IsHitTestVisible = true;
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
            _timer.Tick += (s, e) => InvalidateVisual();
            _timer.Start();

            _menu = new WidgetMenu(this);
            _menu.HideRequested += () => Hide();
            _menu.MoveRequested += () => MoveRequested?.Invoke();
            _menu.SettingsRequested += () => SettingsRequested?.Invoke();
            _menu.CloseRequested += () => CloseRequested?.Invoke();

            MouseRightButtonUp += OnMouseRightButtonUp;
        }

        public event Action? HideRequested;
        public event Action? MoveRequested;
        public event Action? SettingsRequested;
        public event Action? CloseRequested;

        public void Hide() => Visibility = Visibility.Collapsed;
        public void Show() => Visibility = Visibility.Visible;

        private void OnMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_menu != null)
            {
                var pos = e.GetPosition(this);
                _menu.Show(pos);
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;

            // Card frame
            dc.DrawRoundedRectangle(CardBg, new Pen(CardBorder, 1.0), new Rect(0, 0, w, h), 10, 10);
            // Soft top inner highlight (gives a subtle "lifted"
            // feel without looking like a bright border).
            dc.DrawLine(new Pen(CardTopHighlight, 1.0), new Point(14, 1), new Point(w - 14, 1));

            // Header
            var headerFt = new FormattedText("SYSTEM MONITOR", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typefaceHeader, 11, HeaderText, 1.0);
            dc.DrawText(headerFt, new Point(16, 14));
            var subFt = new FormattedText("LIVE TELEMETRY", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typefaceLabel, 8, DimText, 1.0);
            dc.DrawText(subFt, new Point(16, 30));
            // Decorative line under header
            var headPen = new Pen(GraphGrid, 0.7); headPen.Freeze();
            dc.DrawLine(headPen, new Point(16, 46), new Point(w - 16, 46));

            if (_service == null)
            {
                var offFt = new FormattedText("OFFLINE", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typefaceHeader, 14, SubtleText, 1.0);
                dc.DrawText(offFt, new Point(16, 60));
                return;
            }

            var m = _service.Snapshot;

            // Six rows: CPU / GPU / RAM / STORAGE / NETWORK / TEMP.
            const double rowH = 52;
            const double startY = 56;
            const double gap = 4;
            double y = startY;

            DrawMetricRow(dc, 0, y, w, rowH, "CPU",
                pct: m.CpuPercent, valueText: m.CpuPercent.ToString("0") + "%",
                subText: m.CpuFrequencyGHz > 0 ? $"{m.CpuFrequencyGHz:0.00} GHz · {m.CoreCount}C/{m.ThreadCount}T" : $"{m.CoreCount} cores / {m.ThreadCount} threads",
                history: _service.CpuHistory, maxVal: 100);
            y += rowH + gap;

            DrawMetricRow(dc, 0, y, w, rowH, "GPU",
                pct: m.GpuPercent, valueText: m.GpuPercent.ToString("0") + "%",
                subText: m.GpuVramTotalBytes > 0
                    ? $"{m.GpuVramUsedBytes / (1024.0 * 1024.0 * 1024.0):0.0} / {m.GpuVramTotalBytes / (1024.0 * 1024.0 * 1024.0):0.0)} GB VRAM"
                    : "GPU",
                history: _service.GpuHistory, maxVal: 100);
            y += rowH + gap;

            DrawMetricRow(dc, 0, y, w, rowH, "RAM",
                pct: m.RamPercent,
                valueText: $"{m.RamPercent:0}%",
                subText: $"{m.RamUsedBytes / (1024.0 * 1024.0 * 1024.0):0.0} / {m.RamTotalBytes / (1024.0 * 1024.0 * 1024.0):0.0} GB",
                history: _service.RamHistory, maxVal: 100);
            y += rowH + gap;

            DrawMetricRow(dc, 0, y, w, rowH, "STORAGE",
                pct: m.StoragePercent,
                valueText: $"{m.StoragePercent:0}%",
                subText: $"{m.StorageUsedBytes / (1024.0 * 1024.0 * 1024.0 * 1024.0):0.00} / {m.StorageTotalBytes / (1024.0 * 1024.0 * 1024.0 * 1024.0):0.0} TB",
                history: _service.RamHistory, maxVal: 100);
            y += rowH + gap;

            // Network: combined down+up shown in Mbps
            double downMbps = m.NetworkDownBytesPerSec * 8.0 / 1_000_000.0;
            double upMbps = m.NetworkUpBytesPerSec * 8.0 / 1_000_000.0;
            double totalMbps = downMbps + upMbps;
            DrawMetricRow(dc, 0, y, w, rowH, "NETWORK",
                pct: Math.Min(100, totalMbps * 4),
                valueText: $"{totalMbps:0.0} Mbps",
                subText: $"↓ {downMbps:0.0}  ↑ {upMbps:0.0}" + (m.PingMs >= 0 ? $"  ·  {m.PingMs} ms ping" : ""),
                history: _service.NetDownHistory, maxVal: 30);
            y += rowH + gap;

            // Temperature: when WMI didn't return a value, show N/A
            string tempValue = m.CpuTempC.HasValue ? $"{m.CpuTempC.Value:0.0}°C" : "N/A";
            DrawMetricRow(dc, 0, y, w, rowH, "TEMP",
                pct: m.CpuTempC.HasValue ? Math.Min(100, (m.CpuTempC.Value - 20) * (100.0 / 80.0)) : 0,
                valueText: tempValue,
                subText: $"{m.ProcessCount} processes  ·  {FormatUptime(m.Uptime)} uptime",
                history: null, maxVal: 100);

            // Footer separator + tiny status line
            var footPen = new Pen(GraphGrid, 0.7); footPen.Freeze();
            dc.DrawLine(footPen, new Point(16, h - 22), new Point(w - 16, h - 22));
            var statusFt = new FormattedText($"Sampled {m.SampledAtUtc:HH:mm:ss} UTC", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typefaceLabel, 8, DimText, 1.0);
            dc.DrawText(statusFt, new Point(16, h - 16));
        }

        private static string FormatUptime(TimeSpan ts)
        {
            if (ts.TotalDays >= 1) return $"{(int)ts.TotalDays}d {ts.Hours}h";
            if (ts.TotalHours >= 1) return $"{(int)ts.Hours}h {ts.Minutes}m";
            return $"{ts.Minutes}m";
        }

        /// <summary>
        /// One metric row: label (left) + value+subtext (center, fixed width)
        /// + line graph (right, fills remaining width).
        /// </summary>
        private void DrawMetricRow(DrawingContext dc, double x, double y, double w, double h, string label,
            double pct, string valueText, string subText, IReadOnlyList<double>? history, double maxVal)
        {
            const double labelColW = 38;   // left label width
            const double valueColW = 76;   // right of label: big value + subtext
            const double graphX = labelColW + valueColW + 12;
            double graphW = w - graphX - 14;
            if (graphW < 40) graphW = 40;

            // Label (left column, vertically centered)
            var labelFt = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typefaceLabel, 9, SubtleText, 1.0);
            dc.DrawText(labelFt, new Point(14, y + (h - labelFt.Height) / 2));

            // Value (big) + subtext (small) below it
            var valFt = new FormattedText(valueText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typefaceValue, 14, ValueText, 1.0);
            dc.DrawText(valFt, new Point(labelColW + 4, y + 4));
            var subFt = new FormattedText(subText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typefaceLabel, 8, DimText, 1.0);
            dc.DrawText(subFt, new Point(labelColW + 4, y + 24));

            // Line graph
            var graphRect = new Rect(graphX, y + 6, graphW, h - 12);
            DrawLineGraph(dc, graphRect, history, maxVal, pct);
        }

        private void DrawLineGraph(DrawingContext dc, Rect r, IReadOnlyList<double>? data, double maxVal, double currentPct)
        {
            // Background track
            dc.DrawRoundedRectangle(GraphTrack, null, r, 3, 3);

            // Faint reference gridlines (3 horizontal divisions)
            var gridPen = new Pen(GraphGrid, 0.5); gridPen.Freeze();
            for (int i = 1; i < 4; i++)
            {
                double y = r.Top + r.Height * (i / 4.0);
                dc.DrawLine(gridPen, new Point(r.Left + 1, y), new Point(r.Right - 1, y));
            }

            if (data == null || data.Count < 2)
            {
                // No history yet — show a flat baseline at the current % so the panel doesn't look broken
                double y0 = r.Bottom - (r.Height * Math.Clamp(currentPct / Math.Max(1, maxVal), 0, 1));
                var stubPen = new Pen(LineStroke, 1.2); stubPen.Freeze();
                dc.DrawLine(stubPen, new Point(r.Left + 2, y0), new Point(r.Right - 2, y0));
                return;
            }

            // Build the line path. Newest sample on the right.
            int n = data.Count;
            double range = Math.Max(0.0001, maxVal);
            var pts = new Point[n];
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / (n - 1);
                double v = Math.Clamp(data[i] / range, 0, 1);
                pts[i] = new Point(r.Left + 2 + t * (r.Width - 4), r.Bottom - 2 - v * (r.Height - 4));
            }

            // Filled area under the line (subtle gold)
            var fill = new StreamGeometry();
            using (var ctx = fill.Open())
            {
                ctx.BeginFigure(new Point(pts[0].X, r.Bottom - 1), true, true);
                ctx.PolyLineTo(pts, true, false);
                ctx.LineTo(new Point(pts[^1].X, r.Bottom - 1), true, false);
            }
            fill.Freeze();
            dc.DrawGeometry(LineFill, null, fill);

            // Line stroke
            var line = new StreamGeometry();
            using (var ctx = line.Open())
            {
                ctx.BeginFigure(pts[0], false, false);
                ctx.PolyLineTo(pts, true, false);
            }
            line.Freeze();
            var strokePen = new Pen(LineStroke, 1.4);
            strokePen.LineJoin = PenLineJoin.Round;
            strokePen.StartLineCap = PenLineCap.Round;
            strokePen.EndLineCap = PenLineCap.Round;
            strokePen.Freeze();
            dc.DrawGeometry(null, strokePen, line);

            // Latest-sample dot
            var dotBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xE0, 0x90));
            dotBrush.Freeze();
            dc.DrawEllipse(dotBrush, new Pen(LineStroke, 1.0), pts[^1], 2.5, 2.5);
        }
    }
}
