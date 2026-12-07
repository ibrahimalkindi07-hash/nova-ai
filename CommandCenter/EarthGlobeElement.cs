using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Nova.UI;
using Nova.Utilities;

namespace Nova.CommandCenter
{
    /// <summary>
    /// Nova's central visual: a 2D dotted digital Earth with
    /// latitude/longitude lines, three subtle orbital rings,
    /// and a constellation of connected nodes (services /
    /// tools / agents). Implemented as a single WPF
    /// <see cref="FrameworkElement"/> so it costs one
    /// <c>OnRender</c> pass per frame — no per-particle
    /// visual tree, no per-particle brushes.
    ///
    /// <para>
    /// All coordinates are computed in a virtual 1000×1000
    /// space and then scaled to the actual size at draw time,
    /// so the same scene renders identically at any window
    /// size. Animation comes from <see cref="AnimationManager"/>
    /// (the shared 60fps render loop Nova already uses) — a
    /// single <see cref="Time"/> field drives the rotation
    /// and the connection-line particle flow.
    /// </para>
    /// </summary>
    public sealed class EarthGlobeElement : FrameworkElement
    {
        public EarthGlobeElement()
        {
            ClipToBounds = true;
            IsHitTestVisible = true;
            AnimationManager.Register(OnFrame);
            
            // Enable mouse interaction for node hover/click
            MouseMove += OnMouseMove;
            MouseLeftButtonUp += OnMouseLeftButtonUp;
            MouseLeave += OnMouseLeave;
        }

        private double _time;
        private Point _mousePos;
        private int _hoveredNodeIndex = -1;
        private List<Point> _lastNodePositions = new();
        private double _lastScale = 1.0;
        private Point _lastCenter = new Point(0, 0);
        private double _lastRadius = 0;

        private void OnFrame(TimeSpan delta)
        {
            _time += delta.TotalSeconds * 0.06; // slow rotation
            InvalidateVisual();
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            _mousePos = e.GetPosition(this);
            UpdateHoveredNode();
        }

        private void OnMouseLeave(object sender, MouseEventArgs e)
        {
            _hoveredNodeIndex = -1;
            InvalidateVisual();
        }

        private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            var pos = e.GetPosition(this);
            CheckNodeClick(pos);
        }

        private void UpdateHoveredNode()
        {
            int newHoveredIndex = -1;
            if (_lastNodePositions.Count > 0 && _lastRadius > 0)
            {
                for (int i = 0; i < _lastNodePositions.Count; i++)
                {
                    var nodePos = _lastNodePositions[i];
                    double dx = _mousePos.X - nodePos.X;
                    double dy = _mousePos.Y - nodePos.Y;
                    double dist = Math.Sqrt(dx * dx + dy * dy);
                    double nodeR = 18 * _lastScale;
                    if (dist <= nodeR + 4) // small padding
                    {
                        newHoveredIndex = i;
                        break;
                    }
                }
            }

            if (newHoveredIndex != _hoveredNodeIndex)
            {
                _hoveredNodeIndex = newHoveredIndex;
                InvalidateVisual();
            }
        }

        private void CheckNodeClick(Point pos)
        {
            if (_lastNodePositions.Count > 0 && _lastRadius > 0)
            {
                for (int i = 0; i < _lastNodePositions.Count; i++)
                {
                    var nodePos = _lastNodePositions[i];
                    double dx = pos.X - nodePos.X;
                    double dy = pos.Y - nodePos.Y;
                    double dist = Math.Sqrt(dx * dx + dy * dy);
                    double nodeR = 18 * _lastScale;
                    if (dist <= nodeR + 4)
                    {
                        OnNodeClicked(i);
                        break;
                    }
                }
            }
        }

