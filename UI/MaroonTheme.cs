using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Nova.UI
{
    /// <summary>
    /// Palette and shared chrome for the maroon cyberpunk command-center
    /// look. This sits next to <see cref="DesignSystem"/> rather than
    /// replacing it — <c>MainWindow</c> and the new controls
    /// (<c>NovaAvatar</c>, <c>BannerBar</c>, <c>RetractableSidebar</c>)
    /// read from here; the existing CommandCenter widgets still draw
    /// with their own hardcoded palette until they're retheme'd in a
    /// follow-up pass (see NOVA_UI_REBUILD.md).
    ///
    /// Two rules keep this from turning into a red wash:
    /// <list type="number">
    /// <item>The field is near-black with a maroon <i>cast</i>, not a
    ///   saturated red background. Panels sit a shade lighter, still
    ///   desaturated.</item>
    /// <item>Bright red (<see cref="Ember"/>) is reserved for accents
    ///   that mean something — the active corner bracket, a live status
    ///   dot, the send button. Everything static stays muted.</item>
    /// </list>
    /// </summary>
    public static class MaroonTheme
    {
        // ---- Field / surfaces ----

        public static readonly Color Field        = Color.FromRgb(0x0A, 0x05, 0x05);
        public static readonly Color FieldVignette = Color.FromRgb(0x14, 0x06, 0x06);
        public static readonly Color Surface       = Color.FromRgb(0x16, 0x0B, 0x0B);
        public static readonly Color SurfaceAlt    = Color.FromRgb(0x1C, 0x0E, 0x0E);
        public static readonly Color SurfaceRaised = Color.FromRgb(0x22, 0x11, 0x11);
        public static readonly Color SurfaceSunken = Color.FromRgb(0x0E, 0x07, 0x07);

        // ---- Accent — one hue family, graded ----

        /// <summary>Full-strength red. Live indicators, the send button, active corner brackets.</summary>
        public static readonly Color Ember      = Color.FromRgb(0xE5, 0x3A, 0x3A);
        /// <summary>Body-weight red for icons and labels that are "on" but quiet.</summary>
        public static readonly Color EmberMuted = Color.FromRgb(0xA8, 0x3A, 0x3A);
        /// <summary>Deep red for hairlines and resting borders.</summary>
        public static readonly Color EmberDeep  = Color.FromRgb(0x5A, 0x1E, 0x1E);
        /// <summary>Translucent wash for badge fills and hover states.</summary>
        public static readonly Color EmberWash  = Color.FromArgb(0x26, 0xE5, 0x3A, 0x3A);

        // ---- Status ----

        public static readonly Color StatusActive  = Color.FromRgb(0x4A, 0xC9, 0x6E);
        public static readonly Color StatusPending = Color.FromRgb(0xD9, 0xA0, 0x3E);
        public static readonly Color StatusError   = Color.FromRgb(0xE5, 0x3A, 0x3A);
        public static readonly Color StatusIdle    = Color.FromRgb(0x6E, 0x52, 0x52);

        // ---- Text ----

        public static readonly Color TextPrimary   = Color.FromRgb(0xF3, 0xE9, 0xE4);
        public static readonly Color TextSecondary = Color.FromRgb(0xB8, 0x9A, 0x96);
        public static readonly Color TextTertiary  = Color.FromRgb(0x82, 0x66, 0x64);

        // ---- Borders ----

        public static readonly Color Hairline       = Color.FromArgb(0x33, 0xE5, 0x3A, 0x3A);
        public static readonly Color HairlineBright = Color.FromArgb(0x66, 0xE5, 0x3A, 0x3A);

        // ---- Avatar ----

        public static readonly Color AvatarBody      = Color.FromRgb(0x0C, 0x0A, 0x0A);
        public static readonly Color AvatarBodyLit   = Color.FromRgb(0x1A, 0x15, 0x15);
        public static readonly Color AvatarEye       = Color.FromRgb(0xF4, 0xEC, 0xDC);
        public static readonly Color AvatarEyeError  = Color.FromRgb(0xE8, 0x5A, 0x4A);
        public static readonly Color AvatarEyeCalm   = Color.FromRgb(0xD8, 0xC8, 0xA8);

        // ---- Brushes (frozen for sharing) ----

        public static readonly SolidColorBrush FieldBrush        = Frozen(Field);
        public static readonly SolidColorBrush SurfaceBrush      = Frozen(Surface);
        public static readonly SolidColorBrush SurfaceAltBrush   = Frozen(SurfaceAlt);
        public static readonly SolidColorBrush SurfaceRaisedBrush = Frozen(SurfaceRaised);
        public static readonly SolidColorBrush SurfaceSunkenBrush = Frozen(SurfaceSunken);

        public static readonly SolidColorBrush EmberBrush     = Frozen(Ember);
        public static readonly SolidColorBrush EmberMutedBrush = Frozen(EmberMuted);
        public static readonly SolidColorBrush EmberDeepBrush = Frozen(EmberDeep);
        public static readonly SolidColorBrush EmberWashBrush = Frozen(EmberWash);

        public static readonly SolidColorBrush TextBrush          = Frozen(TextPrimary);
        public static readonly SolidColorBrush TextSecondaryBrush = Frozen(TextSecondary);
        public static readonly SolidColorBrush TextTertiaryBrush  = Frozen(TextTertiary);

        public static readonly SolidColorBrush HairlineBrush       = Frozen(Hairline);
        public static readonly SolidColorBrush HairlineBrightBrush = Frozen(HairlineBright);

        /// <summary>Radial glow used behind the banner strip and, very faintly, the field itself.</summary>
        public static readonly RadialGradientBrush EmberHalo = BuildHalo();

        /// <summary>Top-lit panel wash — every card in the new shell uses this instead of a flat fill.</summary>
        public static readonly LinearGradientBrush PanelWash = BuildPanelWash();

        // ---- Type ----

        public static readonly FontFamily Ui = new("Segoe UI Semibold, Segoe UI, sans-serif");
        public static readonly FontFamily UiRegular = new("Segoe UI, sans-serif");
        public static readonly FontFamily Numeric = new("Cascadia Mono, Consolas, monospace");

        public const double SizeHeading = 15;
        public const double SizeBody = 13;
        public const double SizeLabel = 11.5;
        public const double SizeMicro = 10;

        // ---- Geometry ----

        public static readonly CornerRadius RadiusPanel = new(10);
        public static readonly CornerRadius RadiusCard = new(8);
        public static readonly CornerRadius RadiusPill = new(999);

        // ---- Effects ----

        public static DropShadowEffect Glow(double radius = 16, double opacity = 0.55, Color? color = null) =>
            new()
            {
                Color = color ?? Ember,
                BlurRadius = radius,
                ShadowDepth = 0,
                Opacity = opacity,
                RenderingBias = RenderingBias.Performance
            };

        public static readonly DropShadowEffect Elevation = FreezeEffect(new DropShadowEffect
        {
            Color = Colors.Black,
            BlurRadius = 26,
            ShadowDepth = 6,
            Direction = 270,
            Opacity = 0.6,
            RenderingBias = RenderingBias.Performance
        });

        // ---- Status helpers ----

        public static Color StatusColor(string? status) => (status ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "active" or "running" or "connected" or "ready" or "complete" or "completed" or "online" or "playing" => StatusActive,
            "pending" or "queued" or "wait" or "waiting" or "connecting" or "processing" => StatusPending,
            "error" or "failed" or "offline" => StatusError,
            _ => StatusIdle
        };

        public static SolidColorBrush StatusBrush(string? status) => Frozen(StatusColor(status));

        public static Color Lerp(Color a, Color b, double t)
        {
            t = Math.Clamp(t, 0, 1);
            return Color.FromArgb(
                (byte)(a.A + (b.A - a.A) * t),
                (byte)(a.R + (b.R - a.R) * t),
                (byte)(a.G + (b.G - a.G) * t),
                (byte)(a.B + (b.B - a.B) * t));
        }

        public static Color WithAlpha(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);

        // ---- Panel builder ----

        /// <summary>
        /// A standard sidebar/section card: top-lit maroon panel, thin red
        /// hairline, small corner brackets. Every widget wrapper in the new
        /// shell is built from this so the whole app reads as one system.
        /// </summary>
        public static Border Card(UIElement content, double radius = 10)
        {
            var border = new Border
            {
                Background = PanelWash,
                BorderBrush = HairlineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(radius),
                Child = content,
                SnapsToDevicePixels = true
            };
            return border;
        }

        private static SolidColorBrush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private static DropShadowEffect FreezeEffect(DropShadowEffect e)
        {
            e.Freeze();
            return e;
        }

        private static LinearGradientBrush BuildPanelWash()
        {
            var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0xF0, 0x1E, 0x0F, 0x0F), 0.0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0xF0, 0x14, 0x0A, 0x0A), 0.6));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0xF0, 0x0F, 0x08, 0x08), 1.0));
            b.Freeze();
            return b;
        }

        private static RadialGradientBrush BuildHalo()
        {
            var b = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.5, 0.5),
                Center = new Point(0.5, 0.5),
                RadiusX = 0.6,
                RadiusY = 0.6
            };
            b.GradientStops.Add(new GradientStop(WithAlpha(Ember, 0x30), 0.0));
            b.GradientStops.Add(new GradientStop(WithAlpha(EmberDeep, 0x14), 0.6));
            b.GradientStops.Add(new GradientStop(WithAlpha(Field, 0x00), 1.0));
            b.Freeze();
            return b;
        }
    }

    /// <summary>
    /// Four small L-shaped brackets at the corners of whatever rect it's
    /// given — the thin HUD accent visible around the banner and window
    /// edges in the reference. Purely decorative, <see cref="IsHitTestVisible"/>
    /// is false, and it costs one cheap <c>OnRender</c> pass, no per-frame work.
    /// </summary>
    public sealed class HudCorners : FrameworkElement
    {
        public static readonly DependencyProperty ArmLengthProperty =
            DependencyProperty.Register(nameof(ArmLength), typeof(double), typeof(HudCorners),
                new FrameworkPropertyMetadata(14.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty AccentProperty =
            DependencyProperty.Register(nameof(Accent), typeof(Brush), typeof(HudCorners),
                new FrameworkPropertyMetadata(MaroonTheme.HairlineBrightBrush, FrameworkPropertyMetadataOptions.AffectsRender));

        public double ArmLength
        {
            get => (double)GetValue(ArmLengthProperty);
            set => SetValue(ArmLengthProperty, value);
        }

        public Brush Accent
        {
            get => (Brush)GetValue(AccentProperty);
            set => SetValue(AccentProperty, value);
        }

        public HudCorners()
        {
            IsHitTestVisible = false;
            SnapsToDevicePixels = true;
        }

        protected override void OnRender(DrawingContext dc)
        {
            var w = ActualWidth;
            var h = ActualHeight;
            if (w <= 0 || h <= 0) return;

            var pen = new Pen(Accent, 1.4);
            pen.Freeze();
            var a = ArmLength;

            // top-left
            dc.DrawLine(pen, new Point(0, a), new Point(0, 0));
            dc.DrawLine(pen, new Point(0, 0), new Point(a, 0));
            // top-right
            dc.DrawLine(pen, new Point(w - a, 0), new Point(w, 0));
            dc.DrawLine(pen, new Point(w, 0), new Point(w, a));
            // bottom-left
            dc.DrawLine(pen, new Point(0, h - a), new Point(0, h));
            dc.DrawLine(pen, new Point(0, h), new Point(a, h));
            // bottom-right
            dc.DrawLine(pen, new Point(w - a, h), new Point(w, h));
            dc.DrawLine(pen, new Point(w, h), new Point(w, h - a));
        }
    }
}
