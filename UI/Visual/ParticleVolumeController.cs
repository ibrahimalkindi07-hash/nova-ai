using System;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Nova.Core;
using Nova.Core.Agent;

namespace Nova.UI.Visual
{
    /// <summary>
    /// Nova's central visual: three interconnected voice/AI segments,
    /// each a particle cloud shaded with a 3-color dark family (deep /
    /// mid / lit) — nine colors total across the three segments. The
    /// three segments sit close enough to read as one intelligent
    /// system, with a segment offset so they don't move in lockstep
    /// and a phase-aware reaction so each state has a distinct
    /// signature.
    ///
    /// Deliberately low-cost: one custom <see cref="ParticleVolumeElement"/>
    /// draws every dot in a single OnRender pass; per-frame work per
    /// dot is a handful of multiply-adds; no shaders, no blurs, no
    /// heavy effects.
    /// </summary>
    public class ParticleVolumeController
    {
        private enum Phase
        {
            Normal,
            Dissolving
        }

        private readonly struct OrbPoint
        {
            public readonly double BaseX;
            public readonly double BaseY;
            public readonly double RipplePhase;
            public readonly double LightAmount;

            public OrbPoint(double baseX, double baseY, double ripplePhase, double lightAmount)
            {
                BaseX = baseX;
                BaseY = baseY;
                RipplePhase = ripplePhase;
                LightAmount = lightAmount;
            }
        }

        private class OrbInstance
        {
            public VoiceProfile Profile;
            public Color Deep;
            public Color Mid;
            public Color Lit;
            public int BrushOffset;
            public bool IsActive;

            public double CurrentCenterX, CurrentCenterY, CurrentRadius, CurrentOpacity;
            public double TargetCenterX, TargetCenterY, TargetRadius, TargetOpacity;
            public double CurrentRipple;

            /// <summary>Per-orb phase offset so the three segments don't ripple in lockstep.</summary>
            public double PhaseOffset;
        }

        // 3 brush buckets per orb, one per palette shade. Three
        // segments × three shades = the nine dark colors in the
        // spec. 10-bucket shading was overkill; this matches the
        // "deep / mid / lit" structure directly and renders faster.
        private const int ShadeCount = 3;

        // 2400 raw, with back-hemisphere culling -> ~1200 visible
        // per orb. Lower than the old 3000 to keep the 3-orb
        // arrangement cheap on real hardware.
        private const int RawPointCount = 2400;
        private const double BaseDotSize = 2.6;
        private const double JitterAmount = 0.05;

        private const double AmbientFloor = 0.30;

        private const double SmoothingRate = 2.6;
        private const double RippleSpeed = 1.4;
        private const double AmplitudeDecayRate = 4.0;
        private const double DissolveDuration = 0.8;

        // Tighter than before — the three segments are pulled in
        // so the volume reads as "one shape with three regions"
        // rather than three separate orbs floating apart.
        private const double BackSlotOffsetX = 1.05;
        private const double BackSlotOffsetY = 0.42;
        private const double BackSlotRadiusFraction = 0.55;
        private const double BackSlotOpacity = 0.65;

        private readonly ParticleVolumeElement _element;
        private readonly OrbPoint[] _sharedPoints;
        private readonly OrbInstance[] _instances;
        private readonly SolidColorBrush[] _drawBrushes;
        private readonly double[] _drawX;
        private readonly double[] _drawY;
        private readonly double[] _drawRadius;
        private readonly int[] _drawBrushIndex;
        private readonly DropShadowEffect? _glowEffect;

        private VoiceProfile[] _slots; // [front, right-back, left-back]

        private double _width;
        private double _height;
        private double _centerX;
        private double _centerY;
        private double _baseRadius;

        private Phase _phase = Phase.Normal;
        private double _time;
        private double _liveAmplitude;
        private NovaState _currentNovaState = NovaStateManager.CurrentState;
        private AgentPhase _currentAgentPhase = AgentPhase.Idle;
        private bool _deepSearchActive;

