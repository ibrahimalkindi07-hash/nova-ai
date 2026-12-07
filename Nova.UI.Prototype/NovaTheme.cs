using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Nova.UI
{
    /// <summary>
    /// The cyan command-center look: a near-black field with a faint dot
    /// grid, translucent slate panels, hairline borders that warm toward
    /// cyan on hover, and a single luminous accent reserved for the things
    /// that are actually alive — the core orb, the running node in a
    /// workflow, the active agent.
    ///
    /// Two rules keep it from turning into neon soup:
    /// <list type="number">
    /// <item>Cyan means "this is running". Static chrome stays slate.</item>
    /// <item>Glow is earned. Only the core and active nodes get a
    ///   <see cref="DropShadowEffect"/>; everything else gets a border.</item>
    /// </list>
    ///
    /// Existing <c>DesignSystem</c> members are untouched, so old panels keep
    /// compiling while you migrate them across one file at a time.
    /// </summary>
    public static class NovaTheme
    {
        // ---------------------------------------------------------------
        // Palette
        // ---------------------------------------------------------------

        /// <summary>The field behind everything. Blue-black, never pure #000 — pure black kills the glow falloff.</summary>
        public static readonly Color Field = Color.FromRgb(0x05, 0x0A, 0x0E);

        /// <summary>Panel fill. Sits ~4% above the field so edges read without a border.</summary>
        public static readonly Color Surface = Color.FromRgb(0x0B, 0x13, 0x18);

        /// <summary>Nested cards, list rows, input wells.</summary>
        public static readonly Color SurfaceSunken = Color.FromRgb(0x08, 0x0F, 0x13);

        /// <summary>Popovers, context menus, modals — lifted off the panel.</summary>
        public static readonly Color SurfaceRaised = Color.FromRgb(0x12, 0x1C, 0x22);

        /// <summary>The dot grid. Deliberately near-invisible; it should register as texture, not pattern.</summary>
        public static readonly Color GridDot = Color.FromArgb(0x1C, 0x7F, 0xD4, 0xE0);

        // Accent — one hue, four intensities.
        /// <summary>Full-strength cyan. The orb, the active edge, the send button.</summary>
        public static readonly Color Cyan = Color.FromRgb(0x5A, 0xE2, 0xF0);
        /// <summary>Body-weight cyan for labels and icons that are on but not shouting.</summary>
        public static readonly Color CyanMuted = Color.FromRgb(0x3A, 0x9C, 0xAD);
        /// <summary>Tint fills — badge backgrounds, hover washes.</summary>
        public static readonly Color CyanWash = Color.FromArgb(0x1F, 0x5A, 0xE2, 0xF0);
        /// <summary>The deep end of a gradient toward the field.</summary>
        public static readonly Color CyanDeep = Color.FromRgb(0x0D, 0x3A, 0x45);

        // Status — readable at 11px against Surface.
        public static readonly Color StatusActive = Color.FromRgb(0x3F, 0xD4, 0x8E);
        public static readonly Color StatusPending = Color.FromRgb(0xE0, 0xA8, 0x3F);
        public static readonly Color StatusBusy = Color.FromRgb(0xE0, 0x6C, 0x5A);
        public static readonly Color StatusIdle = Color.FromRgb(0x56, 0x66, 0x6E);

        // Text.
        public static readonly Color TextPrimary = Color.FromRgb(0xE6, 0xF2, 0xF5);
        public static readonly Color TextSecondary = Color.FromRgb(0x92, 0xA6, 0xAE);
        public static readonly Color TextTertiary = Color.FromRgb(0x5A, 0x6C, 0x75);

        // Borders.
        public static readonly Color Hairline = Color.FromArgb(0x16, 0x7F, 0xD4, 0xE0);
        public static readonly Color HairlineHover = Color.FromArgb(0x3C, 0x7F, 0xD4, 0xE0);
        public static readonly Color HairlineActive = Color.FromArgb(0x7A, 0x5A, 0xE2, 0xF0);

        // ---------------------------------------------------------------
        // Brushes — frozen, so WPF can share them across the whole visual tree
        // ---------------------------------------------------------------

        public static readonly SolidColorBrush FieldBrush = Frozen(Field);
        public static readonly SolidColorBrush SurfaceBrush = Frozen(Surface);
        public static readonly SolidColorBrush SurfaceSunkenBrush = Frozen(SurfaceSunken);
        public static readonly SolidColorBrush SurfaceRaisedBrush = Frozen(SurfaceRaised);
        public static readonly SolidColorBrush GridDotBrush = Frozen(GridDot);

        public static readonly SolidColorBrush CyanBrush = Frozen(Cyan);
        public static readonly SolidColorBrush CyanMutedBrush = Frozen(CyanMuted);
        public static readonly SolidColorBrush CyanWashBrush = Frozen(CyanWash);

        public static readonly SolidColorBrush ActiveBrush = Frozen(StatusActive);
        public static readonly SolidColorBrush PendingBrush = Frozen(StatusPending);
        public static readonly SolidColorBrush BusyBrush = Frozen(StatusBusy);
        public static readonly SolidColorBrush IdleBrush = Frozen(StatusIdle);

        public static readonly SolidColorBrush TextBrush = Frozen(TextPrimary);
        public static readonly SolidColorBrush TextSecondaryBrush = Frozen(TextSecondary);
        public static readonly SolidColorBrush TextTertiaryBrush = Frozen(TextTertiary);

        public static readonly SolidColorBrush HairlineBrush = Frozen(Hairline);
        public static readonly SolidColorBrush HairlineHoverBrush = Frozen(HairlineHover);
        public static readonly SolidColorBrush HairlineActiveBrush = Frozen(HairlineActive);

        /// <summary>Vertical panel wash — a hint of light at the top edge so panels feel lit from above.</summary>
        public static readonly LinearGradientBrush PanelWash = BuildPanelWash();

        /// <summary>Radial falloff used behind the core orb and any "this is thinking" surface.</summary>
        public static readonly RadialGradientBrush CoreHalo = BuildCoreHalo();

        // ---------------------------------------------------------------
        // Type scale — one family, five sizes, weight carries hierarchy
        // ---------------------------------------------------------------

        /// <summary>Interface family. Inter if installed, Segoe UI Variable otherwise — both have the tight apertures this density needs.</summary>
        public static readonly FontFamily Ui =
            new("Inter, Segoe UI Variable Text, Segoe UI, Roboto, sans-serif");

        /// <summary>Numeric family for telemetry — tabular figures stop CPU/RAM readouts from jittering as digits change.</summary>
        public static readonly FontFamily Numeric =
            new("JetBrains Mono, Cascadia Mono, Consolas, monospace");

        public const double SizeDisplay = 34;   // NOVA wordmark
        public const double SizeHeading = 15;   // panel titles
        public const double SizeBody = 13;
        public const double SizeLabel = 11.5;   // widget headers, node names
        public const double SizeMicro = 10;     // badges, timestamps

        /// <summary>Panel headers get loosened tracking so short words hold the top of a card.</summary>
        public const double TrackingWide = 1.1;

        // ---------------------------------------------------------------
        // Geometry
        // ---------------------------------------------------------------

        public static readonly CornerRadius RadiusPanel = new(10);
        public static readonly CornerRadius RadiusCard = new(8);
        public static readonly CornerRadius RadiusNode = new(6);
        public static readonly CornerRadius RadiusPill = new(999);

        public static readonly Thickness PanelPadding = new(14, 12, 14, 12);
        public static readonly Thickness CardPadding = new(11, 9, 11, 9);

        /// <summary>4px base unit. Spacing(3) == 12px.</summary>
        public static double Spacing(int steps) => steps * 4.0;

        // ---------------------------------------------------------------
        // Effects
        // ---------------------------------------------------------------

        /// <summary>
        /// The cyan bloom for live elements. Not frozen — <c>NovaMotion.Breathe</c>
        /// animates <see cref="DropShadowEffect.BlurRadius"/> on it.
        /// </summary>
        public static DropShadowEffect Glow(double radius = 18, double opacity = 0.55, Color? color = null) =>
            new()
            {
                Color = color ?? Cyan,
                BlurRadius = radius,
                ShadowDepth = 0,
                Opacity = opacity,
                RenderingBias = RenderingBias.Performance
            };

        /// <summary>Depth shadow for popovers and dragged widgets. Frozen — it never animates.</summary>
        public static readonly DropShadowEffect Elevation = FreezeEffect(new DropShadowEffect
        {
            Color = Colors.Black,
            BlurRadius = 28,
            ShadowDepth = 8,
            Direction = 270,
            Opacity = 0.55,
            RenderingBias = RenderingBias.Performance
        });

        // ---------------------------------------------------------------
        // Semantic helpers
        // ---------------------------------------------------------------

        /// <summary>Maps a status word from an agent or node to its colour. Unknown words read as idle rather than throwing.</summary>
        public static Color StatusColor(string? status) => (status ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "active" or "running" or "connected" or "ready" or "complete" or "completed" => StatusActive,
            "pending" or "queued" or "wait" or "waiting" or "connecting" => StatusPending,
            "busy" or "error" or "failed" or "blocked" => StatusBusy,
            _ => StatusIdle
        };

        public static SolidColorBrush StatusBrush(string? status) => Frozen(StatusColor(status));

        /// <summary>A translucent fill of a status colour, for badge backgrounds.</summary>
        public static SolidColorBrush StatusWash(string? status, byte alpha = 0x22)
        {
            var c = StatusColor(status);
            return Frozen(Color.FromArgb(alpha, c.R, c.G, c.B));
        }

        // ---------------------------------------------------------------
        // Colour maths
        // ---------------------------------------------------------------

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

        // ---------------------------------------------------------------
        // Construction
        // ---------------------------------------------------------------

        private static SolidColorBrush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private static LinearGradientBrush BuildPanelWash()
        {
            var b = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1)
            };
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0x0E, 0x18, 0x1E), 0.0));
            b.GradientStops.Add(new GradientStop(Surface, 0.45));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0x08, 0x0F, 0x14), 1.0));
            b.Freeze();
            return b;
        }

        private static RadialGradientBrush BuildCoreHalo()
        {
            var b = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.5, 0.5),
                Center = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            b.GradientStops.Add(new GradientStop(WithAlpha(Cyan, 0x66), 0.0));
            b.GradientStops.Add(new GradientStop(WithAlpha(CyanDeep, 0x33), 0.55));
            b.GradientStops.Add(new GradientStop(WithAlpha(Field, 0x00), 1.0));
            b.Freeze();
            return b;
        }

        private static DropShadowEffect FreezeEffect(DropShadowEffect e)
        {
            e.Freeze();
            return e;
        }
    }
}
