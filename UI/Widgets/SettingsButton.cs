using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Nova.UI.Widgets
{
    /// <summary>
    /// Small "⚙" button anchored to the bottom-left corner of the
    /// window, outside the Sidebar. One click opens the
    /// <see cref="Nova.UI.Settings.SettingsWindow"/>. Deliberately
    /// tiny and unobtrusive — Nova's whole visual identity is the
    /// matte-black void + central orb, so the only chrome is the
    /// sidebar and this button.
    /// </summary>
    public class SettingsButton
    {
        private const double ButtonSize = 36;
        private const double MarginFromEdge = 20;

        private static readonly SolidColorBrush Bg = new SolidColorBrush(Color.FromArgb(0xE3, 0x0B, 0x0B, 0x0D));
        private static readonly SolidColorBrush Border = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
        private static readonly SolidColorBrush Glyph = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6));

        private readonly Border _button;

        public SettingsButton(Grid host, Action onClick)
        {
            _button = new Border
            {
                Width = ButtonSize,
                Height = ButtonSize,
                CornerRadius = new CornerRadius(ButtonSize / 2),
                Background = Bg,
                BorderBrush = Border,
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(MarginFromEdge, 0, 0, MarginFromEdge),
                Cursor = Cursors.Hand,
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 14,
                    ShadowDepth = 2,
                    Opacity = 0.45
                },
                Child = BuildGlyph()
            };

            _button.PreviewMouseLeftButtonDown += (s, e) => onClick();

            // The widget canvas / sidebar is on the right; the
            // settings button sits in the bottom-left so it never
            // collides with either.
            host.Children.Add(_button);
        }

        private static UIElement BuildGlyph()
        {
            // A simple gear-ish glyph drawn from a path. A real gear
            // would be more detailed; this is enough to read as
            // "settings" without a custom font dependency.
            var path = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(
                    "M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8zM3 12h2M19 12h2M12 3v2M12 19v2" +
                    "M5.6 5.6l1.4 1.4M17 17l1.4 1.4M5.6 18.4L7 17M17 7l1.4-1.4" +
                    "M3 12a9 9 0 0 1 18 0 9 9 0 0 1-18 0z"),
                Stroke = Glyph,
                StrokeThickness = 1.4,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(8),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            return path;
        }
    }
}
