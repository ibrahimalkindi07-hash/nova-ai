using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Nova.Utilities;

namespace Nova.CommandCenter
{
    public sealed class QuickActionsPanel : FrameworkElement
    {
        private WidgetMenu? _menu;

        private static readonly Brush CardBg = Freeze(new SolidColorBrush(Color.FromRgb(0x0E, 0x14, 0x1C)));
        private static readonly Brush CardBorder = Freeze(new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xBF, 0x3B)));
        private static readonly Brush TextPrimary = Freeze(new SolidColorBrush(Color.FromRgb(0xE0, 0xF7, 0xFA)));
        private static readonly Brush TextMuted = Freeze(new SolidColorBrush(Color.FromRgb(0x9C, 0xA8, 0xB4)));
        private static readonly Brush Accent = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xBF, 0x3B))); // Gold/amber
        private static readonly Brush AccentDim = Freeze(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xBF, 0x3B)));
        private static readonly Brush BtnBg = Freeze(new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)));
        private static readonly Brush BtnBorder = Freeze(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xBF, 0x3B)));
        private static readonly Brush BtnHoverBg = Freeze(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xBF, 0x3B)));
        private static readonly Typeface Tf = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private static readonly Typeface TfBold = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        private int _hoveredButtonIndex = -1;

        private static T Freeze<T>(T b) where T : Freezable { b.Freeze(); return b; }

        public QuickActionsPanel()
        {
            IsHitTestVisible = true;
            Width = 310;
            Height = 200;

            _menu = new WidgetMenu(this);
            _menu.HideRequested += () => Hide();
            _menu.MoveRequested += () => MoveRequested?.Invoke();
            _menu.SettingsRequested += () => SettingsRequested?.Invoke();
            _menu.CloseRequested += () => CloseRequested?.Invoke();

            MouseRightButtonUp += OnMouseRightButtonUp;
            MouseLeftButtonUp += OnMouseLeftButtonUp;
            MouseMove += OnMouseMove;
            MouseLeave += (s, e) => { _hoveredButtonIndex = -1; InvalidateVisual(); };
        }

        public event Action? HideRequested;
        public event Action? MoveRequested;
        public event Action? SettingsRequested;
        public event Action? CloseRequested;

        public void Hide() => Visibility = Visibility.Collapsed;
        public void Show() => Visibility = Visibility.Visible;

        private void OnMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_menu != null)
            {
                var pos = e.GetPosition(this);
                _menu.Show(pos);
            }
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            var pos = e.GetPosition(this);
            _hoveredButtonIndex = GetButtonIndexAt(pos);
            InvalidateVisual();
        }

        private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            var pos = e.GetPosition(this);
            int index = GetButtonIndexAt(pos);
            if (index >= 0)
            {
                ExecuteAction(index);
            }
        }

        private int GetButtonIndexAt(Point pos)
        {
            double startY = 38;
            double btnH = 36;
            double spacing = 8;

            for (int i = 0; i < 4; i++)
            {
                double btnY = startY + i * (btnH + 8);
                double btnX = 12;
                double btnW = ActualWidth - 24;
                var rect = new Rect(btnX, btnY, btnW, 36);
                if (rect.Contains(pos)) return i;
            }
            return -1;
        }

        private void ExecuteAction(int index)
        {
            try
            {
                switch (index)
                {
                    case 0: // 🔍 Screen Capture
                        ExecuteScreenCapture();
                        break;
                    case 1: // 📁 Open File
                        ExecuteOpenFile();
                        break;
                    case 2: // 🌐 Web Search
                        ExecuteWebSearch();
                        break;
                    case 3: // ⚡ Run Command
                        ExecuteRunCommand();
                        break;
                }
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "QuickActionsPanel.ExecuteAction");
            }
        }

        private void ExecuteScreenCapture()
        {
            try
            {
                Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Screen Capture");
            }
        }

        private void ExecuteOpenFile()
        {
            try
            {
                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Open File",
                    Filter = "All Files (*.*)|*.*"
                };
                if (dialog.ShowDialog() == true)
                {
                    Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Open File");
            }
        }

        private void ExecuteWebSearch()
        {
            try
            {
                var input = Microsoft.VisualBasic.Interaction.InputBox("Enter search query:", "Web Search", "");
                if (!string.IsNullOrWhiteSpace(input))
                {
                    Process.Start(new ProcessStartInfo($"https://www.google.com/search?q={Uri.EscapeDataString(input)}") { UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Web Search");
            }
        }

        private void ExecuteRunCommand()
        {
            try
            {
                var input = Microsoft.VisualBasic.Interaction.InputBox("Enter command:", "Run Command", "");
                if (!string.IsNullOrWhiteSpace(input))
                {
                    Process.Start(new ProcessStartInfo("cmd.exe", $"/c {input}") { UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Run Command");
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;

            dc.DrawRoundedRectangle(CardBg, new Pen(CardBorder, 1.0), new Rect(0, 0, w, h), 10, 10);

            // Header
            var headerFt = new FormattedText("QUICK ACTIONS", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, TextMuted, 1.0);
            dc.DrawText(headerFt, new Point(12, 10));

            // Divider
            var sepPen = new Pen(new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)), 0.7);
            sepPen.Freeze();
            dc.DrawLine(sepPen, new Point(8, 30), new Point(w - 8, 30));

            // Action buttons
            string[] actions = { "🔍  Screen Capture", "📁  Open File", "🌐  Web Search", "⚡  Run Command" };
            double btnH = 36;
            double spacing = 8;
            double startY = 38;

            for (int i = 0; i < actions.Length; i++)
            {
                double btnY = startY + i * (btnH + spacing);
                double btnX = 12;
                double btnW = w - 24;

                var rect = new Rect(btnX, btnY, btnW, btnH);
                bool isHovered = _hoveredButtonIndex == i;

                dc.DrawRoundedRectangle(
                    isHovered ? BtnHoverBg : BtnBg,
                    new Pen(isHovered ? Accent : BtnBorder, isHovered ? 1.5 : 1.0),
                    rect, 6, 6);

                var ft = new FormattedText(actions[i], System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 11, TextPrimary, 1.0);
                dc.DrawText(ft, new Point(btnX + 16, btnY + (btnH - ft.Height) / 2));
            }
        }
    }
}