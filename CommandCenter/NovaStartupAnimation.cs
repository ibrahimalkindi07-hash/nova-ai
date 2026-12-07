using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Nova.UI;
using Nova.Utilities;

namespace Nova.CommandCenter
{
    /// <summary>
    /// Cinematic Nova startup animation sequence.
    /// Plays a 10-step cinematic sequence on startup, then transitions to the main UI.
    /// </summary>
    public sealed class NovaStartupAnimation : FrameworkElement
    {
        private enum StartupPhase
        {
            DarkGrid,           // Step 1: Dark screen with dot grid
            DotIllumination,    // Step 2: Dots illuminate in spreading wave
            Convergence,        // Step 3: Dots send light to center
            ConvergencePeak,    // Step 4: Points converge at center
            CoreFormation,      // Step 5: Nova core sphere forms
            CoreBrightening,    // Step 6: Core brightens
            LogoAppearance,     // Step 7: NOVA logo appears
            CorePulse,          // Step 8: Core pulse
            UIEmergence,        // Step 9: UI elements emerge
            IdleReady           // Step 10: Idle ready state
        }

        private StartupPhase _currentPhase = StartupPhase.DarkGrid;
        private double _phaseProgress = 0.0; // 0.0 to 1.0 within current phase
        private double _totalProgress = 0.0; // 0.0 to 1.0 overall
        private readonly DispatcherTimer _timer;
        private readonly Action _onComplete;
        private readonly List<ConvergingDot> _convergingDots = new List<ConvergingDot>();
        private double _time;
        private int _currentPhaseIndex = 0;
        private readonly double[] _phaseDurations = 
        {
            0.5,   // DarkGrid - 0.5s
            1.5,   // DotIllumination - 1.5s
            1.5,   // Convergence - 1.5s
            1.0,   // ConvergencePeak - 1.0s
            1.5,   // CoreFormation - 1.5s
            0.8,   // CoreBrightening - 0.8s
            1.0,   // LogoAppearance - 1.0s
            0.8,   // CorePulse - 0.8s
            1.2,   // UIEmergence - 1.2s
            0.5    // IdleReady - 0.5s
        };

        private readonly DotGridBackground _dotGrid;
        private readonly List<ConvergingDot> _particles = new List<ConvergingDot>();

        public event Action? Completed;

        public NovaStartupAnimation(Action onComplete)
        {
            _onComplete = onComplete;
            ClipToBounds = true;
            IsHitTestVisible = false;

            // Create the base dot grid
            _dotGrid = new DotGridBackground();
            _dotGrid.Start();

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) }; // ~60fps
            _timer.Tick += OnTick;

