using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Nova.UI;

namespace Nova.UI.Widgets
{
    /// <summary>
    /// The chrome every widget appears inside: a header (title + pin /
    /// hide / close), a content area hosting whatever FrameworkElement
    /// the widget provides, and a resize grip. Handles its own dragging
    /// and resizing directly against Canvas.Left/Top — WidgetHost only
    /// ever creates one of these and places it on the shared canvas; it
    /// never has to implement move/resize itself.
    ///
    /// Its background is a procedurally-drawn rounded-rect Path rather
    /// than a plain Border fill, because the edge facing the orb subtly
    /// bulges toward it when the widget is dragged nearby — see the
    /// orb-proximity block below.
    /// </summary>
    public class WidgetFrame : Border
    {
        // Named MinFrameWidth/MinFrameHeight (not MinWidth/MinHeight) on
        // purpose — FrameworkElement already declares public MinWidth/
        // MinHeight properties, and reusing those names for private
        // resize-floor constants would silently hide the inherited
        // members (CS0108) rather than genuinely relate to them.
        private const double MinFrameWidth = 190;
        private const double MinFrameHeight = 130;
        private const double HeaderHeight = 30;
        private const double GripSize = 14;
        private const double CornerRadiusPx = 10;

        // How close (in canvas pixels, center-to-center) the widget needs
        // to get to the orb before its facing edge starts curving toward
        // it, and how far that edge bulges at the closest point. Kept
        // small on purpose — "subtle and slight, not extreme".
        private const double OrbProximityRadius = 260;
        private const double MaxOrbBend = 12;
        private const double BendSmoothingRate = 6.0;

        private static int s_zCounter = 1;

        private readonly Canvas _hostCanvas;
        private readonly FrameworkElement? _orbReference;
        private readonly Path _shapePath;
        private readonly Button _pinButton;

        private bool _isDraggingHeader;
        private Point _dragStartMouse;
        private double _dragStartLeft;
        private double _dragStartTop;

        private bool _isResizing;
        private Point _resizeStartMouse;
        private double _resizeStartWidth;
        private double _resizeStartHeight;

        private double _currentBend;
        private WidgetBendSide _bendSide = WidgetBendSide.None;

        public string WidgetId { get; }
        public bool IsPinned { get; private set; }

        /// <summary>Which corner this widget auto-repositions to on window
        /// resize. Cleared to None as soon as the user drags it.</summary>
        public WidgetCorner Anchor { get; set; }

        public event Action<string>? HideRequested;
        public event Action<string>? CloseRequested;

        public WidgetFrame(Canvas hostCanvas, string widgetId, string title, FrameworkElement content, WidgetCorner anchor, FrameworkElement? orbReference = null)
        {
            _hostCanvas = hostCanvas;
            _orbReference = orbReference;
            WidgetId = widgetId;
            Anchor = anchor;

            // The Border itself stays fully transparent and only carries
            // the drop shadow; the visible rounded (and possibly bent)
            // shape is drawn by _shapePath underneath the header/content.
            Background = Brushes.Transparent;
            BorderThickness = new Thickness(0);
            Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 18, ShadowDepth = 4, Opacity = 0.5 };

            _shapePath = new Path
            {
                // Extremely dark, neutral matte black — not the old
                // purple-tinted near-black — so widgets blend into the
                // matte-black interface instead of standing out as a
                // colored panel.
                Fill = new SolidColorBrush(Color.FromArgb(0xE6, 0x0B, 0x0B, 0x0D)),
                Stroke = UnpinnedBorderBrush(),
                StrokeThickness = 1
            };

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(HeaderHeight) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var header = BuildHeader(title, out _pinButton);
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            var contentHost = new ContentPresenter
            {
                Content = content,
                Margin = new Thickness(10, 6, 10, 10)
            };
            Grid.SetRow(contentHost, 1);
            root.Children.Add(contentHost);

            var grip = BuildResizeGrip();
            Grid.SetRow(grip, 0);
            Grid.SetRowSpan(grip, 2);
            root.Children.Add(grip);

            var visual = new Grid();
            visual.Children.Add(_shapePath);
            visual.Children.Add(root);

            Child = visual;

            MouseLeftButtonDown += (s, e) => BringToFront(this);

            if (_orbReference != null)
            {
                AnimationManager.Register(OnOrbProximityFrame);
            }
        }

        public static void BringToFront(WidgetFrame frame)
        {
            Panel.SetZIndex(frame, ++s_zCounter);
        }

