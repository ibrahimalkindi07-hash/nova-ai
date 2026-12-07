using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Nova.CommandCenter
{
    /// <summary>
    /// Top-bar nav pill used in the Nova command center. Renders
    /// a centered text label with a subtle icon glyph and an
    /// active-state background. Click-to-handle is wired by
    /// the containing window so nav clicks can route to
    /// existing Nova subsystems (Tools, Settings, etc.).
    /// </summary>
    public sealed class NavButton : FrameworkElement
    {
        public static readonly DependencyProperty TextProperty =
            DependencyProperty.Register(nameof(Text), typeof(string), typeof(NavButton), new FrameworkPropertyMetadata("BUTTON", FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty ActiveProperty =
            DependencyProperty.Register(nameof(Active), typeof(bool), typeof(NavButton), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty FontSizeProperty =
            DependencyProperty.Register(nameof(FontSize), typeof(double), typeof(NavButton), new FrameworkPropertyMetadata(10.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public string Text
        {
            get => (string)GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }
        public bool Active
        {
            get => (bool)GetValue(ActiveProperty);
            set => SetValue(ActiveProperty, value);
        }
        public double FontSize
        {
            get => (double)GetValue(FontSizeProperty);
            set => SetValue(FontSizeProperty, value);
        }

        private static readonly Brush BgActive = Freeze(new SolidColorBrush(Color.FromArgb(0x60, 0x4D, 0xD0, 0xE1)));
        private static readonly Brush BgHover = Freeze(new SolidColorBrush(Color.FromArgb(0x30, 0x4D, 0xD0, 0xE1)));
        private static readonly Brush BorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x66, 0x4D, 0xD0, 0xE1)));
        private static readonly Brush TextActive = Freeze(new SolidColorBrush(Color.FromRgb(0x0A, 0x14, 0x1E)));
        private static readonly Brush TextIdle = Freeze(new SolidColorBrush(Color.FromRgb(0x9C, 0xA8, 0xB4)));
        private static readonly Brush TextHover = Freeze(new SolidColorBrush(Color.FromRgb(0xE0, 0xF7, 0xFA)));
        private static T Freeze<T>(T b) where T : Freezable { b.Freeze(); return b; }
        private static readonly Typeface Tf = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        private bool _isHover;

        public NavButton()
        {
            IsHitTestVisible = true;
            MouseEnter += (s, e) => { _isHover = true; InvalidateVisual(); };
            MouseLeave += (s, e) => { _isHover = false; InvalidateVisual(); };
        }

        public event EventHandler? Click;

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            Click?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            Brush bg = Active ? BgActive : (_isHover ? BgHover : Brushes.Transparent);
            Pen? pen = Active || _isHover ? new Pen(BorderBrush, 1.0) : null;
            if (pen != null) pen.Freeze();
            dc.DrawRoundedRectangle(bg, pen, new Rect(0, 0, w, h), 4, 4);
            var brush = Active ? TextActive : (_isHover ? TextHover : TextIdle);
            var ft = new FormattedText(Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, FontSize, brush, 1.0);
            dc.DrawText(ft, new Point((w - ft.Width) / 2, (h - ft.Height) / 2));
        }
    }
}