        private double _currentGlobalOpacity;
        private double _targetGlobalOpacity = 1.0;
        private double _currentGlobalRadiusScale = 1.0;
        private double _targetGlobalRadiusScale = 1.0;

        private double _dissolveElapsed;
        private bool _dissolveCallbackFired;
        private Action? _dissolveCallback;

        public ParticleVolumeController(ParticleVolumeElement element, double width, double height, VoiceProfile initialProfile, DropShadowEffect? glowEffect = null)
        {
            _element = element;
            _width = width;
            _height = height;
            _glowEffect = glowEffect;

            _sharedPoints = BuildSharedPoints(RawPointCount);

            _instances = new[]
            {
                MakeOrb(VoiceProfile.Maroon, 0, 0.0),
                MakeOrb(VoiceProfile.Green,  ShadeCount, 1.6),
                MakeOrb(VoiceProfile.Gold,  ShadeCount * 2, 3.1)
            };

            _drawBrushes = new SolidColorBrush[_instances.Length * ShadeCount];
            for (var i = 0; i < _drawBrushes.Length; i++)
            {
                _drawBrushes[i] = new SolidColorBrush();
            }

            _element.DrawBrushes = _drawBrushes;

            var maxDraw = _instances.Length * _sharedPoints.Length;
            _drawX = new double[maxDraw];
            _drawY = new double[maxDraw];
            _drawRadius = new double[maxDraw];
            _drawBrushIndex = new int[maxDraw];
            _element.DrawX = _drawX;
            _element.DrawY = _drawY;
            _element.DrawRadius = _drawRadius;
            _element.DrawBrushIndex = _drawBrushIndex;

            _slots = new[] { initialProfile, NextProfile(initialProfile), NextProfile(NextProfile(initialProfile)) };

            RecomputeLayoutMetrics();
            AssignSlotTargets();

            // No slide-in animation on first launch.
            foreach (var instance in _instances)
            {
                instance.CurrentCenterX = instance.TargetCenterX;
                instance.CurrentCenterY = instance.TargetCenterY;
                instance.CurrentRadius = instance.TargetRadius;
                instance.CurrentOpacity = instance.TargetOpacity;
            }

            AnimationManager.Register(OnFrame);
        }

        private OrbInstance MakeOrb(VoiceProfile profile, int brushOffset, double phaseOffset)
        {
            var (deep, mid, lit) = ColorPalette.GetPalette(profile);
            return new OrbInstance
            {
                Profile = profile,
                Deep = deep,
                Mid = mid,
                Lit = lit,
                BrushOffset = brushOffset,
                PhaseOffset = phaseOffset
            };
        }

        public void Resize(double width, double height)
        {
            _width = width;
            _height = height;
            RecomputeLayoutMetrics();
            AssignSlotTargets();
        }

        public void SetTargetState(NovaState state) => _currentNovaState = state;
        public void SetTargetAgentPhase(AgentPhase phase) => _currentAgentPhase = phase;
        public void PushSpeakingAmplitude(double level)
        {
            _liveAmplitude = Math.Max(_liveAmplitude, Math.Clamp(level, 0.0, 1.0));
        }
        public void SetDeepSearchActive(bool active) => _deepSearchActive = active;

        public void SetVoiceProfile(VoiceProfile profile)
        {
            if (_slots[0] == profile) return;
            var slotIndex = Array.IndexOf(_slots, profile);
            _slots = slotIndex switch
            {
                1 => new[] { _slots[1], _slots[2], _slots[0] },
                2 => new[] { _slots[2], _slots[0], _slots[1] },
                _ => _slots
            };
            // Refresh palette on the now-front instance.
            _instances[0].Profile = _slots[0];
            var (deep, mid, lit) = ColorPalette.GetPalette(_slots[0]);
            _instances[0].Deep = deep; _instances[0].Mid = mid; _instances[0].Lit = lit;
            AssignSlotTargets();
        }