        /// <summary>
        /// Must be called when this frame is actually closed (not just
        /// hidden) — unlike the orb/particles, widgets are created and
        /// destroyed dynamically, so without this every closed widget
        /// would stay registered with AnimationManager forever.
        /// </summary>
        public void StopAnimating()
        {
            if (_orbReference != null)
            {
                AnimationManager.Unregister(OnOrbProximityFrame);
            }
        }

        /// <summary>
        /// Every frame: measures the widget's current distance from the
        /// orb, and eases the bend of whichever edge faces it toward a
        /// target proportional to how close it is (zero beyond
        /// OrbProximityRadius). The "facing edge" is whichever of the
        /// four is most aligned with the direction to the orb — a
        /// simplification that can, in the rare case of crossing an
        /// exact diagonal from the orb, swap which edge is bending
        /// rather than blending continuously between two edges. Given
        /// how small MaxOrbBend is, that's not noticeable in practice.
        /// </summary>
        private void OnOrbProximityFrame(TimeSpan delta)
        {
            var seconds = delta.TotalSeconds;
            if (seconds <= 0 || _orbReference == null || Visibility != Visibility.Visible)
            {
                return;
            }

            double targetBend = 0;
            var targetSide = _bendSide;

            var w = Width;
            var h = Height;
            var left = Canvas.GetLeft(this);
            var top = Canvas.GetTop(this);

            if (!double.IsNaN(w) && !double.IsNaN(h) && w > 0 && h > 0 &&
                !double.IsNaN(left) && !double.IsNaN(top) && _orbReference.IsVisible)
            {
                try
                {
                    var widgetCenter = new Point(left + (w / 2), top + (h / 2));
                    var orbCenter = _orbReference.TranslatePoint(
                        new Point(_orbReference.ActualWidth / 2, _orbReference.ActualHeight / 2), _hostCanvas);

                    var dx = orbCenter.X - widgetCenter.X;
                    var dy = orbCenter.Y - widgetCenter.Y;
                    var distance = Math.Sqrt((dx * dx) + (dy * dy));

                    if (distance < OrbProximityRadius)
                    {
                        targetBend = MaxOrbBend * (1 - (distance / OrbProximityRadius));
                        targetSide = Math.Abs(dx) >= Math.Abs(dy)
                            ? (dx < 0 ? WidgetBendSide.Left : WidgetBendSide.Right)
                            : (dy < 0 ? WidgetBendSide.Top : WidgetBendSide.Bottom);
                    }
                }
                catch (InvalidOperationException)
                {
                    // Orb not yet measured / not part of the visual tree — skip this frame.
                }
            }

            if (targetBend < 0.1)
            {
                // Keep easing out on the side we were already bending,
                // rather than snapping the side away right as it reaches zero.
                targetSide = _currentBend > 0.1 ? _bendSide : WidgetBendSide.None;
            }

            _bendSide = targetSide;

            var smoothing = Math.Min(1.0, BendSmoothingRate * seconds);
            _currentBend += (targetBend - _currentBend) * smoothing;
            if (_currentBend < 0.05)
            {
                _currentBend = 0;
            }

            UpdateShape();
        }

        private void UpdateShape()
        {
            var w = Width;
            var h = Height;
            if (double.IsNaN(w) || double.IsNaN(h) || w <= 0 || h <= 0)
            {
                return;
            }

            var radius = Math.Min(CornerRadiusPx, Math.Min(w, h) / 4);

            var topLeft = new Point(radius, 0);
            var topRight = new Point(w - radius, 0);
            var rightTop = new Point(w, radius);
            var rightBottom = new Point(w, h - radius);
            var bottomRight = new Point(w - radius, h);
            var bottomLeft = new Point(radius, h);
            var leftBottom = new Point(0, h - radius);
            var leftTop = new Point(0, radius);

            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(topLeft, true, true);

                AddEdge(ctx, topLeft, topRight, _bendSide == WidgetBendSide.Top ? new Vector(0, -_currentBend) : default);
                ctx.ArcTo(rightTop, new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);

                AddEdge(ctx, rightTop, rightBottom, _bendSide == WidgetBendSide.Right ? new Vector(_currentBend, 0) : default);
                ctx.ArcTo(bottomRight, new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);

                AddEdge(ctx, bottomRight, bottomLeft, _bendSide == WidgetBendSide.Bottom ? new Vector(0, _currentBend) : default);
                ctx.ArcTo(leftBottom, new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);

                AddEdge(ctx, leftBottom, leftTop, _bendSide == WidgetBendSide.Left ? new Vector(-_currentBend, 0) : default);
                ctx.ArcTo(topLeft, new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);
            }

