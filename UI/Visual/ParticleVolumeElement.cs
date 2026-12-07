using System;
using System.Windows;
using System.Windows.Media;

namespace Nova.UI.Visual
{
    /// <summary>
    /// Draws every dot of all three orbs in one OnRender pass, from flat
    /// arrays ParticleVolumeController fills in each frame — this class
    /// does no math of its own, purely rendering. Kept as a plain
    /// FrameworkElement + DrawEllipse-per-dot (not a WriteableBitmap
    /// texture) because the requested look is genuinely discrete,
    /// individually visible dots forming a sphere, not a smooth blended
    /// surface.
    ///
    /// Public because it's instantiated directly by name in
    /// MainWindow.xaml (x:Name="ParticleVolumeSurface") and taken as a
    /// constructor parameter by the public ParticleVolumeController — a
    /// public member's parameter/return types must be at least as
    /// accessible as the member itself (CS0051). Its own properties stay
    /// internal: only ParticleVolumeController (same assembly) sets them.
    /// </summary>
    public class ParticleVolumeElement : FrameworkElement
    {
        internal double[]? DrawX { get; set; }

        internal double[]? DrawY { get; set; }

        internal double[]? DrawRadius { get; set; }

        internal int[]? DrawBrushIndex { get; set; }

        internal SolidColorBrush[]? DrawBrushes { get; set; }

        internal int DrawCount { get; set; }

        protected override void OnRender(DrawingContext drawingContext)
        {
            var x = DrawX;
            var y = DrawY;
            var radius = DrawRadius;
            var brushIndex = DrawBrushIndex;
            var brushes = DrawBrushes;

            if (x == null || y == null || radius == null || brushIndex == null || brushes == null)
            {
                return;
            }

            var count = Math.Min(DrawCount, x.Length);
            for (var i = 0; i < count; i++)
            {
                var r = radius[i];
                if (r <= 0.05)
                {
                    continue;
                }

                var index = brushIndex[i];
                if (index < 0 || index >= brushes.Length)
                {
                    continue;
                }

                drawingContext.DrawEllipse(brushes[index], null, new Point(x[i], y[i]), r, r);
            }
        }
    }
}