        public void PlayDissolve(Action? onComplete)
        {
            _phase = Phase.Dissolving;
            _targetGlobalOpacity = 0.0;
            _targetGlobalRadiusScale = 0.0;
            _dissolveElapsed = 0;
            _dissolveCallbackFired = false;
            _dissolveCallback = onComplete;
        }

        private void RecomputeLayoutMetrics()
        {
            _centerX = _width / 2.0;
            _centerY = _height / 2.0;
            _baseRadius = Math.Clamp(Math.Min(_width, _height) * 0.14, 90.0, 220.0);
        }

        private void AssignSlotTargets()
        {
            var frontRadius = _baseRadius;
            var backRadius = _baseRadius * BackSlotRadiusFraction;
            var backOffsetX = _baseRadius * BackSlotOffsetX;
            var backOffsetY = _baseRadius * BackSlotOffsetY;

            for (int i = 0; i < _instances.Length; i++)
            {
                var instance = _instances[i];
                var slotIndex = i; // instance[i] is always slot[i] (we never reorder instances)
                instance.IsActive = slotIndex == 0;
                switch (slotIndex)
                {
                    case 0:
                        instance.TargetCenterX = _centerX;
                        instance.TargetCenterY = _centerY;
                        instance.TargetRadius = frontRadius;
                        instance.TargetOpacity = 1.0;
                        break;
                    case 1:
                        instance.TargetCenterX = _centerX + backOffsetX;
                        instance.TargetCenterY = _centerY - backOffsetY;
                        instance.TargetRadius = backRadius;
                        instance.TargetOpacity = BackSlotOpacity;
                        break;
                    default:
                        instance.TargetCenterX = _centerX - backOffsetX;
                        instance.TargetCenterY = _centerY - backOffsetY;
                        instance.TargetRadius = backRadius;
                        instance.TargetOpacity = BackSlotOpacity;
                        break;
                }
            }
        }

        private static VoiceProfile NextProfile(VoiceProfile profile) => profile switch
        {
            VoiceProfile.Maroon => VoiceProfile.Green,
            VoiceProfile.Green => VoiceProfile.Gold,
            _ => VoiceProfile.Maroon
        };

