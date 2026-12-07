using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Nova.Utilities;

namespace Nova.CommandCenter
{
    public sealed class SystemInfoPanel : FrameworkElement
    {
        private WidgetMenu? _menu;
        private readonly SystemMonitorService _monitor;

        // Vibe: translucent dark surface, extremely subtle non-gold border.
        private static readonly Brush CardBg = Freeze(new SolidColorBrush(Color.FromArgb(0xB0, 0x0A, 0x0C, 0x10)));
        private static readonly Brush CardBorder = Freeze(new SolidColorBrush(Color.FromArgb(0x40, 0x4A, 0x50, 0x58)));
        private static readonly Brush CardTopHighlight = Freeze(new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)));
        private static readonly Brush TextPrimary = Freeze(new SolidColorBrush(Color.FromRgb(0xE0, 0xF7, 0xFA)));
        private static readonly Brush TextMuted = Freeze(new SolidColorBrush(Color.FromRgb(0x9C, 0xA8, 0xB4)));
        private static readonly Brush TextDim = Freeze(new SolidColorBrush(Color.FromRgb(0x60, 0x6C, 0x78)));
        private static readonly Brush Accent = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xBF, 0x3B))); // Gold/amber
        private static readonly Typeface Tf = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        private static T Freeze<T>(T b) where T : Freezable { b.Freeze(); return b; }

        public SystemInfoPanel()
        {
            _monitor = null;
            IsHitTestVisible = true;
            Width = 310;
            Height = 220;

            _menu = new WidgetMenu(this);
            _menu.HideRequested += () => Hide();
            _menu.MoveRequested += () => MoveRequested?.Invoke();
            _menu.SettingsRequested += () => SettingsRequested?.Invoke();
            _menu.CloseRequested += () => CloseRequested?.Invoke();

            MouseRightButtonUp += OnMouseRightButtonUp;
        }

        public SystemInfoPanel(SystemMonitorService monitor)
        {
            _monitor = monitor;
            IsHitTestVisible = true;
            Width = 310;
            Height = 220;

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

            dc.DrawRoundedRectangle(CardBg, new Pen(CardBorder, 1.0), new Rect(0, 0, w, h), 10, 10);
            // Soft top inner highlight
            dc.DrawLine(new Pen(CardTopHighlight, 1.0), new Point(14, 1), new Point(w - 14, 1));

            // Header
            var headerFt = new FormattedText("SYSTEM INFO", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, TextMuted, 1.0);
            dc.DrawText(headerFt, new Point(12, 10));

            var sepPen = new Pen(new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)), 0.7);
            sepPen.Freeze();
            dc.DrawLine(sepPen, new Point(8, 30), new Point(w - 8, 30));

            // CPU section using real data
            double y = 38;
            string cpuLabel = "CPU";
            string cpuValue;
            if (_monitor != null && _monitor.Snapshot.CpuPercent >= 0)
            {
                cpuValue = $"{_monitor.Snapshot.CpuPercent:0}%";
            }
            else
            {
                cpuValue = "Unavailable";
            }
            var cpuIconFt = new FormattedText("🌡", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 11, TextPrimary, 1.0);
            dc.DrawText(cpuIconFt, new Point(12, y));
            var cpuLabelFt = new FormattedText(cpuLabel, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, TextPrimary, 1.0);
            dc.DrawText(cpuLabelFt, new Point(32, y + 1));
            var cpuValFt = new FormattedText(cpuValue, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, _monitor != null && _monitor.Snapshot.CpuPercent >= 0 ? TextPrimary : TextDim, 1.0);
            dc.DrawText(cpuValFt, new Point(w - cpuValFt.Width - 12, y + 1));
            y += 20;

            // RAM section using real data
            string ramLabel = "RAM";
            string ramValue;
            if (_monitor != null && _monitor.Snapshot.RamPercent >= 0)
            {
                double ramUsedGB = _monitor.Snapshot.RamUsedBytes / (1024.0 * 1024.0 * 1024.0);
                double ramTotalGB = _monitor.Snapshot.RamTotalBytes / (1024.0 * 1024.0 * 1024.0);
                ramValue = $"{ramUsedGB:0.0} / {ramTotalGB:0.0} GB";
            }
            else
            {
                ramValue = "Unavailable";
            }
            var ramIconFt = new FormattedText("💾", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 11, TextPrimary, 1.0);
            dc.DrawText(ramIconFt, new Point(12, y));
            var ramLabelFt = new FormattedText(ramLabel, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, TextPrimary, 1.0);
            dc.DrawText(ramLabelFt, new Point(32, y + 1));
            var ramValFt = new FormattedText(ramValue, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, _monitor != null && _monitor.Snapshot.RamPercent >= 0 ? TextPrimary : TextDim, 1.0);
            dc.DrawText(ramValFt, new Point(w - ramValFt.Width - 12, y + 1));
            y += 20;

            // Storage section using real data
            string storageLabel = "STORAGE";
            string storageValue;
            if (_monitor != null && _monitor.Snapshot.StoragePercent >= 0)
            {
                double storageUsedTB = _monitor.Snapshot.StorageUsedBytes / (1024.0 * 1024.0 * 1024.0 * 1024.0);
                double storageTotalTB = _monitor.Snapshot.StorageTotalBytes / (1024.0 * 1024.0 * 1024.0 * 1024.0);
                storageValue = $"{storageUsedTB:0.00} / {storageTotalTB:0.00} TB";
            }
            else
            {
                storageValue = "Unavailable";
            }
            var storageIconFt = new FormattedText("💿", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 11, TextPrimary, 1.0);
            dc.DrawText(storageIconFt, new Point(12, y));
            var storageLabelFt = new FormattedText(storageLabel, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, TextPrimary, 1.0);
            dc.DrawText(storageLabelFt, new Point(32, y + 1));
            var storageValFt = new FormattedText(storageValue, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, _monitor != null && _monitor.Snapshot.StoragePercent >= 0 ? TextPrimary : TextDim, 1.0);
            dc.DrawText(storageValFt, new Point(w - storageValFt.Width - 12, y + 1));
            y += 20;

            // Network section using real data
            string networkLabel = "NETWORK";
            string networkValue;
            if (_monitor != null && _monitor.Snapshot.NetworkDownBytesPerSec >= 0)
            {
                double downMbps = _monitor.Snapshot.NetworkDownBytesPerSec * 8.0 / 1_000_000.0;
                double upMbps = _monitor.Snapshot.NetworkUpBytesPerSec * 8.0 / 1_000_000.0;
                networkValue = $"{downMbps + upMbps:0.0} Mbps";
            }
            else
            {
                networkValue = "Unavailable";
            }
            var networkIconFt = new FormattedText("🌐", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 11, TextPrimary, 1.0);
            dc.DrawText(networkIconFt, new Point(12, y));
            var networkLabelFt = new FormattedText(networkLabel, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, TextPrimary, 1.0);
            dc.DrawText(networkLabelFt, new Point(32, y + 1));
            var networkValFt = new FormattedText(networkValue, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, _monitor != null && _monitor.Snapshot.NetworkDownBytesPerSec >= 0 ? TextPrimary : TextDim, 1.0);
            dc.DrawText(networkValFt, new Point(w - networkValFt.Width - 12, y + 1));
        }
    }
}