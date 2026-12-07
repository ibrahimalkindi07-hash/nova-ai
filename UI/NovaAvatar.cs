using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Nova.UI
{
    /// <summary>
    /// Every mood Nova's avatar can show. <see cref="Idle"/> through
    /// <see cref="Speaking"/> mirror <c>Core.NovaState</c> and get set
    /// automatically by <see cref="NovaAvatar.BindToNovaState"/>; the rest
    /// are for the agent/orchestrator to call directly — for example, the
    /// autonomous task executor can call <c>SetState(AvatarState.Success)</c>
    /// when a workflow finishes rather than only ever appearing "Active".
    /// </summary>
    public enum AvatarState
    {
        Idle, Listening, Thinking, Speaking,
        Happy, Excited, Sad, Error, Angry, Determined,
        Surprised, Bored, Playful, Success, Warning, Loading
    }

    /// <summary>
    /// The black cube avatar from the reference: a rounded-square body with
    /// two procedural eyes. Every mood is a small set of numbers — how wide
    /// the eyes are, how much they curve, how far apart, what color — rather
    /// than sixteen hand-drawn shapes, so transitions between moods are a
    /// straight numeric blend instead of a geometry morph. That keeps this
    /// cheap: one <see cref="FrameworkElement"/>, one <c>OnRender</c> pass,
    /// no bitmaps, no 3D.
    ///
    /// The eyes are drawn as a single curved stroke each — the same
    /// technique the reference uses for its closed, smiling eyes — with
    /// curvature, tilt, and openness as the three knobs that separate
    /// "happy" from "angry" from "surprised".
    /// </summary>
    public sealed class NovaAvatar : FrameworkElement
    {
        // ------------------------------------------------------------------
        // Expression model
        // ------------------------------------------------------------------

        private readonly struct Expression
        {
            /// <summary>Half-width of each eye stroke, in local units (avatar is drawn on a 200x200 canvas then scaled).</summary>
            public readonly double EyeWidth;
            /// <summary>Vertical arc height. Positive curves upward (content/happy), negative curves downward (sad/angry).</summary>
            public readonly double Curvature;
            /// <summary>Rotation of each eye, in degrees, mirrored across the center line.</summary>
            public readonly double Tilt;
            /// <summary>0 = fully shut, 1 = normal, >1 = wide/surprised. Scales the stroke's vertical presence.</summary>
            public readonly double Openness;
            /// <summary>Distance of each eye from center.</summary>
            public readonly double Spacing;
            /// <summary>Extra vertical drop applied to the whole eye (droopy/sad reads lower).</summary>
            public readonly double VerticalOffset;
            /// <summary>How fast the idle bob/sway plays, in cycles per second. 0 = still.</summary>
            public readonly double MotionSpeed;
            /// <summary>How far the idle bob moves, in local units.</summary>
            public readonly double MotionAmount;
            /// <summary>Eye color for this mood.</summary>
            public readonly Color EyeColor;
            /// <summary>Extra small marks above the eyes — brows. 0 = none, 1 = full (angry/determined).</summary>
            public readonly double BrowIntensity;
            /// <summary>Brow angle: negative = furrowed/angry, positive = raised/surprised.</summary>
            public readonly double BrowAngle;

            public Expression(
                double eyeWidth, double curvature, double tilt, double openness, double spacing,
                double verticalOffset, double motionSpeed, double motionAmount, Color eyeColor,
                double browIntensity = 0, double browAngle = 0)
            {
                EyeWidth = eyeWidth; Curvature = curvature; Tilt = tilt; Openness = openness;
                Spacing = spacing; VerticalOffset = verticalOffset; MotionSpeed = motionSpeed;
                MotionAmount = motionAmount; EyeColor = eyeColor; BrowIntensity = browIntensity; BrowAngle = browAngle;
            }

            public static Expression Lerp(Expression a, Expression b, double t)
            {
                t = Math.Clamp(t, 0, 1);
                double L(double x, double y) => x + (y - x) * t;
                return new Expression(
                    L(a.EyeWidth, b.EyeWidth), L(a.Curvature, b.Curvature), L(a.Tilt, b.Tilt),
                    L(a.Openness, b.Openness), L(a.Spacing, b.Spacing), L(a.VerticalOffset, b.VerticalOffset),
                    L(a.MotionSpeed, b.MotionSpeed), L(a.MotionAmount, b.MotionAmount),
                    MaroonTheme.Lerp(a.EyeColor, b.EyeColor, t), L(a.BrowIntensity, b.BrowIntensity), L(a.BrowAngle, b.BrowAngle));
            }
        }

        private static readonly Color Calm = MaroonTheme.AvatarEye;
        private static readonly Color Warn = MaroonTheme.AvatarEyeError;

        private static readonly Dictionary<AvatarState, Expression> Presets = new()
        {
            [AvatarState.Idle] = new Expression(17, 8, 0, 1.0, 24, 0, 0.5, 1.5, Calm),
            [AvatarState.Listening] = new Expression(16, 3, 0, 1.15, 24, 0, 1.4, 1.0, Calm),
            [AvatarState.Thinking] = new Expression(15, -2, 4, 0.9, 23, -1, 0.9, 1.0, Calm, 0.15, -6),
            [AvatarState.Speaking] = new Expression(17, 6, 0, 1.05, 24, 0, 3.0, 2.2, Calm),
            [AvatarState.Happy] = new Expression(18, 12, 0, 1.0, 25, -1, 0.6, 1.6, Calm),
            [AvatarState.Excited] = new Expression(19, 14, 0, 1.1, 26, -1, 3.5, 3.0, Calm),
            [AvatarState.Sad] = new Expression(15, -10, 8, 0.85, 22, 4, 0.25, 0.6, Color.FromRgb(0xA8, 0xA0, 0x98), 0.3, 18),
            [AvatarState.Error] = new Expression(14, -8, 0, 0.9, 22, 1, 6.0, 1.2, Warn, 0.6, -18),
            [AvatarState.Angry] = new Expression(14, -9, 14, 0.85, 21, 0, 0.4, 0.4, Warn, 0.8, -22),
            [AvatarState.Determined] = new Expression(14, 1, 6, 0.8, 22, 0, 0.3, 0.5, Calm, 0.5, -14),
            [AvatarState.Surprised] = new Expression(20, 0, 0, 1.6, 26, -2, 0.2, 0.4, Calm, 0.4, 20),
            [AvatarState.Bored] = new Expression(16, -1, 0, 0.55, 24, 3, 0.2, 0.4, MaroonTheme.AvatarEyeCalm),
            [AvatarState.Playful] = new Expression(17, 10, -6, 1.05, 25, -1, 2.2, 2.4, Calm),
            [AvatarState.Success] = new Expression(19, 13, 0, 1.0, 25, -1, 0.5, 1.2, Color.FromRgb(0x6E, 0xD9, 0x8E)),
            [AvatarState.Warning] = new Expression(16, -4, 0, 1.0, 23, 0, 2.4, 0.9, Color.FromRgb(0xE0, 0xA8, 0x3F), 0.4, -10),
            [AvatarState.Loading] = new Expression(15, 2, 0, 0.9, 23, 0, 1.0, 0.6, Calm),
        };

        // ------------------------------------------------------------------
        // Instance state
        // ------------------------------------------------------------------

        private Expression _from = Presets[AvatarState.Idle];
        private Expression _to = Presets[AvatarState.Idle];
        private Expression _current = Presets[AvatarState.Idle];
        private double _blendT = 1.0;
        private const double BlendSeconds = 0.4;

        private AvatarState _state = AvatarState.Idle;
        private DateTime _lastFrameUtc;
        private double _clock;              // seconds, drives idle bob / mood motion
        private double _blinkTimer;
        private double _nextBlinkAt = 3.0;
        private double _blinkPhase;         // 0..1, 0 = open
        private readonly Random _rng = new();
        private bool _hooked;

        public AvatarState State => _state;

        public NovaAvatar()
        {
            Width = 220;
            Height = 220;
            SnapsToDevicePixels = true;
            Loaded += (_, _) => Hook();
            Unloaded += (_, _) => Unhook();
        }

        /// <summary>Wires the avatar to Core.NovaStateManager so the six base states track automatically. Call once after construction.</summary>
        public void BindToNovaState()
        {
            Core.NovaStateManager.StateChanged += OnNovaStateChanged;
            OnNovaStateChanged(Core.NovaStateManager.CurrentState);
        }

        public void UnbindFromNovaState() => Core.NovaStateManager.StateChanged -= OnNovaStateChanged;

        private void OnNovaStateChanged(Core.NovaState s)
        {
            var mapped = s switch
            {
                Core.NovaState.Idle => AvatarState.Idle,
                Core.NovaState.Sleep => AvatarState.Bored,
                Core.NovaState.Active => AvatarState.Idle,
                Core.NovaState.Thinking => AvatarState.Thinking,
                Core.NovaState.Listening => AvatarState.Listening,
                Core.NovaState.Speaking => AvatarState.Speaking,
                _ => AvatarState.Idle
            };
            Dispatcher.Invoke(() => SetState(mapped));
        }

        /// <summary>Blends smoothly to a new mood over ~400ms. Safe to call every time an agent event fires — repeated calls to the same state are no-ops.</summary>
        public void SetState(AvatarState newState)
        {
            if (newState == _state) return;
            _state = newState;
            _from = _current;
            _to = Presets[newState];
            _blendT = 0;
        }

        private void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            _lastFrameUtc = DateTime.UtcNow;
            AnimationManager.Register(OnFrame);
        }

        private void Unhook()
        {
            if (!_hooked) return;
            _hooked = false;
            AnimationManager.Unregister(OnFrame);
        }

        private void OnFrame(TimeSpan _)
        {
            var now = DateTime.UtcNow;
            var dt = Math.Min((now - _lastFrameUtc).TotalSeconds, 0.1);
            _lastFrameUtc = now;
            _clock += dt;

            if (_blendT < 1.0)
            {
                _blendT = Math.Min(1.0, _blendT + dt / BlendSeconds);
                _current = Expression.Lerp(_from, _to, EaseOutCubic(_blendT));
            }
            else
            {
                _current = _to;
            }

            // Blink — only while reasonably calm; rapid states (Error/Loading) skip it.
            if (_state != AvatarState.Error && _state != AvatarState.Loading)
            {
                _blinkTimer += dt;
                if (_blinkPhase > 0)
                {
                    _blinkPhase = Math.Max(0, _blinkPhase - dt * 6.0);
                }
                else if (_blinkTimer >= _nextBlinkAt)
                {
                    _blinkTimer = 0;
                    _nextBlinkAt = 2.5 + _rng.NextDouble() * 3.5;
                    _blinkPhase = 1.0;
                }
            }

            InvalidateVisual();
        }

        private static double EaseOutCubic(double t) => 1 - Math.Pow(1 - t, 3);

        // ------------------------------------------------------------------
        // Rendering
        // ------------------------------------------------------------------

        protected override void OnRender(DrawingContext dc)
        {
            var size = Math.Min(ActualWidth, ActualHeight);
            if (size <= 0) size = 220;

            // Draw on a fixed 200x200 canvas, then scale — keeps every
            // number above resolution-independent.
            var scale = size / 200.0;
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushTransform(new TranslateTransform((ActualWidth / scale - 200) / 2, (ActualHeight / scale - 200) / 2));

            var bob = Math.Sin(_clock * _current.MotionSpeed * Math.PI * 2) * _current.MotionAmount;
            dc.PushTransform(new TranslateTransform(0, bob));

            DrawBody(dc);
            DrawSpark(dc);
            DrawBrows(dc);
            DrawEyes(dc);

            dc.Pop(); // bob
            dc.Pop(); // center translate
            dc.Pop(); // scale
        }

        private void DrawBody(DrawingContext dc)
        {
            var rect = new Rect(20, 24, 160, 160);
            var geo = new RectangleGeometry(rect, 30, 30);

            var fill = new LinearGradientBrush(
                MaroonTheme.AvatarBodyLit, MaroonTheme.AvatarBody, new Point(0.2, 0), new Point(0.8, 1));
            dc.DrawGeometry(fill, null, geo);

            // Faint bottom-lit rim so the cube doesn't vanish into the field.
            var rimPen = new Pen(new SolidColorBrush(MaroonTheme.WithAlpha(MaroonTheme.Ember, 0x22)), 1.2);
            dc.DrawGeometry(null, rimPen, geo);

            // Soft top-left highlight — a hint of studio light, not a glow.
            var highlight = new RadialGradientBrush(MaroonTheme.WithAlpha(Colors.White, 0x14), Colors.Transparent)
            {
                Center = new Point(0.28, 0.2),
                GradientOrigin = new Point(0.28, 0.2),
                RadiusX = 0.5,
                RadiusY = 0.4
            };
            dc.PushClip(geo);
            dc.DrawRectangle(highlight, null, rect);
            dc.Pop();
        }

        /// <summary>The small four-point sparkle above the eyes, as in the reference.</summary>
        private void DrawSpark(DrawingContext dc)
        {
            var brush = new SolidColorBrush(MaroonTheme.WithAlpha(Colors.White, 0xE0));
            var center = new Point(100, 55);
            const double big = 8, small = 3;

            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(new Point(center.X, center.Y - big), true, true);
                ctx.LineTo(new Point(center.X + small, center.Y - small), true, false);
                ctx.LineTo(new Point(center.X + big, center.Y), true, false);
                ctx.LineTo(new Point(center.X + small, center.Y + small), true, false);
                ctx.LineTo(new Point(center.X, center.Y + big), true, false);
                ctx.LineTo(new Point(center.X - small, center.Y + small), true, false);
                ctx.LineTo(new Point(center.X - big, center.Y), true, false);
                ctx.LineTo(new Point(center.X - small, center.Y - small), true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(brush, null, geo);
        }

        private void DrawBrows(DrawingContext dc)
        {
            var e = _current;
            if (e.BrowIntensity <= 0.01) return;

            var pen = new Pen(new SolidColorBrush(MaroonTheme.WithAlpha(e.EyeColor, (byte)(0xFF * Math.Min(1, e.BrowIntensity)))), 4)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };

            foreach (var side in new[] { -1, 1 })
            {
                var cx = 100 + side * e.Spacing;
                var cy = 90 - e.VerticalOffset * 0.5;
                var angle = side * e.BrowAngle * Math.PI / 180.0;
                var dx = Math.Cos(angle) * 9;
                var dy = Math.Sin(angle) * 9;
                dc.DrawLine(pen, new Point(cx - dx, cy - dy), new Point(cx + dx, cy + dy));
            }
        }

        private void DrawEyes(DrawingContext dc)
        {
            var e = _current;
            var openness = e.Openness * (1 - _blinkPhase * 0.94);

            foreach (var side in new[] { -1, 1 })
            {
                var cx = 100 + side * e.Spacing;
                var cy = 100 + e.VerticalOffset;
                DrawEye(dc, new Point(cx, cy), e.EyeWidth, e.Curvature * openness, side * e.Tilt, Math.Max(0.06, openness), e.EyeColor);
            }
        }

        /// <summary>
        /// One eye: a single curved, rounded-cap stroke. <paramref name="curvature"/>
        /// bows the stroke up (positive) or down (negative); <paramref name="tilt"/>
        /// rotates the whole eye around its center.
        /// </summary>
        private static void DrawEye(DrawingContext dc, Point center, double halfWidth, double curvature, double tilt, double openness, Color color)
        {
            var start = new Point(center.X - halfWidth, center.Y);
            var end = new Point(center.X + halfWidth, center.Y);
            var control = new Point(center.X, center.Y - curvature);

            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(start, false, false);
                ctx.QuadraticBezierTo(control, end, true, false);
            }
            geo.Freeze();

            var thickness = Math.Max(2.0, 7.5 * Math.Min(1.4, openness));
            var pen = new Pen(new SolidColorBrush(color), thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            pen.Freeze();

            dc.PushTransform(new RotateTransform(tilt, center.X, center.Y));
            dc.DrawGeometry(null, pen, geo);
            dc.Pop();
        }
    }
}