        private void OnFrame(TimeSpan delta)
        {
            var seconds = delta.TotalSeconds;
            if (seconds <= 0) return;
            _time += seconds;
            _liveAmplitude *= Math.Exp(-AmplitudeDecayRate * seconds);

            var smoothing = Math.Min(1.0, SmoothingRate * seconds);
            _currentGlobalOpacity += (_targetGlobalOpacity - _currentGlobalOpacity) * smoothing;
            _currentGlobalRadiusScale += (_targetGlobalRadiusScale - _currentGlobalRadiusScale) * smoothing;

            if (_phase == Phase.Dissolving)
            {
                _dissolveElapsed += seconds;
                if (_dissolveElapsed >= DissolveDuration && !_dissolveCallbackFired)
                {
                    _dissolveCallbackFired = true;
                    var cb = _dissolveCallback;
                    _dissolveCallback = null;
                    cb?.Invoke();
                }
            }

            // Per-phase global ripple target — affects all three
            // segments, each at its own phase offset so they don't
            // move in lockstep.
            var (globalRipple, scaleBoost) = ComputePhaseBehavior();
            var errorFlash = _currentAgentPhase == AgentPhase.Error ? Math.Sin(_time * 8.0) * 0.5 + 0.5 : 0.0;

            var drawIndex = 0;
            for (int i = 0; i < _instances.Length; i++)
            {
                var instance = _instances[i];
                instance.CurrentCenterX += (instance.TargetCenterX - instance.CurrentCenterX) * smoothing;
                instance.CurrentCenterY += (instance.TargetCenterY - instance.CurrentCenterY) * smoothing;
                instance.CurrentRadius += (instance.TargetRadius + scaleBoost * 8 - instance.CurrentRadius) * smoothing;
                instance.CurrentOpacity += (instance.TargetOpacity - instance.CurrentOpacity) * smoothing;

                // Per-orb ripple target = global phase ripple +
                // a per-segment phase offset, plus the speaking
                // amplitude for the front orb only (matches the
                // "live speaking" cue the user expects).
                double segPhase = (i == 0) ? 0.0 : instance.PhaseOffset;
                double perSeg = globalRipple * (0.7 + 0.3 * Math.Sin(_time * 0.6 + segPhase));
                if (i == 0 && _currentNovaState == NovaState.Speaking)
                {
                    perSeg += 0.05 + _liveAmplitude * 0.07;
                }
                if (errorFlash > 0 && i == 0)
                {
                    perSeg += errorFlash * 0.08;
                }

                instance.CurrentRipple += (perSeg - instance.CurrentRipple) * smoothing;

                var effectiveOpacity = Math.Min(1.0, instance.CurrentOpacity) * _currentGlobalOpacity;
                UpdateInstanceBrushes(instance, effectiveOpacity, errorFlash > 0 && i == 0);

                var effectiveRadius = instance.CurrentRadius * _currentGlobalRadiusScale;
                if (effectiveOpacity <= 0.01 || effectiveRadius <= 0.5) continue;

                var sizeScale = effectiveRadius / _baseRadius;
                foreach (var point in _sharedPoints)
                {
                    if (drawIndex >= _drawX.Length) break;
                    var ripple = 1.0 + (Math.Sin((_time * RippleSpeed) + point.RipplePhase + segPhase) * instance.CurrentRipple);
                    var radius = effectiveRadius * ripple;
                    var dotDiameter = BaseDotSize * Lerp(0.55, 1.05, point.LightAmount) * sizeScale;
                    var bucket = (int)Math.Clamp(point.LightAmount * (ShadeCount - 1), 0, ShadeCount - 1);
                    _drawX[drawIndex] = instance.CurrentCenterX + (point.BaseX * radius);
                    _drawY[drawIndex] = instance.CurrentCenterY + (point.BaseY * radius);
                    _drawRadius[drawIndex] = dotDiameter / 2.0;
                    _drawBrushIndex[drawIndex] = instance.BrushOffset + bucket;
                    drawIndex++;
                }
            }

            _element.DrawCount = drawIndex;
            _element.InvalidateVisual();
            ApplyGlow();
        }

        /// <summary>
        /// Returns (rippleAmount, scaleBoost) for the current
        /// combined NovaState + AgentPhase. The per-orb ripple
        /// multiplier is computed in OnFrame; this is the global
        /// pattern.
        /// </summary>
        private (double Ripple, double ScaleBoost) ComputePhaseBehavior()
        {
            // Default — gentle "alive" breathing.
            double baseRipple = 0.012 + (Math.Sin(_time * 0.4) * 0.005 + 0.005);
            double baseScale = 0.0;

            switch (_currentAgentPhase)
            {
                case AgentPhase.Planning:
                    // Slow thoughtful turn.
                    baseRipple = 0.022;
                    baseScale = 1.5;
                    break;
                case AgentPhase.Working:
                    // More energetic — three segments cycle.
                    baseRipple = 0.04 + Math.Abs(Math.Sin(_time * 1.4)) * 0.025;
                    baseScale = 0.0;
                    break;
                case AgentPhase.AwaitingConfirmation:
                    baseRipple = 0.018;
                    baseScale = -1.0;
                    break;
                case AgentPhase.Completed:
                    baseRipple = 0.06 * Math.Max(0, 1.0 - _time % 2.0);
                    baseScale = 3.0;
                    break;
                case AgentPhase.Error:
                    baseRipple = 0.05;
                    baseScale = -2.0;
                    break;
            }

            // NovaState overrides / combines for the speaking / listening cues.
            if (_currentNovaState == NovaState.Listening)
            {
                baseRipple = Math.Max(baseRipple, 0.03);
            }
            if (_currentNovaState == NovaState.Thinking)
            {
                baseRipple = Math.Max(baseRipple, 0.022);
            }

            if (_deepSearchActive) baseRipple += 0.02;
            return (baseRipple, baseScale);
        }

