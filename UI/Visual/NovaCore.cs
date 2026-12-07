using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace Nova.UI.Visual
{
    /// <summary>
    /// Nova's central visualization: a real-time black hole. The
    /// composition is intentionally minimal — just a dark event
    /// horizon, a thin gold photon ring that hugs the horizon,
    /// and a delicate accretion disk where the back half is
    /// gravitationally lensed over the top and bottom of the
    /// core. That's it. No decorative outer rings, no giant
    /// glow ball, no second avatar.
    ///
    /// <para>
    /// The brightest part of the photon ring is concentrated at
    /// the top and bottom of the event horizon — that's the
    /// "lensing silhouette" of a real black hole (Interstellar-
    /// style), where light from the back of the disk is bent
    /// over the poles of the event horizon. The sides of the
    /// ring are dimmer because the disk is being seen edge-on
    /// there.
    /// </para>
    ///
    /// <para>
    /// All brushes are pre-frozen at type-init time. The only
    /// per-frame allocations are a few <see cref="Point"/>s and
    /// one <see cref="StreamGeometry"/>. A 30 fps timer drives
    /// the time variable; the rest is recomputed in
    /// <see cref="OnRender"/>.
    /// </para>
    /// </summary>
    public sealed class NovaCore : FrameworkElement
    {
        // Pre-frozen brushes / pens.
        private static readonly Brush EventHorizonBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0x00, 0x00, 0x00)));
        // Soft black backdrop. Opaque through the disc, then fades
        // to transparent so the grid still shows around the black
        // hole (we want a clean dark canvas under the lensing
        // caps without an obvious square box).
        private static readonly Brush BackdropBrush = Freeze(new RadialGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(0xFF, 0x00, 0x00, 0x00), 0.00),
                new GradientStop(Color.FromArgb(0xFF, 0x00, 0x00, 0x00), 0.55),
                new GradientStop(Color.FromArgb(0xC0, 0x00, 0x00, 0x00), 0.80),
                new GradientStop(Color.FromArgb(0x00, 0x00, 0x00, 0x00), 1.00),
            }) { Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5) });
        // Outer ambient halo (very faint) — gives the black hole
        // presence in the dark grid without painting any visible ring.
        private static readonly Brush OuterHaloBrush = Freeze(new RadialGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(0x18, 0xFF, 0xBF, 0x3B), 0.70),
                new GradientStop(Color.FromArgb(0x08, 0xFF, 0xBF, 0x3B), 0.90),
                new GradientStop(Color.FromArgb(0x00, 0xFF, 0xBF, 0x3B), 1.00)
            }) { Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5) });
        // Accretion disk — soft gold gradient, brighter on the
        // side that faces the viewer.
        private static readonly Brush DiskFillBrush = Freeze(new RadialGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(0x00, 0xFF, 0xBF, 0x3B), 0.55),
                new GradientStop(Color.FromArgb(0xC0, 0xFF, 0xC0, 0x60), 0.85),
                new GradientStop(Color.FromArgb(0x40, 0xFF, 0xBF, 0x3B), 1.00)
            }) { Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5) });
        // Photon ring — drawn as a thin gold stroke around the
        // event horizon, then a brighter cap at the top and bottom
        // creates the lensing silhouette.
        private static readonly Pen PhotonRingPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xC8, 0x70)), 1.4));
        // "Lensing cap" brushes — bright gold crescents at the
        // top and bottom of the photon ring. These are the
        // characteristic bright spots of gravitational lensing.
        private static readonly Brush LensingCapTop = Freeze(new RadialGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(0x00, 0xFF, 0xC0, 0x60), 0.0),
                new GradientStop(Color.FromArgb(0xFF, 0xFF, 0xC8, 0x70), 0.45),
                new GradientStop(Color.FromArgb(0xD0, 0xFF, 0xC0, 0x60), 0.70),
                new GradientStop(Color.FromArgb(0x00, 0xFF, 0xBF, 0x3B), 1.0)
            }) { Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5) });
        private static readonly Brush LensingCapBottom = Freeze(new RadialGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(0x00, 0xFF, 0xC0, 0x60), 0.0),
                new GradientStop(Color.FromArgb(0xFF, 0xFF, 0xC8, 0x70), 0.45),
                new GradientStop(Color.FromArgb(0xC0, 0xFF, 0xC0, 0x60), 0.70),
                new GradientStop(Color.FromArgb(0x00, 0xFF, 0xBF, 0x3B), 1.0)
            }) { Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5) });
        // Soft outer "lensing halo" that bleeds gold light just
        // outside the photon ring, brightest at top/bottom.
        private static readonly Brush LensingHaloTopBottom = Freeze(new RadialGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(0x60, 0xFF, 0xC0, 0x60), 0.0),
                new GradientStop(Color.FromArgb(0x18, 0xFF, 0xBF, 0x3B), 1.0)
            }) { Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5) });
        // Subtle wordmark color.
        private static readonly Brush WordmarkBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0xC0, 0x96, 0x40)));

        private static T Freeze<T>(T b) where T : Freezable { b.Freeze(); return b; }

        // Animation state
        private readonly DispatcherTimer _timer;
        private double _time;
        private double _idleTime;
        private double _speechAmplitude;
        private double _brightness = 1.0;
        private bool _isTaskActive;

        public NovaCore()
        {
            ClipToBounds = false;
            IsHitTestVisible = true;
            RenderTransformOrigin = new Point(0.5, 0.5);

            // Faint outer glow that tints the surrounding grid.
            Effect = new DropShadowEffect
            {
                Color = Color.FromRgb(0xFF, 0xBF, 0x3B),
                BlurRadius = 26,
                ShadowDepth = 0,
                Opacity = 0.35
            };

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
            _timer.Tick += (s, e) =>
            {
                _time += 0.033;
                _idleTime += 0.033;
                _speechAmplitude = Math.Max(0, _speechAmplitude - 0.012);
                UpdateHalo();
                InvalidateVisual();
            };
            _timer.Start();
        }

        public void SetTaskActive(bool active)
        {
            _isTaskActive = active;
            InvalidateVisual();
        }

        public void SetBrightness(double brightness)
        {
            _brightness = Math.Clamp(brightness, 0.3, 1.5);
            UpdateHalo();
            InvalidateVisual();
        }

        public void PushSpeechAmplitude(double level)
        {
            _speechAmplitude = Math.Max(_speechAmplitude, Math.Clamp(level, 0, 1.0));
        }

        private void UpdateHalo()
        {
            var eff = Effect as DropShadowEffect;
            if (eff == null) return;
            double breath = 1.0 + Math.Sin(_idleTime * 1.4) * 0.06;
            double k = _brightness * (1.0 + _speechAmplitude * 0.6) * breath;
            eff.Opacity = Math.Clamp(0.22 + 0.25 * k, 0.15, 0.7);
            eff.BlurRadius = Math.Clamp(20 + 14 * k, 16, 50);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;

            double cx = w / 2, cy = h / 2;
            // The event horizon occupies ~30% of the smaller side
            // — large enough to dominate, small enough that the
            // grid is clearly visible around it.
            double r = Math.Min(w, h) * 0.22;

            double amp = _speechAmplitude;
            double workingBoost = _isTaskActive ? 1.3 : 1.0;
            double lensBoost = Math.Clamp(0.85 + amp * 0.6, 0.7, 1.4) * workingBoost;

            // Subtle breathing on the event horizon
            double breath = 1.0 + Math.Sin(_idleTime * 1.2) * 0.012 + amp * 0.04;
            double ehR = r * breath;

            // ---- 0. soft black backdrop (occludes the grid inside
            // the core's footprint so the event horizon reads as
            // truly black; the gradient fades out to transparent
            // so the grid still bleeds through around the core).
            // Slightly larger than the outer halo so the disc and
            // lensing caps sit on a clean dark canvas.
            double backdropR = r * 2.8;
            var backdropGeom = new StreamGeometry();
            using (var c = backdropGeom.Open())
            {
                c.BeginFigure(new Point(cx, cy - backdropR), true, true);
                c.ArcTo(new Point(cx, cy + backdropR), new Size(backdropR, backdropR), 0, false, SweepDirection.Clockwise, true, true);
                c.ArcTo(new Point(cx, cy - backdropR), new Size(backdropR, backdropR), 0, false, SweepDirection.Clockwise, true, true);
            }
            backdropGeom.Freeze();
            dc.DrawGeometry(BackdropBrush, null, backdropGeom);

            // ---- 1. outer ambient halo (faintest, largest) ----
            dc.DrawEllipse(OuterHaloBrush, null, new Point(cx, cy), r * 2.4, r * 2.4);

            // ---- 2. accretion disk ----
            // The disk is drawn as a slightly-squashed ellipse
            // (tilted ~20°). The front half of the disk is in
            // front of the event horizon; the back half is
            // occluded by the horizon, EXCEPT the gravitational
            // lensing silhouette we add at the top and bottom
            // of the photon ring.
            double diskRx = r * 1.45;
            double diskRy = r * 0.42; // squashed
            // Disk fill (front half) — drawn AFTER the event
            // horizon, so it appears in front of the core.
            // First, draw the back half as a thin band
            // OUTSIDE the event horizon only (lensing).
            // Then draw the event horizon.
            // Then draw the front half of the disk in full.

            // ---- 2a. lensing silhouette at top + bottom ----
            // These are the bright crescents you see over the
            // poles of a real black hole. Drawn first (under
            // the photon ring) so the photon ring sits on top.
            double capW = r * 0.95, capH = r * 0.32;
            // brightness proportional to speech / working
            byte capAlphaTop = (byte)Math.Clamp(0xFF * 0.95 * lensBoost, 0x40, 0xFF);
            byte capAlphaBottom = (byte)Math.Clamp(0xFF * 0.85 * lensBoost, 0x40, 0xFF);
            // (We use a single gradient brush; the visual falloff
            // makes the top and bottom asymmetric enough.)
            // Draw the lensing halo FIRST (faint outer glow).
            dc.DrawEllipse(LensingHaloTopBottom, null, new Point(cx, cy - r * 1.05), capW * 1.6, capH * 1.4);
            dc.DrawEllipse(LensingHaloTopBottom, null, new Point(cx, cy + r * 1.05), capW * 1.6, capH * 1.4);
            // Then the bright caps.
            dc.DrawEllipse(LensingCapTop, null, new Point(cx, cy - r * 1.02), capW, capH);
            dc.DrawEllipse(LensingCapBottom, null, new Point(cx, cy + r * 1.02), capW, capH);

            // ---- 3. accretion disk (full, behind the horizon) ----
            // Drawn before the event horizon so the horizon
            // occludes its center. Only the outer ring shows.
            var diskGeom = new StreamGeometry();
            using (var ctx = diskGeom.Open())
            {
                ctx.BeginFigure(new Point(cx - diskRx, cy), true, true);
                ctx.ArcTo(new Point(cx + diskRx, cy), new Size(diskRx, diskRy), 0, false, SweepDirection.Clockwise, true, true);
                ctx.ArcTo(new Point(cx - diskRx, cy), new Size(diskRx, diskRy), 0, false, SweepDirection.Counterclockwise, true, true);
            }
            diskGeom.Freeze();
            dc.DrawGeometry(DiskFillBrush, null, diskGeom);

            // ---- 4. event horizon (pure black) ----
            dc.DrawEllipse(EventHorizonBrush, null, new Point(cx, cy), ehR, ehR);

            // ---- 5. photon ring (thin gold stroke around the horizon) ----
            double prR = ehR + 0.8;
            dc.DrawEllipse(null, PhotonRingPen, new Point(cx, cy), prR, prR);
            // Brighter top/bottom of the photon ring
            var hotPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(0xFF * lensBoost, 0x80, 0xFF), 0xFF, 0xD8, 0x80)), 1.6);
            hotPen.Freeze();
            // Draw an arc — approximate the top and bottom
            // arcs of the ring as brighter partial ellipses.
            double ringCapR = prR + 0.5;
            // Top arc (brighter) — note: do NOT wrap the outer
            // `dc` in a `using` block; DrawingContext is
            // IDisposable and that would dispose the OnRender
            // context, throwing ObjectDisposedException.
            var topArc = new StreamGeometry();
            using (var c = topArc.Open())
            {
                c.BeginFigure(new Point(cx - ringCapR, cy), false, false);
                c.ArcTo(new Point(cx + ringCapR, cy), new Size(ringCapR, ringCapR), 0, false, SweepDirection.Clockwise, true, true);
            }
            topArc.Freeze();
            dc.DrawGeometry(null, hotPen, topArc);

            // ---- 6. particles flowing along the disk (rotation cue) ----
            double angularSpeed = _isTaskActive ? 1.6 : (1.0 + amp * 0.5);
            int particleCount = 10;
            for (int i = 0; i < particleCount; i++)
            {
                double a = _time * angularSpeed + (Math.PI * 2 * i / particleCount);
                double orbitR = r * (1.05 + 0.08 * Math.Sin(i * 1.7));
                // squashed along Y (tilted disk)
                double px = cx + Math.Cos(a) * orbitR;
                double py = cy + Math.Sin(a) * orbitR * 0.30;
                // Skip particles that would land inside the event
                // horizon (the squashed disk means a particle can
                // be "inside" the silhouette even at non-horizontal
                // angles, so a real distance check is required).
                double dxc = px - cx, dyx = py - cy;
                if (dxc * dxc + dyx * dyx < ehR * ehR) continue;
                double size = 1.3 + 0.7 * lensBoost;
                var particleBrush = new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(0xFF * lensBoost, 0x70, 0xFF), 0xFF, 0xE0, 0x90));
                particleBrush.Freeze();
                var particlePen = new Pen(new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xBF, 0x3B)), 0.7);
                particlePen.Freeze();
                dc.DrawEllipse(particleBrush, particlePen, new Point(px, py), size, size);
            }

            // ---- 7. "NOVA" wordmark below the black hole ----
            var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            var ft = new FormattedText("NOVA", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, WordmarkBrush, 1.0);
            dc.DrawText(ft, new Point(cx - ft.Width / 2, cy + r * 1.55));
        }
    }
}
