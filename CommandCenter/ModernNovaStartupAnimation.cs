using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Nova.UI;
using Nova.UI.Visual;
using Nova.Utilities;
using Nova.Core;
using Nova.Core.Agent;

namespace Nova.CommandCenter
{
    public sealed class ModernNovaStartupAnimation : FrameworkElement
    {
        private enum StartupPhase
        {
            DarkGrid,           // Phase 1: Dark screen with dot grid
            DotIllumination,    // Phase 2: Dots illuminate in spreading wave
            Convergence,        // Phase 3: Energy converges toward center
            CoreFormation,      // Phase 4: Nova Core forms and brightens
            UIEmergence         // Phase 5: Dashboard elements emerge
        }

        private StartupPhase _currentPhase = StartupPhase.DarkGrid;
        private double _phaseProgress = 0.0;
        private double _totalProgress = 0.0;
        private readonly DispatcherTimer _timer;
        private readonly Action _onComplete;
        private double _time;
        private int _currentPhaseIndex = 0;
        private readonly double[] _phaseDurations =
        {
            0.8,   // DarkGrid - 0.8s (longer for cinematic feel)
            1.5,   // DotIllumination - 1.5s
            1.2,   // Convergence - 1.2s
            1.5,   // CoreFormation - 1.5s
            1.0    // UIEmergence - 1.0s
        };

        private readonly DotGridBackground _dotGrid;
        private readonly List<EnergyWave> _energyWaves = new();
        private readonly List<ConvergingParticle> _convergingParticles = new();
        private NovaCore? _novaCore;

        public event Action? Completed;

        public ModernNovaStartupAnimation(NovaCore novaCore, Action onComplete)
        {
            _novaCore = novaCore;
            _onComplete = onComplete;
            ClipToBounds = true;
            IsHitTestVisible = false;

            // Create the base dot grid
            _dotGrid = new DotGridBackground();
            _dotGrid.Start();

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) }; // ~60fps
            _timer.Tick += OnTick;

            // Initialize energy waves
            InitializeEnergyWaves();