        private void UpdateInstanceBrushes(OrbInstance instance, double overallOpacity, bool forceLit)
        {
            // The three brushes are: 0=deep, 1=mid, 2=lit. We pick one
            // per "shade bucket" the dot landed in via its baked
            // LightAmount. The alpha is the global opacity × a
            // shade-specific brightness factor so the lit shade
            // is brighter than the deep shade even before
            // lighting.
            for (int bucket = 0; bucket < ShadeCount; bucket++)
            {
                Color c = bucket switch
                {
                    0 => instance.Deep,
                    2 => instance.Lit,
                    _ => instance.Mid
                };
                if (forceLit && bucket == 1) c = instance.Lit;
                var brightness = bucket switch { 0 => 0.55, 2 => 1.0, _ => 0.85 };
                var alpha = (byte)Clamp255(overallOpacity * brightness * 255.0);
                _drawBrushes[instance.BrushOffset + bucket].Color = Color.FromArgb(alpha, c.R, c.G, c.B);
            }
        }

        private void ApplyGlow()
        {
            if (_glowEffect == null) return;
            OrbInstance? active = null;
            for (int i = 0; i < _instances.Length; i++)
            {
                if (_instances[i].IsActive) { active = _instances[i]; break; }
            }
            if (active == null) return;

            // Glow color follows the active voice's mid color, but
            // very dim so the orb itself is the only bright thing.
            _glowEffect.Color = active.Mid;
            _glowEffect.Opacity = 0.35 * _currentGlobalOpacity;
        }

        private static OrbPoint[] BuildSharedPoints(int rawCount)
        {
            var lightLength = Math.Sqrt((LightDirX * LightDirX) + (LightDirY * LightDirY) + (LightDirZ * LightDirZ));
            var lightX = LightDirX / lightLength;
            var lightY = LightDirY / lightLength;
            var lightZ = LightDirZ / lightLength;

            var goldenAngle = Math.PI * (3.0 - Math.Sqrt(5.0));
            const double tilt = 0.35;
            var cosT = Math.Cos(tilt);
            var sinT = Math.Sin(tilt);

            var raw = new OrbPoint[rawCount];
            var keptCount = 0;

            for (var i = 0; i < rawCount; i++)
            {
                var y = 1.0 - ((i / (double)(rawCount - 1)) * 2.0);
                var radiusAtY = Math.Sqrt(Math.Max(0.0, 1.0 - (y * y)));
                var theta = goldenAngle * i;
                var x = Math.Cos(theta) * radiusAtY;
                var z = Math.Sin(theta) * radiusAtY;

                var jitter = 1.0 + ((HashToUnit(i) - 0.5) * JitterAmount);
                x *= jitter; y *= jitter; z *= jitter;

                var ry = (y * cosT) - (z * sinT);
                var rz = (y * sinT) + (z * cosT);

                if (rz < 0.0) continue; // back-hemisphere cull

                var lightAmount = Clamp01((x * lightX) + (ry * lightY) + (rz * lightZ));
                raw[keptCount] = new OrbPoint(x, ry, HashToUnit(i + 9001) * Math.PI * 2.0, lightAmount);
                keptCount++;
            }

            var points = new OrbPoint[keptCount];
            Array.Copy(raw, points, keptCount);
            return points;
        }

        // Fixed light direction (upper-left) — used for the per-dot
        // brightness gradient; computed once at construction.
        private const double LightDirX = -0.50;
        private const double LightDirY = -0.55;
        private const double LightDirZ = 0.60;

        private static double HashToUnit(int i)
        {
            unchecked
            {
                var h = (i * 374761393) + 12345;
                h = (h ^ (h >> 13)) * 1274126177;
                h ^= h >> 16;
                return (h & 0x7fffffff) / (double)0x7fffffff;
            }
        }

        private static double Clamp01(double v) => Math.Clamp(v, 0.0, 1.0);
        private static double Clamp255(double v) => Math.Clamp(v, 0.0, 255.0);
        private static double Lerp(double a, double b, double t) => a + ((b - a) * t);
    }
}
