using System;
using System.Collections.Generic;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Nova.Core;

namespace Nova.UI
{
    /// <summary>
    /// A bar-style voice visualizer that sits below the orb. It stays
    /// subtle while idle/asleep, plays a traveling "processing" wave
    /// while thinking, and reacts to live amplitude while listening
    /// (fed from MicrophoneInput) or speaking (fed from the active
    /// ITextToSpeech provider). Mirrors the smoothing/state pattern used
    /// by ParticleVolumeController so both stay visually
    /// consistent, and is driven by the same StateTransitionController
    /// so it takes part in the Wake Up / Sleep choreography.
    /// </summary>
    public class VoiceVisualizer
    {
        private class Bar
        {
            public Rectangle Shape = null!;
            public double Phase;
            public double Reactivity;
            public double CurrentHeight;
        }

        private const int BarCount = 30;
        private const double MinBarHeight = 4.0;
        private const double BarCornerRadius = 2.5;

        private const double OpacitySmoothingRate = 1.5;
        private const double DrivenHeightSmoothingRate = 12.0;
        private const double AmbientHeightSmoothingRate = 3.0;
        private const double AmplitudeDecayRate = 5.0;

        private const double ThinkingSpeed = 3.2;
        private const double IdleSpeed = 0.8;

        private static readonly SolidColorBrush BarBrush = CreateFrozenBrush();

        private readonly Canvas _canvas;
        private readonly double _width;
        private readonly double _height;
        private readonly double _maxSwing;
        private readonly List<Bar> _bars = new List<Bar>();
        private readonly Random _random = new Random();

        private NovaState _currentState = NovaStateManager.CurrentState;
        private double _currentOpacity;
        private double _time;

        private double _listeningLevel;
        private double _speakingLevel;

        public VoiceVisualizer(Canvas canvas)
        {
            _canvas = canvas;
            _width = canvas.Width;
            _height = canvas.Height;
            _maxSwing = Math.Max(0.0, (_height / 2.0) - MinBarHeight);

            _currentOpacity = GetTargetOpacity(_currentState);
            _canvas.Opacity = _currentOpacity;

            CreateBars();

            AnimationManager.Register(OnFrame);
        }

        /// <summary>Sets which behavior the visualizer plays. Called by
        /// StateTransitionController alongside the orb and particles.</summary>
        public void SetTargetState(NovaState state)
        {
            _currentState = state;
        }

        /// <summary>Feeds a live 0.0–1.0 microphone level while listening.</summary>
        public void PushListeningAmplitude(double level)
        {
            _listeningLevel = Math.Max(_listeningLevel, Math.Clamp(level, 0.0, 1.0));
        }

        /// <summary>Feeds a live 0.0–1.0 playback level while Nova speaks.</summary>
        public void PushSpeakingAmplitude(double level)
        {
            _speakingLevel = Math.Max(_speakingLevel, Math.Clamp(level, 0.0, 1.0));
        }

        private void CreateBars()
        {
            var barWidth = 5.0;
            var gap = (_width - (BarCount * barWidth)) / (BarCount + 1);
            if (gap < 0)
            {
                gap = 0;
            }

            for (int i = 0; i < BarCount; i++)
            {
                var shape = new Rectangle
                {
                    Width = barWidth,
                    Height = MinBarHeight,
                    RadiusX = BarCornerRadius,
                    RadiusY = BarCornerRadius,
                    Fill = BarBrush
                };

                var x = gap + (i * (barWidth + gap));
                Canvas.SetLeft(shape, x);
                Canvas.SetTop(shape, (_height / 2.0) - (MinBarHeight / 2.0));

                _bars.Add(new Bar
                {
                    Shape = shape,
                    Phase = _random.NextDouble() * Math.PI * 2,
                    Reactivity = 0.55 + (_random.NextDouble() * 0.45),
                    CurrentHeight = MinBarHeight
                });

                _canvas.Children.Add(shape);
            }
        }

        private static double GetTargetOpacity(NovaState state)
        {
            return state switch
            {
                NovaState.Sleep => 0.12,
                NovaState.Active => 0.35,
                NovaState.Thinking => 0.7,
                NovaState.Listening => 0.9,
                NovaState.Speaking => 0.95,
                _ => 0.35
            };
        }

        private void OnFrame(TimeSpan delta)
        {
            var seconds = delta.TotalSeconds;
            if (seconds <= 0)
            {
                return;
            }

            _time += seconds;

            var opacitySmoothing = Math.Min(1.0, OpacitySmoothingRate * seconds);
            _currentOpacity += (GetTargetOpacity(_currentState) - _currentOpacity) * opacitySmoothing;
            _canvas.Opacity = _currentOpacity;

            // Amplitude is pushed externally as it arrives; decay it back
            // down between pushes so bars settle during quiet moments
            // instead of sticking at the last loud value.
            var decay = Math.Exp(-AmplitudeDecayRate * seconds);
            _listeningLevel *= decay;
            _speakingLevel *= decay;

            var isDriven = _currentState == NovaState.Listening || _currentState == NovaState.Speaking;
            var heightSmoothing = Math.Min(1.0, (isDriven ? DrivenHeightSmoothingRate : AmbientHeightSmoothingRate) * seconds);

            for (int i = 0; i < _bars.Count; i++)
            {
                var bar = _bars[i];
                var target = GetTargetHeight(bar, i);

                bar.CurrentHeight += (target - bar.CurrentHeight) * heightSmoothing;

                Rectangle rect = bar.Shape;
                rect.Height = bar.CurrentHeight;
                Canvas.SetTop(rect, (_height / 2.0) - (bar.CurrentHeight / 2.0));
            }
        }

        private double GetTargetHeight(Bar bar, int index)
        {
            switch (_currentState)
            {
                case NovaState.Listening:
                    return MinBarHeight + (_listeningLevel * _maxSwing * bar.Reactivity);

                case NovaState.Speaking:
                    return MinBarHeight + (_speakingLevel * _maxSwing * bar.Reactivity);

                case NovaState.Thinking:
                    var wave = (Math.Sin((_time * ThinkingSpeed) - (index * 0.35)) + 1.0) / 2.0;
                    return MinBarHeight + (wave * _maxSwing * 0.5);

                default: // Active, Sleep
                    var idle = (Math.Sin((_time * IdleSpeed) + bar.Phase) + 1.0) / 2.0;
                    return MinBarHeight + (idle * _maxSwing * 0.12);
            }
        }

        private static SolidColorBrush CreateFrozenBrush()
        {
            // Restrained near-white, not the old purple/lavender accent
            // — matches the matte-black + white interface direction; a
            // colored bar directly under Nova would also compete with
            // the central structure's own accent color.
            var brush = new SolidColorBrush(Color.FromRgb(0xE8, 0xE8, 0xEC));
            brush.Freeze();
            return brush;
        }
    }
}
