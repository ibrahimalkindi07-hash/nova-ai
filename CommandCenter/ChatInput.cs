using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Nova.UI;

namespace Nova.CommandCenter
{
    /// <summary>
    /// Primary chat input bar positioned at the bottom of the dashboard.
    /// Accepts user text input and dispatches it via the orchestrator.
    /// </summary>
    public class ChatInput : FrameworkElement
    {
        private const string Placeholder = "Message Nova...";

        private TextBox _inputBox;
        private Border _sendButton;
        private Action<string> _onSend;
        private bool _sendButtonHovered = false;

        public event Action<string>? MessageSubmitted;

        public ChatInput()
        {
            _onSend = _ => { };

            _inputBox = new TextBox
            {
                FontSize = 14,
                Background = new SolidColorBrush(Color.FromArgb(0xAA, 0x0A, 0x0C, 0x10)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0x4A, 0x50, 0x58)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10),
                Height = 36,
                VerticalContentAlignment = VerticalAlignment.Center,
                CaretBrush = Brushes.White,
                Text = Placeholder,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8A, 0x8A, 0x90)),
            };
            _inputBox.GotFocus += OnGotFocus;
            _inputBox.LostFocus += OnLostFocus;
            _inputBox.KeyDown += OnKeyDown;

            _sendButton = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xBF, 0x3B)),
                Child = new TextBlock
                {
                    Text = "➤",
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x0A, 0x14, 0x1E)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                }
            };
            _sendButton.MouseEnter += (s, e) => { _sendButtonHovered = true; InvalidateVisual(); };
            _sendButton.MouseLeave += (s, e) => { _sendButtonHovered = false; InvalidateVisual(); };
            _sendButton.MouseLeftButtonUp += (s, e) => SendMessage();
        }

        private void OnGotFocus(object sender, RoutedEventArgs e)
        {
            if (_inputBox.Text == Placeholder)
            {
                _inputBox.Text = string.Empty;
                _inputBox.Foreground = Brushes.White;
            }
        }

        private void OnLostFocus(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_inputBox.Text))
            {
                _inputBox.Text = Placeholder;
                _inputBox.Foreground = new SolidColorBrush(Color.FromRgb(0x8A, 0x8A, 0x90));
            }
        }

        private void OnKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                SendMessage();
            }
        }

        private void SendMessage()
        {
            var text = _inputBox.Text.Trim();
            if (!string.IsNullOrEmpty(text) && text != Placeholder)
            {
                _onSend(text);
                MessageSubmitted?.Invoke(text);
                _inputBox.Text = Placeholder;
                _inputBox.Foreground = new SolidColorBrush(Color.FromRgb(0x8A, 0x8A, 0x90));
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);

            double w = ActualWidth;
            double h = ActualHeight;
            if (w <= 0 || h <= 0) return;

            var bg = new SolidColorBrush(Color.FromArgb(0xAA, 0x0A, 0x0C, 0x10));
            dc.DrawRectangle(bg, null, new Rect(0, 0, w, h));

            // Vibe: extremely subtle non-gold border. The send
            // button keeps the gold accent (it's the primary action).
            var borderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0x4A, 0x50, 0x58));
            dc.DrawRectangle(bg, new Pen(borderBrush, 1.0), new Rect(0, 0, w, h));

            double inputX = 10;
            double inputY = 10;
            double inputW = w - 60;
            double inputH = h - 20;

            var inputBg = new SolidColorBrush(Color.FromArgb(0xAA, 0x0A, 0x0C, 0x10));
            dc.DrawRoundedRectangle(inputBg, new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0x4A, 0x50, 0x58)), 1.0),
                new Rect(inputX, inputY, inputW, inputH), 6, 6);

            var placeholderBrush = new SolidColorBrush(Color.FromRgb(0x8A, 0x8A, 0x90));
            if (_inputBox.Text != Placeholder)
                placeholderBrush = Brushes.White;

            dc.DrawText(
                new FormattedText(_inputBox.Text, CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight, new Typeface("Segoe UI"), 14, placeholderBrush, 1.0),
                new Point(inputX + 10, inputY + 8));

            // Draw send button
            double btnX = w - 50;
            double btnY = (h - 36) / 2;
            var btnBg = new SolidColorBrush(_sendButtonHovered ? Color.FromArgb(0xCC, 0xFF, 0xBF, 0x3B) : Color.FromArgb(0x80, 0xFF, 0xBF, 0x3B));
            dc.DrawRoundedRectangle(btnBg, null, new Rect(btnX, btnY, 36, 36), 6, 6);

            var arrowFt = new FormattedText("➤", CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, new Typeface("Segoe UI"), 14,
                new SolidColorBrush(Color.FromRgb(0x0A, 0x14, 0x1E)), 1.0);
            dc.DrawText(arrowFt, new Point(btnX + 18 - arrowFt.Width / 2, btnY + 18 - arrowFt.Height / 2));
        }

        internal void SetSendHandler(Action<string> onSend)
        {
            _onSend = onSend;
        }
    }
}