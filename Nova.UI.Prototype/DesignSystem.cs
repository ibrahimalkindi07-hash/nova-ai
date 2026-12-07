using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Nova.UI
{
    /// <summary>
    /// Single source of truth for Nova's visual language. Every panel,
    /// card, button, divider, and accent in the UI reads from here so
    /// the whole product feels like one cohesive design rather than
    /// five separate windows with their own opinions.
    ///
    /// Design language: very dark, near-black, professional AI desktop.
    /// Subtle glassy surfaces, thin borders, restrained motion, no
    /// neon / RGB / "gamer" aesthetic. Performance-first: the values
    /// here are chosen to look good without expensive effects.
    /// </summary>
    public static class DesignSystem
    {
        // ---- Surface (background) tones ----

        /// <summary>Absolute deepest tone — the void background.</summary>
        public static readonly Color Void = Color.FromRgb(0x07, 0x07, 0x0A);

        /// <summary>Primary panel — most cards, the sidebar.</summary>
        public static readonly Color Panel = Color.FromRgb(0x10, 0x10, 0x14);

        /// <summary>Secondary panel — nested cards, sub-sections.</summary>
        public static readonly Color PanelAlt = Color.FromRgb(0x15, 0x15, 0x1A);

        /// <summary>Elevated panel — popovers, settings, modals.</summary>
        public static readonly Color PanelElevated = Color.FromRgb(0x18, 0x18, 0x1E);

        /// <summary>Subtle glass overlay — translucent layers over panels.</summary>
        public static readonly Color GlassOverlay = Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF);

        // ---- Borders ----

        /// <summary>Subtle border — dividers, panel edges.</summary>
        public static readonly Color Border = Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF);

        /// <summary>Standard border — cards, inputs.</summary>
        public static readonly Color BorderStandard = Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF);

        /// <summary>Hover/active border — focused state.</summary>
        public static readonly Color BorderActive = Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF);

        // ---- Text ----

        public static readonly Color TextPrimary = Color.FromRgb(0xF4, 0xF4, 0xF6);
        public static readonly Color TextSecondary = Color.FromRgb(0xA1, 0xA1, 0xAA);
        public static readonly Color TextTertiary = Color.FromRgb(0x70, 0x70, 0x78);
        public static readonly Color TextDisabled = Color.FromRgb(0x4A, 0x4A, 0x52);

        // ---- Semantic accents (kept very dark to match the panel; not bright) ----

        public static readonly Color AccentSuccess = Color.FromRgb(0x4A, 0xC2, 0x6E);
        public static readonly Color AccentWarning = Color.FromRgb(0xC2, 0xA0, 0x4A);
        public static readonly Color AccentDanger  = Color.FromRgb(0xC2, 0x4A, 0x5A);
        public static readonly Color AccentInfo    = Color.FromRgb(0x4A, 0x8E, 0xC2);

        // ---- 9-color voice palette (3 deep / 3 mid / 3 lit) ----
        // Per the spec: 3 dark related colors per voice, total 9 dark
        // colors. All are deliberately muted — the orb and accent
        // should read as "premium dark" not "bright RGB".
        //
        // Family 1 — Voice 1 (Maroon/Red):
        //   deep: #1F0F12   mid: #3A1820   lit: #5C2733
        // Family 2 — Voice 2 (Green):
        //   deep: #0F1A12   mid: #183024   lit: #26483A
        // Family 3 — Voice 3 (Gold/Amber):
        //   deep: #1A160E   mid: #2E2618   lit: #4A3D26
        public static readonly Color Voice1Deep = Color.FromRgb(0x1F, 0x0F, 0x12);
        public static readonly Color Voice1Mid  = Color.FromRgb(0x3A, 0x18, 0x20);
        public static readonly Color Voice1Lit  = Color.FromRgb(0x5C, 0x27, 0x33);

        public static readonly Color Voice2Deep = Color.FromRgb(0x0F, 0x1A, 0x12);
        public static readonly Color Voice2Mid  = Color.FromRgb(0x18, 0x30, 0x24);
        public static readonly Color Voice2Lit  = Color.FromRgb(0x26, 0x48, 0x3A);

        public static readonly Color Voice3Deep = Color.FromRgb(0x1A, 0x16, 0x0E);
        public static readonly Color Voice3Mid  = Color.FromRgb(0x2E, 0x26, 0x18);
        public static readonly Color Voice3Lit  = Color.FromRgb(0x4A, 0x3D, 0x26);

        // ---- Pre-built brushes (cached so we don't allocate per element) ----

        public static readonly Brush VoidBrush             = Freeze(new SolidColorBrush(Void));
        public static readonly Brush PanelBrush            = Freeze(new SolidColorBrush(Panel));
        public static readonly Brush PanelAltBrush         = Freeze(new SolidColorBrush(PanelAlt));
        public static readonly Brush PanelElevatedBrush    = Freeze(new SolidColorBrush(PanelElevated));
        public static readonly Brush GlassOverlayBrush     = Freeze(new SolidColorBrush(GlassOverlay));

        public static readonly Brush BorderBrush           = Freeze(new SolidColorBrush(Border));
        public static readonly Brush BorderStandardBrush    = Freeze(new SolidColorBrush(BorderStandard));
        public static readonly Brush BorderActiveBrush     = Freeze(new SolidColorBrush(BorderActive));

        public static readonly Brush TextPrimaryBrush      = Freeze(new SolidColorBrush(TextPrimary));
        public static readonly Brush TextSecondaryBrush    = Freeze(new SolidColorBrush(TextSecondary));
        public static readonly Brush TextTertiaryBrush     = Freeze(new SolidColorBrush(TextTertiary));
        public static readonly Brush TextDisabledBrush     = Freeze(new SolidColorBrush(TextDisabled));

        public static readonly Brush AccentSuccessBrush    = Freeze(new SolidColorBrush(AccentSuccess));
        public static readonly Brush AccentWarningBrush    = Freeze(new SolidColorBrush(AccentWarning));
        public static readonly Brush AccentDangerBrush     = Freeze(new SolidColorBrush(AccentDanger));
        public static readonly Brush AccentInfoBrush       = Freeze(new SolidColorBrush(AccentInfo));

        public static readonly Brush Voice1DeepBrush = Freeze(new SolidColorBrush(Voice1Deep));
        public static readonly Brush Voice1MidBrush  = Freeze(new SolidColorBrush(Voice1Mid));
        public static readonly Brush Voice1LitBrush  = Freeze(new SolidColorBrush(Voice1Lit));
        public static readonly Brush Voice2DeepBrush = Freeze(new SolidColorBrush(Voice2Deep));
        public static readonly Brush Voice2MidBrush  = Freeze(new SolidColorBrush(Voice2Mid));
        public static readonly Brush Voice2LitBrush  = Freeze(new SolidColorBrush(Voice2Lit));
        public static readonly Brush Voice3DeepBrush = Freeze(new SolidColorBrush(Voice3Deep));
        public static readonly Brush Voice3MidBrush  = Freeze(new SolidColorBrush(Voice3Mid));
        public static readonly Brush Voice3LitBrush  = Freeze(new SolidColorBrush(Voice3Lit));

        // ---- Subtle gradients (used sparingly, never for entire windows) ----

        /// <summary>A gentle top-to-bottom darken — used for the sidebar header and section dividers.</summary>
        public static readonly Brush HeaderGradient = Freeze(new LinearGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF), 0.0),
                new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1.0)
            },
            new Point(0, 0), new Point(0, 1)));

        /// <summary>Subtle glow used on the front voice segment only.</summary>
        public static readonly DropShadowEffect SoftGlow = new DropShadowEffect
        {
            Color = Color.FromRgb(0x00, 0x00, 0x00),
            BlurRadius = 24,
            ShadowDepth = 0,
            Opacity = 0.6
        };

        public static readonly DropShadowEffect CardShadow = new DropShadowEffect
        {
            Color = Color.FromRgb(0x00, 0x00, 0x00),
            BlurRadius = 18,
            ShadowDepth = 0,
            Opacity = 0.45
        };

        public static readonly DropShadowEffect ModalShadow = new DropShadowEffect
        {
            Color = Color.FromRgb(0x00, 0x00, 0x00),
            BlurRadius = 36,
            ShadowDepth = 0,
            Opacity = 0.6
        };

        // ---- Spacing / sizing constants ----

        public const double Spacing1 = 4;
        public const double Spacing2 = 8;
        public const double Spacing3 = 12;
        public const double Spacing4 = 16;
        public const double Spacing5 = 20;
        public const double Spacing6 = 24;
        public const double Spacing8 = 32;

        public const double RadiusSm = 6;
        public const double RadiusMd = 10;
        public const double RadiusLg = 14;
        public const double RadiusXl = 20;

        // ---- Typography ----

        public static readonly FontFamily DisplayFont = new FontFamily("Segoe UI Variable Display, Segoe UI");
        public static readonly FontFamily TextFont = new FontFamily("Segoe UI Variable Text, Segoe UI");

        // ---- Helpers ----

        private static T Freeze<T>(T f) where T : Freezable
        {
            if (f.CanFreeze) f.Freeze();
            return f;
        }

        /// <summary>Builds a card-style Border with the standard panel + border + corner radius. No shadow by default — call ApplyCardShadow for elevated cards.</summary>
        public static Border Card(double radius = RadiusLg, Brush? background = null)
        {
            return new Border
            {
                Background = background ?? PanelAltBrush,
                BorderBrush = BorderStandardBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(radius)
            };
        }

        public static void ApplyCardShadow(this Border border, bool elevated = false)
        {
            border.Effect = elevated ? ModalShadow : CardShadow;
        }

        /// <summary>Returns the brush for the given voice's "mid" tone — the canonical voice color.</summary>
        public static Brush VoiceBrush(int voiceIndex)
        {
            return voiceIndex switch
            {
                1 => Voice2MidBrush,
                2 => Voice3MidBrush,
                _ => Voice1MidBrush
            };
        }
    }
}
