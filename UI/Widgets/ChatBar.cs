using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Nova.Utilities;

namespace Nova.UI.Widgets
{
    /// <summary>
    /// The permanent bottom input bar — replaces the old floating Chat
    /// widget as the primary way to type to Nova when voice isn't
    /// available or preferred. sendMessage is the exact same delegate
    /// straight into NovaOrchestrator.HandleUserInputAsync that voice
    /// input and the old chat widget both used (MainWindow.
    /// SendChatMessageAsync) — this only supplies the input box and a
    /// one-line status readout, not any new send/routing logic.
    /// </summary>
    public class ChatBar
    {
        private const double BarHeight = 52;
        private const double BarWidth = 680;
        private const string PlaceholderText = "Message Nova...";

        private static readonly SolidColorBrush BarBackground = new SolidColorBrush(Color.FromArgb(0xE3, 0x0B, 0x0B, 0x0D));
        private static readonly SolidColorBrush BarBorder = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
        private static readonly SolidColorBrush PlaceholderBrush = new SolidColorBrush(Color.FromRgb(0x8A, 0x8A, 0x90));
        private static readonly SolidColorBrush StatusBrush = new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xB8));

        private readonly TextBox _input;
        private readonly TextBlock _statusLine;
        private readonly Func<string, Task<string>> _sendMessage;

        public ChatBar(Grid host, Func<string, Task<string>> sendMessage)
        {
            _sendMessage = sendMessage;

            _statusLine = new TextBlock
            {
                Foreground = StatusBrush,
                FontSize = 12,
                // Single line with ellipsis, not wrapping — keeps this
                // bar's total footprint small and predictable so it
                // reliably clears the voice visualizer above it,
                // regardless of how long a reply is.
                TextWrapping = TextWrapping.NoWrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                MaxWidth = BarWidth,
                Margin = new Thickness(0, 0, 0, 10),
                Visibility = Visibility.Collapsed
            };

            var bar = BuildBar(out _input, out var sendButton);

            var stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                // Anchors the whole bar to the bottom of the window,
                // clear of the voice visualizer and the orb above it —
                // without this the bar would render at the top of
                // RootGrid instead (StackPanel's default position when
                // no vertical alignment is set).
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 34)
            };
            stack.Children.Add(_statusLine);
            stack.Children.Add(bar);
            host.Children.Add(stack);

            sendButton.PreviewMouseLeftButtonDown += (s, e) => Send();
            _input.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    Send();
                }
            };
        }

        private Border BuildBar(out TextBox input, out Border sendButton)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            input = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CaretBrush = Brushes.White,
                FontSize = 14,
                VerticalContentAlignment = VerticalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            SetPlaceholder(input);
            Grid.SetColumn(input, 0);
            grid.Children.Add(input);

            var arrow = new TextBlock
            {
                Text = "\u2191", // ↑
                Foreground = Brushes.Black,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            sendButton = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(18),
                Background = Brushes.White,
                Cursor = Cursors.Hand,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = arrow
            };
            Grid.SetColumn(sendButton, 1);
            grid.Children.Add(sendButton);

            return new Border
            {
                Width = BarWidth,
                Height = BarHeight,
                CornerRadius = new CornerRadius(BarHeight / 2),
                Background = BarBackground,
                BorderBrush = BarBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(22, 0, 8, 0),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 22, ShadowDepth = 3, Opacity = 0.5 },
                Child = grid
            };
        }

        private static void SetPlaceholder(TextBox box)
        {
            box.Text = PlaceholderText;
            box.Foreground = PlaceholderBrush;

            box.GotFocus += (s, e) =>
            {
                if (box.Text == PlaceholderText)
                {
                    box.Text = string.Empty;
                    box.Foreground = Brushes.White;
                }
            };

            box.LostFocus += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(box.Text))
                {
                    box.Text = PlaceholderText;
                    box.Foreground = PlaceholderBrush;
                }
            };
        }

        private async void Send()
        {
            var text = _input.Text.Trim();
            if (string.IsNullOrEmpty(text) || text == PlaceholderText)
            {
                return;
            }

            _input.Text = string.Empty;
            _input.IsEnabled = false;

            _statusLine.Text = $"You: {text}";
            _statusLine.Visibility = Visibility.Visible;

            try
            {
                var reply = await _sendMessage(text);
                _statusLine.Text = string.IsNullOrWhiteSpace(reply) ? _statusLine.Text : $"Nova: {reply}";
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Chat bar send");
                _statusLine.Text = "Something went wrong sending that.";
            }
            finally
            {
                _input.IsEnabled = true;
                if (string.IsNullOrEmpty(_input.Text))
                {
                    _input.Text = PlaceholderText;
                    _input.Foreground = PlaceholderBrush;
                }

                _input.Focus();
            }
        }
    }
}
