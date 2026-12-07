using System;
using System.Windows.Media;
using Nova.Core;

namespace Nova.UI.Visual
{
    /// <summary>
    /// The one place that decides what color anything in Nova's
    /// central visual is allowed to be. The palette is now the
    /// nine-color dark set (three dark related colors per voice)
    /// that the rest of the UI also uses — no bright neon, no
    /// RGB cycling, just deep, premium, dark tones that read as
    /// one intelligent system rather than three random dots.
    /// </summary>
    public static class ColorPalette
    {
        // Family 1 — Maroon/Red
        public static readonly Color MaroonDeep = Color.FromRgb(0x1F, 0x0F, 0x12);
        public static readonly Color MaroonMid  = Color.FromRgb(0x3A, 0x18, 0x20);
        public static readonly Color MaroonLit  = Color.FromRgb(0x5C, 0x27, 0x33);

        // Family 2 — Green
        public static readonly Color GreenDeep  = Color.FromRgb(0x0F, 0x1A, 0x12);
        public static readonly Color GreenMid   = Color.FromRgb(0x18, 0x30, 0x24);
        public static readonly Color GreenLit   = Color.FromRgb(0x26, 0x48, 0x3A);

        // Family 3 — Gold/Amber
        public static readonly Color GoldDeep   = Color.FromRgb(0x1A, 0x16, 0x0E);
        public static readonly Color GoldMid    = Color.FromRgb(0x2E, 0x26, 0x18);
        public static readonly Color GoldLit    = Color.FromRgb(0x4A, 0x3D, 0x26);

        /// <summary>
        /// Deep Search Mode's accent — a darker, more saturated
        /// maroon than any voice's own mid tone, so it reads as
        /// a distinct mode rather than "Voice 1 again".
        /// </summary>
        public static readonly Color DeepSearchAccent = Color.FromRgb(0x4A, 0x14, 0x1A);

        /// <summary>The "mid" color for the voice — the canonical voice color used by the orb and any voice-1/2/3 accent.</summary>
        public static Color GetAccent(VoiceProfile profile) => profile switch
        {
            VoiceProfile.Green => GreenMid,
            VoiceProfile.Gold  => GoldMid,
            _ => MaroonMid
        };

        /// <summary>All three shades for a given voice, in the order (deep, mid, lit). Used by the orb controller to shade a single segment.</summary>
        public static (Color Deep, Color Mid, Color Lit) GetPalette(VoiceProfile profile) => profile switch
        {
            VoiceProfile.Green => (GreenDeep, GreenMid, GreenLit),
            VoiceProfile.Gold  => (GoldDeep, GoldMid, GoldLit),
            _ => (MaroonDeep, MaroonMid, MaroonLit)
        };

        /// <summary>Dims a color toward black — used for the deep/hidden-side particles so they read as depth, never as a second bright color.</summary>
        public static Color Darken(Color color, double factor)
        {
            factor = Math.Clamp(factor, 0.0, 1.0);
            return Color.FromRgb(
                (byte)(color.R * factor),
                (byte)(color.G * factor),
                (byte)(color.B * factor));
        }

        /// <summary>Lifts a color toward white by a controlled amount — used only for the volume's illuminated rim, never enough to leave the voice's color family.</summary>
        public static Color Brighten(Color color, double amount)
        {
            amount = Math.Clamp(amount, 0.0, 1.0);
            return Color.FromRgb(
                (byte)(color.R + ((255 - color.R) * amount)),
                (byte)(color.G + ((255 - color.G) * amount)),
                (byte)(color.B + ((255 - color.B) * amount)));
        }

        public static Color Lerp(Color a, Color b, double t)
        {
            t = Math.Clamp(t, 0.0, 1.0);
            return Color.FromRgb(
                (byte)(a.R + ((b.R - a.R) * t)),
                (byte)(a.G + ((b.G - a.G) * t)),
                (byte)(a.B + ((b.B - a.B) * t)));
        }
    }
}