        private void OnNodeClicked(int nodeIndex)
        {
            var serviceName = _nodes[nodeIndex].ServiceName;
            NovaActivityBus.Publish("GLOBE", $"Node clicked: {serviceName}");
            
            // Trigger appropriate action based on node
            switch (serviceName)
            {
                case "SYSTEM":
                    // Focus system monitor
                    break;
                case "VISION":
                    // Could trigger screen capture
                    break;
                case "AI":
                    // Could open AI chat
                    break;
                case "MEMORY":
                    // Focus memory section
                    break;
                case "WEB":
                    // Could open web research
                    break;
                case "TERMINAL":
                    // Could open terminal
                    break;
                case "MUSIC":
                    // Toggle Spotify
                    break;
                case "CODE":
                    // Could open code tools
                    break;
                case "VOICE":
                    // Toggle voice
                    break;
                case "BROWSER":
                    // Could open browser
                    break;
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            double cx = w / 2, cy = h / 2;
            double scale = Math.Min(w, h) / 1000.0;
            double r = 280 * scale; // globe radius

            // ---- background subtle radial glow ----
            var glow = new RadialGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(0x40, 0x4D, 0xD0, 0xE1), 0.0),
                    new GradientStop(Color.FromArgb(0x00, 0x4D, 0xD0, 0xE1), 1.0)
                })
            { GradientOrigin = new Point(0.5, 0.5), Center = new Point(0.5, 0.5) };
            dc.DrawEllipse(glow, null, new Point(cx, cy), r * 1.4, r * 1.4);

            // ---- back orbital ring (faintest) ----
            DrawOrbit(dc, cx, cy, r, 1.55, 0.35, 0x20, _time * 0.3);
            // ---- mid orbital ring ----
            DrawOrbit(dc, cx, cy, r, 1.30, 0.55, 0x40, -_time * 0.4);
            // ---- front orbital ring (brightest) ----
            DrawOrbit(dc, cx, cy, r, 1.15, 0.75, 0x60, _time * 0.5);

            // ---- globe body: dotted sphere (back hemisphere slightly dimmer) ----
            DrawDottedGlobe(dc, cx, cy, r, _time);

            // ---- central Nova core logo ----
            DrawNovaCore(dc, cx, cy, 18 * scale);

            // ---- connection lines + nodes ----
            DrawNodes(dc, cx, cy, r, scale);
        }

        // ---- dotted globe ----

        private static readonly (double Lat, double Lon)[] _spherePoints = BuildFibonacciSphere(1200);

        private static (double Lat, double Lon)[] BuildFibonacciSphere(int n)
        {
            var pts = new (double, double)[n];
            double phi = Math.PI * (3 - Math.Sqrt(5));
            for (int i = 0; i < n; i++)
            {
                double y = 1 - (i / (double)(n - 1)) * 2;
                double r = Math.Sqrt(1 - y * y);
                double theta = phi * i;
                double x = Math.Cos(theta) * r;
                double z = Math.Sin(theta) * r;
                // (x,y,z) on unit sphere → lat/lon
                double lat = Math.Asin(y);
                double lon = Math.Atan2(z, x);
                pts[i] = (lat, lon);
            }
            return pts;
        }

        private void DrawDottedGlobe(DrawingContext dc, double cx, double cy, double r, double rot)
        {
            // Pre-build a small set of brushes to avoid per-point allocations.
            var dotLight = new SolidColorBrush(Color.FromArgb(0xFF, 0xE0, 0xF7, 0xFA));
            var dotMid = new SolidColorBrush(Color.FromArgb(0xC0, 0x9C, 0xD8, 0xE3));
            var dotDark = new SolidColorBrush(Color.FromArgb(0x60, 0x4D, 0x80, 0xA0));
            dotLight.Freeze(); dotMid.Freeze(); dotDark.Freeze();

            double dotR = Math.Max(1.0, r * 0.012);
            double cosRot = Math.Cos(rot), sinRot = Math.Sin(rot);
            for (int i = 0; i < _spherePoints.Length; i++)
            {
                var (lat, lon) = _spherePoints[i];
                double lonR = lon + rot;
                // 3D → 2D orthographic projection
                double x3 = Math.Cos(lat) * Math.Cos(lonR);
                double y3 = Math.Sin(lat);
                double z3 = Math.Cos(lat) * Math.Sin(lonR);
                // depth shading — z3 = +1 facing camera, -1 away
                byte alpha = (byte)Math.Clamp(60 + z3 * 100, 30, 220);
                Brush brush = alpha > 200 ? dotLight : (alpha > 130 ? dotMid : dotDark);
                var pt = new Point(cx + x3 * r, cy - y3 * r);
                dc.DrawEllipse(brush, null, pt, dotR, dotR);
            }

            // Latitude lines (parallels) — render as faint ellipses.
            var latBrush = new SolidColorBrush(Color.FromArgb(0x30, 0x9C, 0xD8, 0xE3));
            latBrush.Freeze();
            var pen = new Pen(latBrush, 0.7);
            pen.Freeze();
            for (int latDeg = -60; latDeg <= 60; latDeg += 30)
            {
                double lat = latDeg * Math.PI / 180.0;
                double w2 = r * Math.Cos(lat);
                double h2 = r * Math.Sin(lat);
                if (h2 <= 0.5) continue;
                dc.DrawEllipse(null, pen, new Point(cx, cy), w2, h2);
            }
            // Longitude lines (meridians) — faint vertical ellipses.
            for (int lonDeg = 0; lonDeg < 180; lonDeg += 30)
            {
                double lonR = lonDeg * Math.PI / 180.0 + rot;
                double w2 = r * Math.Abs(Math.Cos(lonR));
                double h2 = r;
                if (w2 < 0.5) continue;
                dc.DrawEllipse(null, pen, new Point(cx, cy), w2, h2);
            }

            // Outer rim (subtle highlight).
            var rim = new Pen(new SolidColorBrush(Color.FromArgb(0x60, 0x4D, 0xD0, 0xE1)), 1.0);
            rim.Freeze();
            dc.DrawEllipse(null, rim, new Point(cx, cy), r, r);
        }

        // ---- orbital rings ----

        private void DrawOrbit(DrawingContext dc, double cx, double cy, double r, double scaleX, double alphaFrac, double ringAlpha, double phase)
        {
            double w2 = r * scaleX, h2 = r * 0.32;
            var brush = new SolidColorBrush(Color.FromArgb((byte)(0xFF * alphaFrac), 0x9C, 0xD8, 0xE3));
            brush.Freeze();
            var pen = new Pen(brush, 1.0);
            pen.Freeze();
            // Tilt the orbit slightly for visual interest.
            dc.PushTransform(new RotateTransform(-20, cx, cy));
            dc.DrawEllipse(null, pen, new Point(cx, cy), w2, h2);

            // A single moving particle on the orbit to suggest traffic.
            double a = phase;
            double px = cx + Math.Cos(a) * w2;
            double py = cy + Math.Sin(a) * h2;
            var pBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0xE0, 0xF7, 0xFA));
            pBrush.Freeze();
            dc.DrawEllipse(pBrush, null, new Point(px, py), 3, 3);
            dc.Pop();
        }

        // ---- central Nova core logo (the "N" inside a circle) ----

        private void DrawNovaCore(DrawingContext dc, double cx, double cy, double r)
        {
            // Breathing pulse animation
            double pulse = Math.Sin(_time * 1.5) * 0.08 + 0.92;
            double pulseR = r * pulse;

            // ---- Outer atmospheric glow ----
            var outerGlow = new RadialGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(0x30, 0x4D, 0xD0, 0xE1), 0.0),
                    new GradientStop(Color.FromArgb(0x10, 0x4D, 0xD0, 0xE1), 0.4),
                    new GradientStop(Color.FromArgb(0x00, 0x4D, 0xD0, 0xE1), 1.0)
                })
            { GradientOrigin = new Point(0.5, 0.5), Center = new Point(0.5, 0.5) };
            dc.DrawEllipse(outerGlow, null, new Point(cx, cy), r * 1.3, r * 1.3);

            // ---- Inner energy field ----
            var innerGlow = new RadialGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(0x60, 0x4D, 0xD0, 0xE1), 0.0),
                    new GradientStop(Color.FromArgb(0x20, 0x4D, 0xD0, 0xE1), 0.6),
                    new GradientStop(Color.FromArgb(0x00, 0x4D, 0xD0, 0xE1), 1.0)
                })
            { GradientOrigin = new Point(0.5, 0.5), Center = new Point(0.5, 0.5) };
            dc.DrawEllipse(innerGlow, null, new Point(cx, cy), r * 1.1, r * 1.1);

            // ---- Core energy field ----
            var coreField = new RadialGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(0x80, 0x4D, 0xD0, 0xE1), 0.0),
                    new GradientStop(Color.FromArgb(0x30, 0x4D, 0xD0, 0xE1), 0.5),
                    new GradientStop(Color.FromArgb(0x00, 0x4D, 0xD0, 0xE1), 1.0)
                });
            dc.DrawEllipse(coreField, null, new Point(cx, cy), r, r);

            // ---- Outer ring ----
            var ring = new SolidColorBrush(Color.FromArgb(0xFF, 0x4D, 0xD0, 0xE1));
            ring.Freeze();
            var ringPen = new Pen(ring, 2.0);
            ringPen.Freeze();
            dc.DrawEllipse(null, ringPen, new Point(cx, cy), r, r);

            // ---- Inner pulse ring (breathing) ----
            double pulseRingR = r * 0.85 * pulse;
            var pulseRingPen = new Pen(new SolidColorBrush(Color.FromArgb(0x80, 0xE0, 0xF7, 0xFA)), 1.0);
            pulseRingPen.Freeze();
            dc.DrawEllipse(null, pulseRingPen, new Point(cx, cy), pulseRingR, pulseRingR);

            // ---- Stylized N path ----
            var nBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0xE0, 0xF7, 0xFA));
            nBrush.Freeze();
            var geom = new StreamGeometry();
            using (var ctx = geom.Open())
            {
                double left = cx - r * 0.45, right = cx + r * 0.45, top = cy - r * 0.5, bottom = cy + r * 0.5;
                ctx.BeginFigure(new Point(left, bottom), true, false);
                ctx.LineTo(new Point(left, top), true, false);
                ctx.LineTo(new Point(right, bottom), true, false);
                ctx.LineTo(new Point(right, top), true, false);
            }
            geom.Freeze();
            var nPen = new Pen(nBrush, 1.8)
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            nPen.Freeze();
            dc.DrawGeometry(null, nPen, geom);

            // ---- Central energy particle ----
            var coreParticle = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));
            coreParticle.Freeze();
            dc.DrawEllipse(coreParticle, null, new Point(cx, cy), 3 * pulse, 3 * pulse);

            // ---- Orbiting energy particles ----
            for (int i = 0; i < 4; i++)
            {
                double angle = _time * 2.0 + i * Math.PI / 2;
                double orbitR = r * 1.2;
                double px = cx + Math.Cos(angle) * orbitR;
                double py = cy + Math.Sin(angle) * orbitR;
                var particleBrush = new SolidColorBrush(Color.FromArgb(0x80, 0xE0, 0xF7, 0xFA));
                particleBrush.Freeze();
                dc.DrawEllipse(particleBrush, null, new Point(px, py), 2.5, 2.5);
            }
        }

        // ---- nodes around the globe ----

        // Angles in radians, distance multiplier relative to globe radius.
        private static readonly (double Angle, double Dist, string ServiceName)[] _nodes = new[]
        {
            (-2.00, 1.20, "SYSTEM"),      // System Monitor
            (-1.25, 1.28, "VISION"),      // Screen Analysis
            (-0.45, 1.35, "AI"),          // AI/Reasoning
            ( 0.35, 1.35, "MEMORY"),      // Memory
            ( 1.10, 1.30, "WEB"),         // Web Research
            ( 1.80, 1.25, "TERMINAL"),    // Terminal/Automation
            ( 2.45, 1.22, "MUSIC"),       // Spotify/Music
            (-2.55, 1.22, "CODE"),        // Code/Development
            (-3.00, 1.15, "VOICE"),       // Voice
            ( 2.95, 1.15, "BROWSER"),     // Browser Control
        };

        private void DrawNodes(DrawingContext dc, double cx, double cy, double r, double scale)
        {
            var pts = new List<Point>(_nodes.Length);
            for (int i = 0; i < _nodes.Length; i++)
            {
                var (angle, dist, _) = _nodes[i];
                double nx = cx + Math.Cos(angle) * r * dist;
                double ny = cy + Math.Sin(angle) * r * dist;
                pts.Add(new Point(nx, ny));
            }

            // Store for hit testing
            _lastNodePositions = pts;
            _lastScale = scale;
            _lastCenter = new Point(cx, cy);
            _lastRadius = r;

            // Connection lines: each node connects to the center, plus a
            // few cross-connections to convey a network.
            var lineBrush = new SolidColorBrush(Color.FromArgb(0x55, 0x4D, 0xD0, 0xE1));
            lineBrush.Freeze();
            var linePen = new Pen(lineBrush, 1.0);
            linePen.Freeze();
            for (int i = 0; i < pts.Count; i++)
            {
                DrawCurvedConnection(dc, new Point(cx, cy), pts[i], linePen);
            }
            // A few cross-connections (network feel).
            int[] crossA = { 0, 1, 2, 3, 4, 5 };
            int[] crossB = { 2, 3, 4, 5, 6, 7 };
            for (int i = 0; i < crossA.Length; i++)
            {
                DrawCurvedConnection(dc, pts[crossA[i]], pts[crossB[i]], linePen);
            }

            // Particle dots traveling along the lines.
            for (int i = 0; i < pts.Count; i++)
            {
                double t = (_time * 0.3 + i * 0.13) % 1.0;
                var p = LerpPoint(new Point(cx, cy), pts[i], t);
                var dot = new SolidColorBrush(Color.FromArgb(0xC0, 0xE0, 0xF7, 0xFA));
                dot.Freeze();
                dc.DrawEllipse(dot, null, p, 1.8, 1.8);
            }

            // Node badges.
            var nodeBg = new SolidColorBrush(Color.FromArgb(0xCC, 0x14, 0x1B, 0x22));
            nodeBg.Freeze();
            var nodeBorder = new Pen(new SolidColorBrush(Color.FromArgb(0xFF, 0x4D, 0xD0, 0xE1)), 1.0);
            nodeBorder.Freeze();
            double nodeR = 18 * scale;
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                bool isHovered = i == _hoveredNodeIndex;
                var bg = isHovered ? new SolidColorBrush(Color.FromArgb(0xFF, 0x1A, 0x2C, 0x36)) : nodeBg;
                bg.Freeze();
                var border = isHovered ? new Pen(new SolidColorBrush(Color.FromArgb(0xFF, 0xE0, 0xF7, 0xFA)), 2.0) : nodeBorder;
                border.Freeze();
                dc.DrawEllipse(bg, border, p, nodeR + (isHovered ? 2 : 0), nodeR + (isHovered ? 2 : 0));
                DrawNodeGlyph(dc, p, nodeR * 0.7, i, isHovered);
            }

            // Render hover tooltip
            if (_hoveredNodeIndex >= 0 && _hoveredNodeIndex < _nodes.Length)
            {
                RenderNodeTooltip(dc, pts[_hoveredNodeIndex], _nodes[_hoveredNodeIndex].ServiceName, nodeR);
            }
        }

        private static void DrawCurvedConnection(DrawingContext dc, Point a, Point b, Pen pen)
        {
            // Quadratic bezier with a midpoint offset perpendicular to the
            // line, so the curve arcs slightly outward — gives the
            // network an "orbit" feel rather than straight lines.
            var mid = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1) len = 1;
            var perp = new Point(-dy / len, dx / len);
            double curveAmount = Math.Min(40, len * 0.18);
            var ctrl = new Point(mid.X + perp.X * curveAmount, mid.Y + perp.Y * curveAmount);
            var geom = new StreamGeometry();
            using (var ctx = geom.Open())
            {
                ctx.BeginFigure(a, false, false);
                ctx.QuadraticBezierTo(ctrl, b, true, false);
            }
            geom.Freeze();
            dc.DrawGeometry(null, pen, geom);
        }

        private static Point LerpPoint(Point a, Point b, double t)
        {
            // Linear interp on a quadratic bezier (close enough for visual particles).
            double u = 1 - t;
            double x = u * u * a.X + 2 * u * t * (a.X + (b.X - a.X) * 0.5) + t * t * b.X;
            double y = u * u * a.Y + 2 * u * t * (a.Y + (b.Y - a.Y) * 0.5) + t * t * b.Y;
            return new Point(x, y);
        }

        private void DrawNodeGlyph(DrawingContext dc, Point center, double size, int index, bool isHovered = false)
        {
            var serviceName = _nodes[index].ServiceName;
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(0xFF, 0xE0, 0xF7, 0xFA)), 1.2);
            pen.Freeze();
            switch (serviceName)
            {
                case "SYSTEM": // System Monitor: rounded rectangle with bars
                    dc.DrawRoundedRectangle(null, pen, new Rect(center.X - size, center.Y - size * 0.7, size * 2, size * 1.4), 2, 2);
                    dc.DrawLine(pen, new Point(center.X - size * 0.5, center.Y - size * 0.3), new Point(center.X - size * 0.5, center.Y + size * 0.3));
                    dc.DrawLine(pen, new Point(center.X, center.Y - size * 0.5), new Point(center.X, center.Y + size * 0.5));
                    dc.DrawLine(pen, new Point(center.X + size * 0.5, center.Y - size * 0.2), new Point(center.X + size * 0.5, center.Y + size * 0.2));
                    break;
                case "VISION": // Vision: eye shape
                    dc.DrawEllipse(null, pen, center, size * 0.9, size * 0.55);
                    dc.DrawEllipse(null, pen, center, size * 0.4, size * 0.35);
                    break;
                case "AI": // AI: neural network nodes
                    dc.DrawEllipse(null, pen, center, size * 0.35, size * 0.35);
                    dc.DrawEllipse(null, pen, new Point(center.X - size * 0.7, center.Y - size * 0.5), size * 0.25, size * 0.25);
                    dc.DrawEllipse(null, pen, new Point(center.X + size * 0.7, center.Y - size * 0.5), size * 0.25, size * 0.25);
                    dc.DrawEllipse(null, pen, new Point(center.X - size * 0.7, center.Y + size * 0.5), size * 0.25, size * 0.25);
                    dc.DrawEllipse(null, pen, new Point(center.X + size * 0.7, center.Y + size * 0.5), size * 0.25, size * 0.25);
                    dc.DrawEllipse(null, pen, new Point(center.X, center.Y), size * 0.35, size * 0.35);
                    dc.DrawLine(pen, new Point(center.X, center.Y - size * 0.35), new Point(center.X - size * 0.7, center.Y - size * 0.5));
                    dc.DrawLine(pen, new Point(center.X, center.Y - size * 0.35), new Point(center.X + size * 0.7, center.Y - size * 0.5));
                    dc.DrawLine(pen, new Point(center.X, center.Y + size * 0.35), new Point(center.X - size * 0.7, center.Y + size * 0.5));
                    dc.DrawLine(pen, new Point(center.X, center.Y + size * 0.35), new Point(center.X + size * 0.7, center.Y + size * 0.5));
                    break;
                case "MEMORY": // Memory: stacked layers
                    dc.DrawRoundedRectangle(null, pen, new Rect(center.X - size, center.Y - size * 0.8, size * 2, size * 0.5), 1, 1);
                    dc.DrawRoundedRectangle(null, pen, new Rect(center.X - size, center.Y - size * 0.2, size * 2, size * 0.5), 1, 1);
                    dc.DrawRoundedRectangle(null, pen, new Rect(center.X - size, center.Y + size * 0.4, size * 2, size * 0.5), 1, 1);
                    break;
                case "WEB": // Web: globe with connections
                    dc.DrawEllipse(null, pen, center, size * 0.8, size * 0.8);
                    dc.DrawLine(pen, new Point(center.X - size, center.Y), new Point(center.X + size, center.Y));
                    dc.DrawLine(pen, new Point(center.X, center.Y - size), new Point(center.X, center.Y + size));
                    dc.DrawLine(pen, new Point(center.X - size * 0.7, center.Y - size * 0.7), new Point(center.X + size * 0.7, center.Y + size * 0.7));
                    dc.DrawLine(pen, new Point(center.X + size * 0.7, center.Y - size * 0.7), new Point(center.X - size * 0.7, center.Y + size * 0.7));
                    break;
                case "TERMINAL": // Terminal: rectangle with prompt
                    dc.DrawRectangle(null, pen, new Rect(center.X - size * 0.85, center.Y - size * 0.6, size * 1.7, size * 1.2));
                    dc.DrawLine(pen, new Point(center.X - size * 0.6, center.Y), new Point(center.X - size * 0.3, center.Y + size * 0.3));
                    dc.DrawLine(pen, new Point(center.X - size * 0.6, center.Y), new Point(center.X - size * 0.3, center.Y - size * 0.3));
                    dc.DrawLine(pen, new Point(center.X - size * 0.3, center.Y + size * 0.3), new Point(center.X + size * 0.4, center.Y + size * 0.3));
                    break;
                case "MUSIC": // Music: note
                    dc.DrawEllipse(null, pen, new Point(center.X - size * 0.3, center.Y + size * 0.3), size * 0.3, size * 0.25);
                    dc.DrawLine(pen, new Point(center.X - size * 0.05, center.Y + size * 0.3), new Point(center.X - size * 0.05, center.Y - size * 0.6));
                    dc.DrawLine(pen, new Point(center.X - size * 0.05, center.Y - size * 0.6), new Point(center.X + size * 0.4, center.Y - size * 0.8));
                    dc.DrawEllipse(null, pen, new Point(center.X + size * 0.4, center.Y - size * 0.7), size * 0.3, size * 0.25);
                    break;
                case "CODE": // Code: angle brackets
                    dc.DrawLine(pen, new Point(center.X - size * 0.4, center.Y - size * 0.4), new Point(center.X - size * 0.7, center.Y));
                    dc.DrawLine(pen, new Point(center.X - size * 0.7, center.Y), new Point(center.X - size * 0.4, center.Y + size * 0.4));
                    dc.DrawLine(pen, new Point(center.X + size * 0.4, center.Y - size * 0.4), new Point(center.X + size * 0.7, center.Y));
                    dc.DrawLine(pen, new Point(center.X + size * 0.7, center.Y), new Point(center.X + size * 0.4, center.Y + size * 0.4));
                    break;
                case "VOICE": // Voice: microphone
                    dc.DrawRoundedRectangle(null, pen, new Rect(center.X - size * 0.4, center.Y - size * 0.7, size * 0.8, size * 1.0), 2, 2);
                    dc.DrawLine(pen, new Point(center.X, center.Y + size * 0.1), new Point(center.X, center.Y + size * 0.6));
                    dc.DrawEllipse(null, pen, new Point(center.X, center.Y + size * 0.8), size * 0.2, size * 0.15);
                    break;
                case "BROWSER": // Browser: window with tabs
                    dc.DrawRoundedRectangle(null, pen, new Rect(center.X - size * 0.85, center.Y - size * 0.7, size * 1.7, size * 1.0), 2, 2);
                    dc.DrawRoundedRectangle(null, pen, new Rect(center.X - size * 0.7, center.Y - size * 0.5, size * 0.8, size * 0.2), 1, 1);
                    dc.DrawRoundedRectangle(null, pen, new Rect(center.X + size * 0.1, center.Y - size * 0.5, size * 0.8, size * 0.2), 1, 1);
                    break;
            }
        }

        private void RenderNodeTooltip(DrawingContext dc, Point nodePos, string serviceName, double nodeR)
        {
            var tipX = nodePos.X + nodeR + 8;
            var tipY = nodePos.Y - 20;
            
            var serviceInfo = GetServiceInfo(serviceName);
            var lines = new[]
            {
                serviceName,
                $"Status: {serviceInfo.Status}",
                $"Purpose: {serviceInfo.Purpose}",
                $"Provider: {serviceInfo.Provider}"
            };

            var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            var headerBrush = new SolidColorBrush(Color.FromRgb(0xE0, 0xF7, 0xFA));
            headerBrush.Freeze();
            var bodyBrush = new SolidColorBrush(Color.FromRgb(0x9C, 0xA8, 0xB4));
            bodyBrush.Freeze();

            double maxWidth = 0;
            var formattedLines = new List<FormattedText>();
            for (int i = 0; i < lines.Length; i++)
            {
                var brush = i == 0 ? headerBrush : bodyBrush;
                var size = i == 0 ? 11 : 9;
                var weight = i == 0 ? FontWeights.SemiBold : FontWeights.Normal;
                var ft = new FormattedText(lines[i], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, brush, 1.0);
                formattedLines.Add(ft);
                if (ft.Width > maxWidth) maxWidth = ft.Width;
            }

            double padding = 12;
            double lineHeight = 16;
            double tooltipWidth = maxWidth + padding * 2;
            double tooltipHeight = lines.Length * lineHeight + padding;
            
            // Position tooltip to stay within bounds
            double finalTipX = tipX;
            double finalTipY = tipY - tooltipHeight;
            if (finalTipX + tooltipWidth > ActualWidth - 8) finalTipX = ActualWidth - tooltipWidth - 8;
            if (finalTipY < 8) finalTipY = 8;

            var bgBrush = new SolidColorBrush(Color.FromArgb(0xF0, 0x0A, 0x0E, 0x14));
            bgBrush.Freeze();
            var borderPen = new Pen(new SolidColorBrush(Color.FromArgb(0xFF, 0x4D, 0xD0, 0xE1)), 1.0);
            borderPen.Freeze();

            var tooltipRect = new Rect(finalTipX, finalTipY, tooltipWidth, tooltipHeight);
            dc.DrawRoundedRectangle(bgBrush, borderPen, tooltipRect, 4, 4);

            double y = finalTipY + padding / 2;
            foreach (var ft in formattedLines)
            {
                dc.DrawText(ft, new Point(finalTipX + padding, y));
                y += lineHeight;
            }
        }

        private (string Status, string Purpose, string Provider) GetServiceInfo(string serviceName)
        {
            return serviceName switch
            {
                "SYSTEM" => ("READY", "System monitoring & telemetry", "SystemMonitorService"),
                "VISION" => ("READY", "Screen awareness & visual analysis", "ScreenAnalysisService"),
                "AI" => ("CONNECTED", "AI reasoning & orchestration", "AiRouter + ModelRegistry"),
                "MEMORY" => ("ACTIVE", "Long-term memory & retrieval", "MemoryStore + RelevantMemoryRetriever"),
                "WEB" => ("READY", "Web research & browsing", "WebResearchPipeline"),
                "TERMINAL" => ("READY", "Terminal & automation", "AutomationEngine + PC Commands"),
                "MUSIC" => ("STANDBY", "Spotify playback control", "SpotifyPlayerService"),
                "CODE" => ("READY", "Code analysis & generation", "OpenAiCodingProvider"),
                "VOICE" => ("IDLE", "Speech recognition & synthesis", "WindowsSpeechToText + TTS"),
                "BROWSER" => ("READY", "Browser automation & control", "BrowserLauncher + GUIAutomation"),
                _ => ("UNKNOWN", "Unknown service", "Unknown")
            };
        }
    }
}