            // Initialize converging particles
            InitializeConvergingParticles();
        }

        private void InitializeEnergyWaves()
        {
            _energyWaves.Clear();
            var random = new Random(42);
            int waveCount = 8;

            for (int i = 0; i < waveCount; i++)
            {
                double angle = random.NextDouble() * Math.PI * 2;
                double speed = 0.6 + random.NextDouble() * 0.8;

                _energyWaves.Add(new EnergyWave
                {
                    Angle = angle,
                    Speed = speed,
                    Phase = random.NextDouble() * Math.PI * 2,
                    Intensity = 0.3 + random.NextDouble() * 0.7
                });
            }
        }

        private void InitializeConvergingParticles()
        {
            _convergingParticles.Clear();
            var random = new Random(42);
            int particleCount = 150;

            for (int i = 0; i < particleCount; i++)
            {
                double angle = random.NextDouble() * Math.PI * 2;
                double radius = 150 + random.NextDouble() * 600;
                double speed = 0.8 + random.NextDouble() * 1.2;

                _convergingParticles.Add(new ConvergingParticle
                {
                    Angle = angle,
                    StartRadius = radius,
                    CurrentRadius = radius,
                    Speed = speed,
                    Phase = random.NextDouble() * Math.PI * 2,
                    Brightness = 0.4 + random.NextDouble() * 0.6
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

            // Update energy waves
            UpdateEnergyWaves();

            // Update converging particles
            UpdateConvergingParticles();

            // Update NovaCore based on phase
            UpdateNovaCorePhase(_phaseProgress);

            // Trigger completion
            if (_time >= totalDuration && _currentPhase == StartupPhase.UIEmergence)
            {
                _timer.Stop();
                Completed?.Invoke();
                _onComplete?.Invoke();
            }

            InvalidateVisual();
        }

        private void UpdateEnergyWaves()
        {
            foreach (var wave in _energyWaves)
            {
                var w = wave;
                w.Angle += w.Speed * 0.02;
                w.Phase += 0.01;
            }
        }

        private void UpdateConvergingParticles()
        {
            Point center = new Point(ActualWidth / 2, ActualHeight / 2);

            for (int i = 0; i < _convergingParticles.Count; i++)
            {
                var particle = _convergingParticles[i];

                if (_currentPhaseIndex >= 2) // Convergence phases
                {
                    // Move toward center
                    double targetRadius = 0;
                    if (_currentPhaseIndex == 3) targetRadius = 200; // Core formation

                    particle.CurrentRadius = Math.Max(targetRadius, particle.CurrentRadius - particle.Speed * 1.5);
                }

                particle.Angle += 0.015 * particle.Speed;
                particle.X = center.X + Math.Cos(particle.Angle) * particle.CurrentRadius;
                particle.Y = center.Y + Math.Sin(particle.Angle) * particle.CurrentRadius;

                _convergingParticles[i] = particle;
            }
        }

        private void UpdateNovaCorePhase(double progress)
        {
            if (_novaCore == null) return;

            switch (_currentPhase)
            {
                case StartupPhase.DarkGrid:
                    // Core should be invisible in this phase
                    _novaCore.SetTaskActive(false);
                    break;
                case StartupPhase.DotIllumination:
                    // Core preparing to form
                    double coreOpacity = Math.Clamp(progress * 2.0, 0.0, 1.0);
                    _novaCore.SetTaskActive(progress > 0.5);
                    break;
                case StartupPhase.Convergence:
                    // Core converging to center
                    double coreScale = Math.Clamp(progress * 1.5, 0.0, 1.5);
                    _novaCore.SetTaskActive(progress > 0.8);
                    break;
                case StartupPhase.CoreFormation:
                    // Core fully formed
                    _novaCore.SetTaskActive(true);
                    break;
                case StartupPhase.UIEmergence:
                    // Core at full size, dashboard ready
                    _novaCore.SetTaskActive(true);
                    break;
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
                    RenderDotIlluminationPhase(dc, center);
                    break;
                case StartupPhase.Convergence:
                    RenderConvergencePhase(dc, center);
                    break;
                case StartupPhase.CoreFormation:
                    RenderCoreFormationPhase(dc, center);
                    break;
                case StartupPhase.UIEmergence:
                    RenderUIEmergencePhase(dc, center);
                    break;
            }
        }

        private void RenderDarkGridPhase(DrawingContext dc)
        {
            // Just the base dot grid - already rendered
        }

        private void RenderDotIlluminationPhase(DrawingContext dc, Point center)
        {
            // Energy waves radiating from center
            double waveRadius = _phaseProgress * Math.Max(ActualWidth, ActualHeight) * 0.8;

            foreach (var wave in _energyWaves)
            {
                var waveBrush = new SolidColorBrush(Color.FromArgb(
                    (byte)(wave.Intensity * 255 * (1 - _phaseProgress / 2)),
                    0x4D, 0xD0, 0xE1));
                waveBrush.Freeze();

                dc.DrawEllipse(waveBrush, null,
                    new Point(center.X + Math.Cos(wave.Angle) * waveRadius,
                              center.Y + Math.Sin(wave.Angle) * waveRadius),
                    3, 3);
            }
        }

        private void RenderConvergencePhase(DrawingContext dc, Point center)
        {
            // Render converging particles
            foreach (var particle in _convergingParticles)
            {
                var particleBrush = new SolidColorBrush(Color.FromArgb(
                    (byte)(particle.Brightness * 255 * (1 - _phaseProgress / 2)),
                    0xE0, 0xF7, 0xFA));
                particleBrush.Freeze();

                dc.DrawEllipse(particleBrush, null, new Point(particle.X, particle.Y), 2, 2);
            }

            // Energy stream visualization
            var streamBrush = new SolidColorBrush(Color.FromArgb(
                (byte)(0.6 * 255 * (1 - _phaseProgress / 2)),
                0x4D, 0xD0, 0xE1));
            streamBrush.Freeze();
            dc.DrawEllipse(streamBrush, null, center, 50 * (1 - _phaseProgress), 50 * (1 - _phaseProgress));
        }

        private void RenderCoreFormationPhase(DrawingContext dc, Point center)
        {
            RenderConvergencePhase(dc, center);

            // Draw forming Nova Core
            double coreRadius = 180 * Math.Clamp(_phaseProgress, 0.0, 1.0);

            var coreField = new RadialGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(0x80, 0x4D, 0xD0, 0xE1), 0.0),
                    new GradientStop(Color.FromArgb(0x40, 0x4D, 0xD0, 0xE1), 0.5),
                    new GradientStop(Color.FromArgb(0x00, 0x4D, 0xD0, 0xE1), 1.0)
                })
            { GradientOrigin = new Point(0.5, 0.5), Center = new Point(0.5, 0.5) };

            dc.DrawEllipse(coreField, null, center, coreRadius * 1.5, coreRadius * 1.5);

            // Nova Core logo forming
            if (_novaCore != null)
            {
                _novaCore.SetTaskActive(true);
            }
        }

        private void RenderUIEmergencePhase(DrawingContext dc, Point center)
        {
            // Nova Core is fully visible and ready
            if (_novaCore != null)
            {
                _novaCore.SetTaskActive(true);
            }

            // Gentle pulsing for completion
            double pulseScale = 1.0 + Math.Sin(_time * 2.0) * 0.05;

            // UI readiness is signaled to MainWindow
        }

        private struct EnergyWave
        {
            public double Angle;
            public double Speed;
            public double Phase;
            public double Intensity;
        }

        private struct ConvergingParticle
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