using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Nova.UI
{
    /// <summary>
    /// Nova's motion vocabulary. One place decides how things enter, react,
    /// and stay alive, so the whole app moves with a single rhythm instead of
    /// each panel inventing its own duration.
    ///
    /// The grammar, deliberately small:
    /// <list type="bullet">
    /// <item><b>Enter</b> — panels arrive once, staggered, on a decelerating
    ///   curve. This is the only unprompted motion in the app.</item>
    /// <item><b>React</b> — hover, press, and state changes answer the user in
    ///   under 200ms so the interface feels wired to the mouse.</item>
    /// <item><b>Alive</b> — only things that are genuinely running loop:
    ///   the core orb breathes, active connectors flow. A looping animation
    ///   on an idle element is a lie about system state.</item>
    /// </list>
    ///
    /// Every entry point is a no-op when the user has turned off animations in
    /// Windows, and leaves the element at its final value.
    /// </summary>
    public static class NovaMotion
    {
        // ---------------------------------------------------------------
        // Curves and durations
        // ---------------------------------------------------------------

        /// <summary>Decelerating. Things arriving on screen.</summary>
        public static readonly IEasingFunction Enter =
            Freeze(new CubicEase { EasingMode = EasingMode.EaseOut });

        /// <summary>Accelerating. Things leaving.</summary>
        public static readonly IEasingFunction Exit =
            Freeze(new CubicEase { EasingMode = EasingMode.EaseIn });

        /// <summary>Symmetric. Colour and opacity changes that stay put.</summary>
        public static readonly IEasingFunction Standard =
            Freeze(new QuadraticEase { EasingMode = EasingMode.EaseInOut });

        /// <summary>A small overshoot for confirmations. Use once per interaction, never on entrances.</summary>
        public static readonly IEasingFunction Spring =
            Freeze(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.28 });

        public static readonly Duration Fast = new(TimeSpan.FromMilliseconds(130));
        public static readonly Duration Normal = new(TimeSpan.FromMilliseconds(260));
        public static readonly Duration Slow = new(TimeSpan.FromMilliseconds(460));

        /// <summary>Honours the Windows "show animations" setting. Everything here checks it.</summary>
        public static bool MotionEnabled => SystemParameters.ClientAreaAnimation;

        // ---------------------------------------------------------------
        // Entrances
        // ---------------------------------------------------------------

        /// <summary>Fades an element in from nothing.</summary>
        public static void FadeIn(UIElement element, double delayMs = 0, Duration? duration = null)
        {
            if (element == null) return;
            if (!MotionEnabled) { element.Opacity = 1; return; }

            element.Opacity = 0;
            element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation
            {
                From = 0,
                To = 1,
                Duration = duration ?? Normal,
                BeginTime = TimeSpan.FromMilliseconds(delayMs),
                EasingFunction = Enter,
                FillBehavior = FillBehavior.HoldEnd
            });
        }

        /// <summary>
        /// The house entrance: a short slide plus a fade. <paramref name="fromX"/>
        /// and <paramref name="fromY"/> are the offset the element travels from, so
        /// a left panel slides in from -24 and the chat bar rises from +16.
        /// </summary>
        public static void FadeSlideIn(
            FrameworkElement element,
            double fromX = 0,
            double fromY = 16,
            double delayMs = 0,
            Duration? duration = null)
        {
            if (element == null) return;
            if (!MotionEnabled) { element.Opacity = 1; return; }

            var translate = EnsureTranslate(element);
            var d = duration ?? Normal;
            var begin = TimeSpan.FromMilliseconds(delayMs);

            element.Opacity = 0;
            translate.X = fromX;
            translate.Y = fromY;

            element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation
            {
                From = 0,
                To = 1,
                Duration = d,
                BeginTime = begin,
                EasingFunction = Enter,
                FillBehavior = FillBehavior.HoldEnd
            });

            if (Math.Abs(fromX) > 0.01)
            {
                translate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation
                {
                    From = fromX,
                    To = 0,
                    Duration = d,
                    BeginTime = begin,
                    EasingFunction = Enter,
                    FillBehavior = FillBehavior.HoldEnd
                });
            }

            if (Math.Abs(fromY) > 0.01)
            {
                translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation
                {
                    From = fromY,
                    To = 0,
                    Duration = d,
                    BeginTime = begin,
                    EasingFunction = Enter,
                    FillBehavior = FillBehavior.HoldEnd
                });
            }
        }

        /// <summary>
        /// Brings a group in one after another. The stagger is what makes a
        /// sidebar of twelve widgets read as one orchestrated arrival rather
        /// than twelve separate animations firing at once.
        /// </summary>
        public static void StaggerIn(
            IEnumerable<FrameworkElement> elements,
            double stepMs = 45,
            double fromX = 0,
            double fromY = 14,
            double startDelayMs = 0)
        {
            if (elements == null) return;
            var i = 0;
            foreach (var element in elements)
            {
                FadeSlideIn(element, fromX, fromY, startDelayMs + i * stepMs);
                i++;
            }
        }

        /// <summary>Scales an element up into place. For the core orb and modal dialogs only.</summary>
        public static void ScaleIn(FrameworkElement element, double from = 0.92, double delayMs = 0)
        {
            if (element == null) return;
            if (!MotionEnabled) { element.Opacity = 1; return; }

            var scale = EnsureScale(element);
            element.RenderTransformOrigin = new Point(0.5, 0.5);
            element.Opacity = 0;

            var anim = new DoubleAnimation
            {
                From = from,
                To = 1,
                Duration = Slow,
                BeginTime = TimeSpan.FromMilliseconds(delayMs),
                EasingFunction = Spring,
                FillBehavior = FillBehavior.HoldEnd
            };

            scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
            FadeIn(element, delayMs, Normal);
        }

        /// <summary>Fades an element out and runs <paramref name="onDone"/> when it has gone.</summary>
        public static void FadeOut(UIElement element, Action? onDone = null, Duration? duration = null)
        {
            if (element == null) { onDone?.Invoke(); return; }
            if (!MotionEnabled) { element.Opacity = 0; onDone?.Invoke(); return; }

            var anim = new DoubleAnimation
            {
                To = 0,
                Duration = duration ?? Fast,
                EasingFunction = Exit,
                FillBehavior = FillBehavior.HoldEnd
            };
            if (onDone != null) anim.Completed += (_, _) => onDone();
            element.BeginAnimation(UIElement.OpacityProperty, anim);
        }

        // ---------------------------------------------------------------
        // Reactions
        // ---------------------------------------------------------------

        /// <summary>
        /// Wires hover feedback onto a card: it lifts a couple of pixels and
        /// its border warms toward cyan. Call once at construction.
        /// </summary>
        public static void AttachHoverLift(FrameworkElement element, Border? borderToTint = null, double lift = 2)
        {
            if (element == null) return;

            element.MouseEnter += (_, _) =>
            {
                if (!MotionEnabled) return;
                Translate(element, y: -lift, duration: Fast);
                if (borderToTint != null) TintBorder(borderToTint, NovaTheme.HairlineHover);
            };

            element.MouseLeave += (_, _) =>
            {
                if (!MotionEnabled) return;
                Translate(element, y: 0, duration: Fast);
                if (borderToTint != null) TintBorder(borderToTint, NovaTheme.Hairline);
            };
        }

        /// <summary>A quick squash on click, so buttons acknowledge the press before the work starts.</summary>
        public static void AttachPressFeedback(FrameworkElement element, double squash = 0.96)
        {
            if (element == null) return;
            element.RenderTransformOrigin = new Point(0.5, 0.5);

            element.PreviewMouseLeftButtonDown += (_, _) =>
            {
                if (!MotionEnabled) return;
                var scale = EnsureScale(element);
                var anim = new DoubleAnimation
                {
                    To = squash,
                    Duration = new Duration(TimeSpan.FromMilliseconds(70)),
                    EasingFunction = Exit,
                    FillBehavior = FillBehavior.HoldEnd
                };
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
            };

            element.PreviewMouseLeftButtonUp += (_, _) =>
            {
                if (!MotionEnabled) return;
                var scale = EnsureScale(element);
                var anim = new DoubleAnimation
                {
                    To = 1.0,
                    Duration = new Duration(TimeSpan.FromMilliseconds(180)),
                    EasingFunction = Spring,
                    FillBehavior = FillBehavior.HoldEnd
                };
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
            };
        }

        /// <summary>Animates a border's colour rather than swapping the brush, so the change is legible.</summary>
        public static void TintBorder(Border border, Color to, Duration? duration = null)
        {
            if (border == null) return;

            // A frozen shared brush can't animate — give this border its own.
            if (border.BorderBrush is not SolidColorBrush brush || brush.IsFrozen)
            {
                var from = (border.BorderBrush as SolidColorBrush)?.Color ?? NovaTheme.Hairline;
                brush = new SolidColorBrush(from);
                border.BorderBrush = brush;
            }

            if (!MotionEnabled) { brush.Color = to; return; }

            brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation
            {
                To = to,
                Duration = duration ?? Fast,
                EasingFunction = Standard,
                FillBehavior = FillBehavior.HoldEnd
            });
        }

        /// <summary>Animates any solid fill — status dots changing from pending to active, for instance.</summary>
        public static void TintFill(Shape shape, Color to, Duration? duration = null)
        {
            if (shape == null) return;

            if (shape.Fill is not SolidColorBrush brush || brush.IsFrozen)
            {
                var from = (shape.Fill as SolidColorBrush)?.Color ?? NovaTheme.StatusIdle;
                brush = new SolidColorBrush(from);
                shape.Fill = brush;
            }

            if (!MotionEnabled) { brush.Color = to; return; }

            brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation
            {
                To = to,
                Duration = duration ?? Normal,
                EasingFunction = Standard,
                FillBehavior = FillBehavior.HoldEnd
            });
        }

        /// <summary>One bright flash of the glow. Use when a node completes — it marks the change without looping.</summary>
        public static void Flash(UIElement element, Color? color = null)
        {
            if (element == null || !MotionEnabled) return;

            var glow = NovaTheme.Glow(0, 0, color);
            element.Effect = glow;

            glow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation
            {
                From = 4,
                To = 26,
                Duration = new Duration(TimeSpan.FromMilliseconds(140)),
                AutoReverse = true,
                EasingFunction = Standard
            });
            glow.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation
            {
                From = 0,
                To = 0.8,
                Duration = new Duration(TimeSpan.FromMilliseconds(140)),
                AutoReverse = true,
                EasingFunction = Standard
            });
        }

        // ---------------------------------------------------------------
        // Alive
        // ---------------------------------------------------------------

        /// <summary>
        /// A slow, endless swell of the glow. Reserve this for the core orb
        /// and genuinely running agents — it is the app's signal that
        /// something is thinking.
        /// </summary>
        public static DropShadowEffect Breathe(
            UIElement element,
            double minRadius = 12,
            double maxRadius = 30,
            double periodSeconds = 3.2,
            Color? color = null)
        {
            var glow = NovaTheme.Glow(minRadius, 0.5, color);
            if (element != null) element.Effect = glow;
            if (!MotionEnabled) return glow;

            glow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation
            {
                From = minRadius,
                To = maxRadius,
                Duration = new Duration(TimeSpan.FromSeconds(periodSeconds / 2)),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = Standard
            });

            glow.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation
            {
                From = 0.36,
                To = 0.72,
                Duration = new Duration(TimeSpan.FromSeconds(periodSeconds / 2)),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = Standard
            });

            return glow;
        }

        /// <summary>
        /// Marches a dashed stroke along its path, so a connector between two
        /// workflow nodes visibly carries data. Call <see cref="StopFlow"/>
        /// when the step finishes.
        /// </summary>
        public static void FlowAlong(Shape connector, double dashLength = 5, double gapLength = 4, double secondsPerCycle = 0.9)
        {
            if (connector == null) return;

            connector.StrokeDashArray = new DoubleCollection { dashLength, gapLength };
            connector.StrokeDashCap = PenLineCap.Round;

            if (!MotionEnabled) return;

            connector.BeginAnimation(Shape.StrokeDashOffsetProperty, new DoubleAnimation
            {
                From = dashLength + gapLength,
                To = 0,
                Duration = new Duration(TimeSpan.FromSeconds(secondsPerCycle)),
                RepeatBehavior = RepeatBehavior.Forever
            });
        }

        /// <summary>Stops the dash march and returns the connector to a solid line.</summary>
        public static void StopFlow(Shape connector, bool solid = true)
        {
            if (connector == null) return;
            connector.BeginAnimation(Shape.StrokeDashOffsetProperty, null);
            if (solid) connector.StrokeDashArray = null;
        }

        /// <summary>
        /// The pulsing ring behind a live status dot. Returns the ellipse so
        /// the caller can remove it from its parent when the state clears.
        /// </summary>
        public static Ellipse PulseRing(Color color, double size = 8)
        {
            var ring = new Ellipse
            {
                Width = size,
                Height = size,
                Fill = new SolidColorBrush(NovaTheme.WithAlpha(color, 0x99)),
                RenderTransformOrigin = new Point(0.5, 0.5),
                IsHitTestVisible = false
            };

            if (!MotionEnabled) return ring;

            var scale = new ScaleTransform(1, 1);
            ring.RenderTransform = scale;

            var grow = new DoubleAnimation
            {
                From = 1,
                To = 2.6,
                Duration = new Duration(TimeSpan.FromSeconds(1.8)),
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = Enter
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);

            ring.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation
            {
                From = 0.55,
                To = 0,
                Duration = new Duration(TimeSpan.FromSeconds(1.8)),
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = Enter
            });

            return ring;
        }

        // ---------------------------------------------------------------
        // Numbers
        // ---------------------------------------------------------------

        /// <summary>
        /// Rolls a readout from its current value to a new one instead of
        /// snapping. Telemetry that counts feels measured; telemetry that
        /// jumps feels broken.
        /// </summary>
        public static void CountTo(TextBlock target, double to, string format = "0", Duration? duration = null)
        {
            if (target == null) return;

            if (!MotionEnabled)
            {
                target.SetValue(CounterValueProperty, to);
                target.Text = to.ToString(format);
                return;
            }

            target.SetValue(CounterFormatProperty, format);
            var from = (double)target.GetValue(CounterValueProperty);

            target.BeginAnimation(CounterValueProperty, new DoubleAnimation
            {
                From = from,
                To = to,
                Duration = duration ?? Slow,
                EasingFunction = Enter,
                FillBehavior = FillBehavior.HoldEnd
            });
        }

        /// <summary>Backing store for <see cref="CountTo"/>. Animating a double and formatting on change keeps the text crisp.</summary>
        public static readonly DependencyProperty CounterValueProperty =
            DependencyProperty.RegisterAttached(
                "CounterValue",
                typeof(double),
                typeof(NovaMotion),
                new PropertyMetadata(0.0, OnCounterValueChanged));

        private static readonly DependencyProperty CounterFormatProperty =
            DependencyProperty.RegisterAttached(
                "CounterFormat",
                typeof(string),
                typeof(NovaMotion),
                new PropertyMetadata("0"));

        private static void OnCounterValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not TextBlock text) return;
            var format = (string)text.GetValue(CounterFormatProperty) ?? "0";
            text.Text = ((double)e.NewValue).ToString(format);
        }

        // ---------------------------------------------------------------
        // Primitives
        // ---------------------------------------------------------------

        /// <summary>Moves an element to an offset. Used by hover lift and drag snap-back.</summary>
        public static void Translate(FrameworkElement element, double? x = null, double? y = null, Duration? duration = null)
        {
            if (element == null) return;
            var t = EnsureTranslate(element);
            var d = duration ?? Normal;

            if (x.HasValue)
            {
                if (!MotionEnabled) t.X = x.Value;
                else t.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation
                {
                    To = x.Value,
                    Duration = d,
                    EasingFunction = Standard,
                    FillBehavior = FillBehavior.HoldEnd
                });
            }

            if (y.HasValue)
            {
                if (!MotionEnabled) t.Y = y.Value;
                else t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation
                {
                    To = y.Value,
                    Duration = d,
                    EasingFunction = Standard,
                    FillBehavior = FillBehavior.HoldEnd
                });
            }
        }

        /// <summary>
        /// Finds the element's <see cref="TranslateTransform"/>, adding a
        /// <see cref="TransformGroup"/> if it already carries a scale. Without
        /// this, hover lift and press feedback would overwrite each other.
        /// </summary>
        public static TranslateTransform EnsureTranslate(FrameworkElement element)
        {
            var group = EnsureGroup(element);
            foreach (var t in group.Children)
            {
                if (t is TranslateTransform tt) return tt;
            }
            var created = new TranslateTransform();
            group.Children.Add(created);
            return created;
        }

        /// <summary>Same idea for scale.</summary>
        public static ScaleTransform EnsureScale(FrameworkElement element)
        {
            var group = EnsureGroup(element);
            foreach (var t in group.Children)
            {
                if (t is ScaleTransform st) return st;
            }
            var created = new ScaleTransform(1, 1);
            group.Children.Insert(0, created);
            return created;
        }

        private static TransformGroup EnsureGroup(FrameworkElement element)
        {
            if (element.RenderTransform is TransformGroup existing && !existing.IsFrozen)
            {
                return existing;
            }

            var group = new TransformGroup();
            if (element.RenderTransform is Transform current
                && current is not MatrixTransform { Matrix.IsIdentity: true })
            {
                group.Children.Add(current.IsFrozen ? (Transform)current.Clone() : current);
            }
            element.RenderTransform = group;
            return group;
        }

        private static T Freeze<T>(T easing) where T : EasingFunctionBase
        {
            easing.Freeze();
            return easing;
        }
    }
}