            geometry.Freeze();
            _shapePath.Data = geometry;
        }

        private static void AddEdge(StreamGeometryContext ctx, Point from, Point to, Vector bulgeOffset)
        {
            if (bulgeOffset.Length < 0.1)
            {
                ctx.LineTo(to, true, false);
                return;
            }

            var mid = new Point(
                ((from.X + to.X) / 2) + bulgeOffset.X,
                ((from.Y + to.Y) / 2) + bulgeOffset.Y);

            ctx.QuadraticBezierTo(mid, to, true, false);
        }

        private UIElement BuildHeader(string title, out Button pinButton)
        {
            var header = new Grid { Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleBlock = new TextBlock
            {
                Text = title,
                Foreground = Brushes.White,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            Grid.SetColumn(titleBlock, 0);
            header.Children.Add(titleBlock);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            };

            pinButton = MakeHeaderButton("\U0001F4CC", "Pin"); // 📌
            pinButton.Opacity = 0.5;
            pinButton.Click += (s, e) => TogglePin();
            buttons.Children.Add(pinButton);

            var hideButton = MakeHeaderButton("\u2013", "Hide"); // –
            hideButton.Click += (s, e) => HideRequested?.Invoke(WidgetId);
            buttons.Children.Add(hideButton);

            var closeButton = MakeHeaderButton("\u2715", "Close"); // ✕
            closeButton.Click += (s, e) => CloseRequested?.Invoke(WidgetId);
            buttons.Children.Add(closeButton);

            Grid.SetColumn(buttons, 1);
            header.Children.Add(buttons);

            header.MouseLeftButtonDown += Header_MouseLeftButtonDown;
            header.MouseMove += Header_MouseMove;
            header.MouseLeftButtonUp += Header_MouseLeftButtonUp;

            return header;
        }

        private static Button MakeHeaderButton(string symbol, string tooltip)
        {
            return new Button
            {
                Content = symbol,
                ToolTip = tooltip,
                Width = 22,
                Height = 22,
                Margin = new Thickness(2, 0, 0, 0),
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                FontSize = 11,
                Cursor = Cursors.Hand
            };
        }

        private void TogglePin()
        {
            IsPinned = !IsPinned;
            _pinButton.Opacity = IsPinned ? 1.0 : 0.5;
            _shapePath.Stroke = IsPinned ? PinnedBorderBrush() : UnpinnedBorderBrush();
        }

        // White/near-white outlines, not the old purple accent — thin
        // and restrained per the matte-black + white interface direction;
        // brighter (more opaque) once pinned rather than a different color.
        private static SolidColorBrush UnpinnedBorderBrush() => new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF));
        private static SolidColorBrush PinnedBorderBrush() => new SolidColorBrush(Color.FromArgb(0xC8, 0xFF, 0xFF, 0xFF));

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _isDraggingHeader = true;
            Anchor = WidgetCorner.None; // manual placement from here on
            BringToFront(this);

            _dragStartMouse = e.GetPosition(_hostCanvas);
            _dragStartLeft = Canvas.GetLeft(this);
            _dragStartTop = Canvas.GetTop(this);

            ((UIElement)sender).CaptureMouse();
            e.Handled = true;
        }

        private void Header_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDraggingHeader)
            {
                return;
            }

            var current = e.GetPosition(_hostCanvas);
            var newLeft = _dragStartLeft + (current.X - _dragStartMouse.X);
            var newTop = _dragStartTop + (current.Y - _dragStartMouse.Y);

            Canvas.SetLeft(this, Math.Max(0, newLeft));
            Canvas.SetTop(this, Math.Max(0, newTop));
        }

        private void Header_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _isDraggingHeader = false;
            ((UIElement)sender).ReleaseMouseCapture();
        }

        private UIElement BuildResizeGrip()
        {
            var grip = new Rectangle
            {
                Width = GripSize,
                Height = GripSize,
                Fill = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 3, 3),
                Cursor = Cursors.SizeNWSE
            };

            grip.MouseLeftButtonDown += (s, e) =>
            {
                _isResizing = true;
                BringToFront(this);
                _resizeStartMouse = e.GetPosition(_hostCanvas);
                _resizeStartWidth = Width;
                _resizeStartHeight = Height;
                grip.CaptureMouse();
                e.Handled = true;
            };

            grip.MouseMove += (s, e) =>
            {
                if (!_isResizing)
                {
                    return;
                }

                var current = e.GetPosition(_hostCanvas);
                Width = Math.Max(MinFrameWidth, _resizeStartWidth + (current.X - _resizeStartMouse.X));
                Height = Math.Max(MinFrameHeight, _resizeStartHeight + (current.Y - _resizeStartMouse.Y));
            };

            grip.MouseLeftButtonUp += (s, e) =>
            {
                _isResizing = false;
                grip.ReleaseMouseCapture();
            };

            return grip;
        }
    }
}
