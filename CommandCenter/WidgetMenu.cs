using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Nova.Utilities;

namespace Nova.CommandCenter
{
    /// <summary>
    /// A dropdown menu for widget actions (hide, move, settings).
    /// </summary>
    public sealed class WidgetMenu : FrameworkElement
    {
        private static readonly Brush TextPrimaryBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xE0, 0xF7, 0xFA)));
        private static readonly Brush AccentBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xBF, 0x3B))); // Gold/amber
        private static readonly Brush DangerBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x52, 0x52)));
        private static readonly Brush BorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xBF, 0x3B)));
        private static readonly Brush BgBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xF0, 0x0A, 0x0E, 0x14)));

        private static readonly Typeface MenuTypeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        private readonly FrameworkElement _owner;
        private bool _isOpen;

        public event Action? HideRequested;
        public event Action? MoveRequested;
        public event Action? SettingsRequested;
        public event Action? CloseRequested;

        public WidgetMenu(FrameworkElement owner)
        {
            _owner = owner;
            IsHitTestVisible = true;
            Visibility = Visibility.Collapsed;
        }

        public void Show(Point position)
        {
            _isOpen = true;
            Visibility = Visibility.Visible;
            InvalidateVisual();
        }

        public void Hide()
        {
            _isOpen = false;
            Visibility = Visibility.Collapsed;
        }

        public void Toggle()
        {
            if (_isOpen) Hide();
            else Show(new Point(0, 0));
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Point pos = e.GetPosition(this);

            var itemHeight = 28;
            var y = 8;
            const double w = 160;

            if (pos.Y >= y && pos.Y <= y + itemHeight && pos.X >= 8 && pos.X <= w - 8)
            {
                HideRequested?.Invoke();
                Hide();
                return;
            }
            y += 28;
            if (pos.Y >= y && pos.Y <= y + 28 && pos.X >= 8 && pos.X <= 160 - 8)
            {
                MoveRequested?.Invoke();
                Hide();
                return;
            }
            y += 28;
            if (pos.Y >= y && pos.Y <= y + 28 && pos.X >= 8 && pos.X <= 160 - 8)
            {
                SettingsRequested?.Invoke();
                Hide();
                return;
            }
            y += 28;
            if (pos.Y >= y && pos.Y <= y + 28 && pos.X >= 8 && pos.X <= 160 - 8)
            {
                CloseRequested?.Invoke();
                Hide();
                return;
            }

            Hide();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (!_isOpen) return;

            const double w = 180;
            const double itemHeight = 28;

            var borderPen = new Pen(Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xBF, 0x3B))), 1);
            borderPen.Freeze();

            var rect = new Rect(0, 0, 180, 112);
            dc.DrawRoundedRectangle(
                Freeze(new SolidColorBrush(Color.FromArgb(0xF0, 0x0A, 0x0E, 0x14))),
                borderPen, rect, 6, 6);

            var items = new[]
            {
                ("🙈  Hide", TextPrimaryBrush),
                ("✋  Move", TextPrimaryBrush),
                ("⚙  Settings", TextPrimaryBrush),
                ("✕  Close", AccentBrush)
            };

            double y = 8;
            foreach (var (text, brush) in items)
            {
                var ft = new FormattedText(text, CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, brush, 1.0);
                dc.DrawText(ft, new Point(12, y));
                y += 28;
            }
        }

        private static T Freeze<T>(T b) where T : Freezable { b.Freeze(); return b; }
    }
}