            // Initialize converging particles
            InitializeParticles();
        }

        private void InitializeParticles()
        {
            _particles.Clear();
            var random = new Random(42);
            int particleCount = 200;

            for (int i = 0; i < particleCount; i++)
            {
                double angle = random.NextDouble() * Math.PI * 2;
                double radius = 100 + random.NextDouble() * 400; // Start from outer area
                double speed = 0.5 + random.NextDouble() * 1.5;

                _particles.Add(new ConvergingDot
                {
                    Angle = angle,
                    StartRadius = radius,
                    CurrentRadius = radius,
                    Speed = speed,
                    Phase = random.NextDouble() * Math.PI * 2,
                    Brightness = 0.3 + random.NextDouble() * 0.7
                });
            }
        }

        public void Start()
        {
            _timer.Start();
        }

        public void Stop()
        {
            _timer.Stop();
        }

        private void OnTick(object? sender, EventArgs e)
        {
            _time += 0.016; // ~60fps

            // Update phase progress
            double totalDuration = 0;
            for (int i = 0; i < _phaseDurations.Length; i++)
            {
                totalDuration += _phaseDurations[i];
            }

            double elapsed = 0;
            for (int i = 0; i < _phaseDurations.Length; i++)
            {
                elapsed += _phaseDurations[i];
                if (_time <= elapsed)
                {
                    _currentPhase = (StartupPhase)i;
                    _phaseProgress = (_time - (elapsed - _phaseDurations[i])) / _phaseDurations[i];
                    _currentPhaseIndex = i;
                    break;
                }
            }

            _totalProgress = _time / totalDuration;

            // Update particle positions
            UpdateParticles();

            // Trigger completion
            if (_time >= totalDuration && _currentPhase == StartupPhase.IdleReady)
            {
                _timer.Stop();
                Completed?.Invoke();
            }

            InvalidateVisual();
        }

        private void UpdateParticles()
        {
            Point center = new Point(ActualWidth / 2, ActualHeight / 2);

            for (int i = 0; i < _particles.Count; i++)
            {
                var particle = _particles[i];
                if (_currentPhaseIndex >= 2 && _currentPhaseIndex <= 4) // Convergence phases
                {
                    // Move toward center
                    double targetRadius = 0;
                    if (_currentPhaseIndex == 4) targetRadius = 150; // Core formation
                    else if (_currentPhaseIndex == 3) targetRadius = 50; // Peak convergence

                    particle.CurrentRadius = Math.Max(targetRadius, particle.CurrentRadius - particle.Speed * 2);
                }

                particle.Angle += 0.01 * particle.Speed;
                particle.X = center.X + Math.Cos(particle.Angle) * particle.CurrentRadius;
                particle.Y = center.Y + Math.Sin(particle.Angle) * particle.CurrentRadius;

                _particles[i] = particle; // Update the struct in the list
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;

            Point center = new Point(w / 2, h / 2);

            // Ensure dot grid is sized correctly
            _dotGrid.Width = w;
            _dotGrid.Height = h;
            _dotGrid.Measure(new Size(w, h));
            _dotGrid.Arrange(new Rect(0, 0, w, h));

            // Always render the base dot grid
            _dotGrid.Render(dc);

            // Render based on current phase
            switch (_currentPhase)
            {
                case StartupPhase.DarkGrid:
                    RenderDarkGridPhase(dc);
                    break;
                case StartupPhase.DotIllumination:
                    RenderDotIlluminationPhase(dc);
                    break;
                case StartupPhase.Convergence:
                    RenderConvergencePhase(dc);
                    break;
                case StartupPhase.ConvergencePeak:
                    RenderConvergencePeakPhase(dc);
                    break;
                case StartupPhase.CoreFormation:
                    RenderCoreFormationPhase(dc);
                    break;
                case StartupPhase.CoreBrightening:
                    RenderCoreBrighteningPhase(dc);
                    break;
                case StartupPhase.LogoAppearance:
                    RenderLogoAppearancePhase(dc);
                    break;
                case StartupPhase.CorePulse:
                    RenderCorePulsePhase(dc);
                    break;
                case StartupPhase.UIEmergence:
                    RenderUIEmergencePhase(dc);
                    break;
                case StartupPhase.IdleReady:
                    RenderIdleReadyPhase(dc);
                    break;
            }
        }

        private void RenderDarkGridPhase(DrawingContext dc)
        {
            // Just the base dot grid - already rendered
        }

        private void RenderDotIlluminationPhase(DrawingContext dc)
        {
            // Dots illuminate in a spreading wave from center
            Point center = new Point(ActualWidth / 2, ActualHeight / 2);
            double waveRadius = _phaseProgress * Math.Max(ActualWidth, ActualHeight) * 0.7;

            // The dot grid already handles illumination via its internal animation
        }

        private void RenderConvergencePhase(DrawingContext dc)
        {
            // Render converging particles
            foreach (var particle in _particles)
            {
                var brush = new SolidColorBrush(Color.FromArgb(
                    (byte)(particle.Brightness * 200), 0xE0, 0xF7, 0xFA));
                brush.Freeze();
                dc.DrawEllipse(brush, null, new Point(particle.X, particle.Y), 2, 2);
            }
        }

        private void RenderConvergencePeakPhase(DrawingContext dc)
        {
            RenderConvergencePhase(dc);
            // Bright flash at center
            var flashBrush = new SolidColorBrush(Color.FromArgb(
                (byte)(_phaseProgress * 100), 0xE0, 0xF7, 0xFA));
            flashBrush.Freeze();
            dc.DrawEllipse(flashBrush, null, 
                new Point(ActualWidth / 2, ActualHeight / 2), 
                50 * _phaseProgress, 50 * _phaseProgress);
        }

        private void RenderCoreFormationPhase(DrawingContext dc)
        {
            RenderConvergencePhase(dc);

            // Draw forming core
            Point center = new Point(ActualWidth / 2, ActualHeight / 2);
            double coreRadius = 180 * _phaseProgress;

            var coreGlow = new RadialGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(0x80, 0x4D, 0xD0, 0xE1), 0.0),
                    new GradientStop(Color.FromArgb(0x00, 0x4D, 0xD0, 0xE1), 1.0)
                });
            dc.DrawEllipse(coreGlow, null, new Point(ActualWidth / 2, ActualHeight / 2), coreRadius * 1.5, coreRadius * 1.5);

            // Core ring
            var ringPen = new Pen(new SolidColorBrush(Color.FromArgb(0xFF, 0x4D, 0xD0, 0xE1)), 2);
            ringPen.Freeze();
            dc.DrawEllipse(null, ringPen, center, coreRadius, coreRadius);

            // Central N logo forming
            DrawNovaCore(dc, center.X, center.Y, coreRadius * 0.6);
        }

        private void RenderCoreBrighteningPhase(DrawingContext dc)
        {
            RenderCoreFormationPhase(dc);

            // Brighten
            double brightness = 1.0 + _phaseProgress * 0.5;
            var brightBrush = new SolidColorBrush(Color.FromArgb(
                (byte)(100 * _phaseProgress), 0xFF, 0xFF, 0xFF));
            brightBrush.Freeze();
            dc.DrawEllipse(brightBrush, null, 
                new Point(ActualWidth / 2, ActualHeight / 2), 
                180 * brightness, 180 * brightness);
        }

        private void RenderLogoAppearancePhase(DrawingContext dc)
        {
            RenderCoreBrighteningPhase(dc);

            // NOVA logo appears
            double logoOpacity = _phaseProgress;
            var logoBrush = new SolidColorBrush(Color.FromArgb(
                (byte)(255 * logoOpacity), 0xE0, 0xF7, 0xFA));
            logoBrush.Freeze();

            var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
            var text = new FormattedText("NOVA", CultureInfo.InvariantCulture, 
                FlowDirection.LeftToRight, typeface, 48, logoBrush, 1.0);
            Point textPos = new Point(
                ActualWidth / 2 - text.Width / 2, 
                ActualHeight / 2 - text.Height / 2);
            dc.DrawText(text, textPos);
        }

        private void RenderCorePulsePhase(DrawingContext dc)
        {
            RenderLogoAppearancePhase(dc);

            // Subtle pulse
            double pulseScale = 1.0 + Math.Sin(_time * 3) * 0.05;
            // Pulse is subtle - handled by core rendering
        }

        private void RenderUIEmergencePhase(DrawingContext dc)
        {
            RenderCorePulsePhase(dc);

            // UI elements fade in
            double uiOpacity = _phaseProgress;
            // The actual UI elements are handled by the main window - this just signals readiness
        }

        private void RenderIdleReadyPhase(DrawingContext dc)
        {
            // Steady idle state - normal rendering takes over
        }

        private void DrawNovaCore(DrawingContext dc, double cx, double cy, double r)
        {
            var ring = new SolidColorBrush(Color.FromArgb(0xFF, 0x4D, 0xD0, 0xE1));
            ring.Freeze();
            var ringPen = new Pen(ring, 1.5);
            ringPen.Freeze();
            dc.DrawEllipse(null, ringPen, new Point(cx, cy), r, r);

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
            var nPen = new Pen(nBrush, 1.6)
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            nPen.Freeze();
            dc.DrawGeometry(null, nPen, geom);
        }

        private struct ConvergingDot
        {
            public double Angle;
            public double StartRadius;
            public double CurrentRadius;
            public double Speed;
            public double Phase;
            public double Brightness;
            public double X, Y;
        }
    }
}