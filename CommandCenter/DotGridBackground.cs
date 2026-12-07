using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Nova.CommandCenter
{
    /// <summary>
    /// Structured dot grid background - perfectly aligned rows and columns,
    /// consistent dot size and brightness. Clean technical background.
    /// </summary>
    public sealed class DotGridBackground : FrameworkElement
    {
        private readonly DispatcherTimer _animationTimer;
        private readonly double _dotSpacing = 40.0;
        private readonly double _dotRadius = 2.0;
        private readonly Brush _dotBrush = new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF));
        private readonly Brush _bgBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0x00));

        public DotGridBackground()
        {
            ClipToBounds = true;
            IsHitTestVisible = false;

            _animationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _animationTimer.Tick += (s, e) => InvalidateVisual();
            _animationTimer.Start();
        }

        public void Start() { _animationTimer.Start(); }
        public void Stop() { _animationTimer.Stop(); }

        public void Render(DrawingContext dc) => OnRender(dc);

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;

            // Black / near-black background
            dc.DrawRectangle(_bgBrush, null, new Rect(0, 0, w, h));

            // REAL structured grid: perfectly aligned rows and columns
            // Calculate exact number of columns/rows based on spacing
            int cols = Math.Max(1, (int)Math.Ceiling(w / _dotSpacing));
            int rows = Math.Max(1, (int)Math.Ceiling(h / _dotSpacing));

            // Consistent dot size, equal spacing
            for (int col = 0; col < cols; col++)
            {
                double x = col * _dotSpacing;
                for (int row = 0; row < rows; row++)
                {
                    double y = row * _dotSpacing;
                    // White/light-gray dots, slightly brighter than before, consistent size
                    dc.DrawEllipse(_dotBrush, null, new Point(x, y), _dotRadius, _dotRadius);
                }
            }
        }
    }
}