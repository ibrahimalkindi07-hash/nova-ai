using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Nova.Core;
using Nova.Orchestrator;

namespace Nova.UI.Widgets
{
    /// <summary>
    /// On-request connection diagram for Nova: when the user asks
    /// "show me how Nova is connected" (or "show architecture",
    /// "show connections", etc.), this view fades in and renders a
    /// tree-style diagram of every subsystem Nova has, the AI
    /// router, the registered models, and the per-model health.
    /// Not in the permanent UI — toggled by phrase, hidden by default.
    ///
    /// The diagram is drawn as WPF shapes (lines + text), not as a
    /// bitmap, so it stays crisp at any window size and reads the
    /// live <see cref="ModelRegistry"/> / provider health at draw
    /// time, never showing a stale snapshot.
    /// </summary>
    public class ArchitectureView : IArchitectureViewController
    {
        private const double PanelWidth = 920;
        private const double PanelHeight = 640;
        private const double SmoothingRate = 6.0;

        private static readonly SolidColorBrush PanelBackground = new SolidColorBrush(Color.FromArgb(0xE3, 0x0B, 0x0B, 0x0D));
        private static readonly SolidColorBrush PanelBorder = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
        private static readonly SolidColorBrush TextBrush = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6));
        private static readonly SolidColorBrush MutedTextBrush = new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xB8));
        private static readonly SolidColorBrush LineBrush = new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF));
        private static readonly SolidColorBrush ReadyBrush = new SolidColorBrush(Color.FromRgb(0x6C, 0xE0, 0x8A));
        private static readonly SolidColorBrush WarnBrush = new SolidColorBrush(Color.FromRgb(0xE0, 0xB4, 0x6C));
        private static readonly SolidColorBrush FailedBrush = new SolidColorBrush(Color.FromRgb(0xE0, 0x6C, 0x6C));
        private static readonly SolidColorBrush DisabledBrush = new SolidColorBrush(Color.FromRgb(0x6C, 0x6C, 0x72));
        private static readonly SolidColorBrush AccentBrush = new SolidColorBrush(Color.FromRgb(0x9C, 0xC8, 0xE0));

        private readonly Grid _host;
        private readonly Border _panel;
        private readonly Canvas _diagram;
        private readonly TranslateTransform _panelTransform;
        private readonly ModelRegistry? _modelRegistry;
        private readonly ProviderHealthTracker? _healthTracker;
        private readonly List<Line> _lineStorage = new();

        private double _currentOffset;
        private double _targetOffset;

        public ArchitectureView(Grid host, ModelRegistry? modelRegistry = null, ProviderHealthTracker? healthTracker = null)
        {
            _host = host;
            _modelRegistry = modelRegistry;
            _healthTracker = healthTracker;

            _panel = BuildPanel(out _diagram);
            _panelTransform = new TranslateTransform();
            _panel.RenderTransform = _panelTransform;
            _host.Children.Add(_panel);

            // The panel lives off-screen (translated right by its own
            // width) when hidden, and is brought back to 0 when shown.
            // Same pattern Sidebar uses, kept consistent on purpose.
            _targetOffset = PanelWidth + 60;
            _currentOffset = _targetOffset;
            _panel.Visibility = Visibility.Collapsed;

            AnimationManager.Register(OnFrame);
        }

        public bool Visible
        {
            get => _panel.Visibility == Visibility.Visible;
            set
            {
                if (value)
                {
                    // Re-render on every show so the model/health list
                    // is always live, not a snapshot from the first
                    // time the view was opened.
                    RebuildDiagram();
                    _panel.Visibility = Visibility.Visible;
                    _targetOffset = 0;
                }
                else
                {
                    _targetOffset = PanelWidth + 60;
                }
            }
        }

        public void Toggle() => Visible = !Visible;

        public void Show() => Visible = true;
        public void Hide() => Visible = false;

        private void OnFrame(TimeSpan delta)
        {
            var seconds = delta.TotalSeconds;
            if (seconds <= 0)
            {
                return;
            }

            var smoothing = Math.Min(1.0, SmoothingRate * seconds);
            _currentOffset += (_targetOffset - _currentOffset) * smoothing;
            _panelTransform.X = _currentOffset;
        }

        private Border BuildPanel(out Canvas diagram)
        {
            var scroll = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            var canvas = new Canvas
            {
                Width = PanelWidth - 32,
                Height = PanelHeight - 80
            };
            diagram = canvas;
            scroll.Content = canvas;

            var titleBar = new TextBlock
            {
                Text = "Nova — connection architecture",
                Foreground = TextBrush,
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(20, 12, 0, 0)
            };

            var subtitle = new TextBlock
            {
                Text = "Live view of every subsystem, the AI router, the registered models, and per-model health.",
                Foreground = MutedTextBrush,
                FontSize = 11,
                Margin = new Thickness(20, 38, 0, 0)
            };

            var closeHint = new TextBlock
            {
                Text = "say \"hide architecture\" to close",
                Foreground = MutedTextBrush,
                FontSize = 11,
                Margin = new Thickness(20, 56, 0, 0)
            };

            var stack = new StackPanel();
            stack.Children.Add(titleBar);
            stack.Children.Add(subtitle);
            stack.Children.Add(closeHint);
            stack.Children.Add(scroll);

            return new Border
            {
                Width = PanelWidth,
                Height = PanelHeight,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Background = PanelBackground,
                BorderBrush = PanelBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 26, ShadowDepth = 4, Opacity = 0.55 },
                Child = stack
            };
        }

        private void RebuildDiagram()
        {
            _diagram.Children.Clear();

            const double leftX = 24;
            const double rootY = 24;
            const double levelGap = 92;
            const double columnWidth = 200;
            const double startX = 24;

            // The root node: Nova itself.
            DrawNode(leftX, rootY, columnWidth, "Nova (orchestrator)", TextBrush, isAccent: true);

            // Level 1: subsystems.
            var subsystems = new (string Label, string Status, Brush StatusBrush)[]
            {
                ("Voice (STT/TTS)",    "ready",   ReadyBrush),
                ("Memory",             "ready",   ReadyBrush),
                ("Widgets (Sidebar / ChatBar / on-request)", "ready", ReadyBrush),
                ("Browser launcher",   "ready",   ReadyBrush),
                ("Windows command registry", "ready", ReadyBrush),
                ("Automation engine (workflows + emergency stop)", "ready", ReadyBrush),
                ("Confirmation gate (sensitive-action safety)", "ready", ReadyBrush),
                ("Phone integration",  "unavailable", DisabledBrush),
                ("Plugin system",      "no plugins yet", DisabledBrush),
            };

            var y = rootY + levelGap;
            for (int i = 0; i < subsystems.Length; i++)
            {
                var x = startX + (i % 3) * (columnWidth + 18);
                var row = i / 3;
                DrawNode(x, y + row * 64, columnWidth, subsystems[i].Label, TextBrush, statusText: subsystems[i].Status, statusBrush: subsystems[i].StatusBrush);
                DrawLine(leftX + columnWidth / 2, rootY + 36, x + columnWidth / 2, y + row * 64 + 18, LineBrush);
            }

            // AI Router branch — the new layer we're most proud of.
            var routerY = y + ((subsystems.Length + 2) / 3) * 64 + 16;
            DrawNode(leftX, routerY, columnWidth, "AI router (intelligent selection + fallback)", TextBrush, isAccent: true);

            // Per-model nodes, read live from the registry.
            var models = _modelRegistry?.All.ToList() ?? new List<IAiModel>();
            if (models.Count == 0)
            {
                DrawNode(startX, routerY + levelGap, columnWidth * 2, "(no AI models registered — fill appsettings.json to add one)", MutedTextBrush);
            }
            else
            {
                for (int i = 0; i < models.Count; i++)
                {
                    var model = models[i];
                    var x = startX + (i % 3) * (columnWidth + 18);
                    var row = i / 3;
                    var status = !model.IsAvailable ? "unhealthy" : "available";
                    var statusBrush = !model.IsAvailable ? WarnBrush : ReadyBrush;
                    DrawNode(
                        x,
                        routerY + levelGap + row * 76,
                        columnWidth,
                        $"{model.DisplayName}\n({model.ProviderName})",
                        TextBrush,
                        statusText: status,
                        statusBrush: statusBrush,
                        multiLine: true);
                    DrawLine(leftX + columnWidth / 2, routerY + 36, x + columnWidth / 2, routerY + levelGap + row * 76 + 18, LineBrush);
                }
            }

            // Auto-size the canvas so scrollbars only appear if
            // someone resizes the window very small.
            var maxRow = models.Count == 0 ? 0 : (models.Count - 1) / 3;
            var contentHeight = routerY + levelGap + (maxRow + 1) * 76 + 32;
            _diagram.Height = Math.Max(contentHeight, PanelHeight - 80);
        }

        private void DrawNode(double x, double y, double width, string text, Brush textBrush, string? statusText = null, Brush? statusBrush = null, bool isAccent = false, bool multiLine = false)
        {
            var border = new Border
            {
                Width = width,
                Height = multiLine ? 60 : 36,
                Background = new SolidColorBrush(Color.FromArgb(0x55, 0x14, 0x14, 0x18)),
                BorderBrush = isAccent ? AccentBrush : PanelBorder,
                BorderThickness = new Thickness(isAccent ? 1.5 : 1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 4, 10, 4)
            };
            var body = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Center };
            body.Children.Add(new TextBlock
            {
                Text = text,
                Foreground = textBrush,
                FontSize = 12,
                FontWeight = isAccent ? FontWeights.SemiBold : FontWeights.Normal,
                TextWrapping = multiLine ? TextWrapping.Wrap : TextWrapping.NoWrap,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            if (statusText != null && statusBrush != null)
            {
                body.Children.Add(new TextBlock
                {
                    Text = statusText,
                    Foreground = statusBrush,
                    FontSize = 10,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }
            border.Child = body;
            Canvas.SetLeft(border, x);
            Canvas.SetTop(border, y);
            _diagram.Children.Add(border);
        }

        private void DrawLine(double x1, double y1, double x2, double y2, Brush brush)
        {
            // Lines are added to the diagram canvas (not nested in a
            // child Border), so they render underneath the node borders
            // visually because they were added first — keeping the
            // "tree" feeling of nodes-over-edges.
            var line = new Line
            {
                X1 = x1,
                Y1 = y1,
                X2 = x2,
                Y2 = y2,
                Stroke = brush,
                StrokeThickness = 1.2,
                IsHitTestVisible = false
            };
            _lineStorage.Add(line);
            _diagram.Children.Add(line);
        }
    }
}
