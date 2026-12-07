using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Nova.Core.Agent;
using TaskStatus = Nova.Core.Agent.TaskStatus;
using Nova.Utilities;

namespace Nova.CommandCenter
{
    /// <summary>
    /// Represents a workflow node in the visual canvas.
    /// </summary>
    public sealed class WorkflowNode
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty; // "agent", "tool", "service", "trigger", "action"
        public string Icon { get; set; } = string.Empty;
        public Point Position { get; set; }
        public WorkflowNodeStatus Status { get; set; } = WorkflowNodeStatus.Idle;
        public string CurrentAction { get; set; } = string.Empty;
        public double Progress { get; set; } = 0.0;
        public List<Guid> ConnectedTo { get; set; } = new List<Guid>();
        public Dictionary<string, object> Data { get; set; } = new Dictionary<string, object>();

        public WorkflowNode() { }
    }

    public enum WorkflowNodeStatus
    {
        Idle,
        Pending,
        Running,
        Waiting,
        Completed,
        Failed,
        Paused
    }

    /// <summary>
    /// Represents a connection between two workflow nodes.
    /// </summary>
    public sealed class WorkflowConnection
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid FromNodeId { get; set; }
        public Guid ToNodeId { get; set; }
        public ConnectionStatus Status { get; set; } = ConnectionStatus.Idle;
        public double DataFlowProgress { get; set; } = 0.0; // 0.0 to 1.0 for animated data flow
        public DateTime LastActivity { get; set; } = DateTime.MinValue;
    }

    public enum ConnectionStatus
    {
        Idle,
        Active,
        Transferring,
        Completed,
        Failed
    }

    /// <summary>
    /// n8n-style workflow canvas with draggable nodes, animated connections,
    /// pan/zoom, and real-time task visualization.
    /// </summary>
    public sealed class WorkflowCanvas : FrameworkElement
    {
        private readonly ObservableCollection<WorkflowNode> _nodes = new ObservableCollection<WorkflowNode>();
        private readonly ObservableCollection<WorkflowConnection> _connections = new ObservableCollection<WorkflowConnection>();

        // Pan/zoom state
        private Point _panOffset = new Point(0, 0);
        private double _zoom = 1.0;
        private const double MinZoom = 0.25;
        private const double MaxZoom = 3.0;
        private Point _lastMousePos;
        private bool _isPanning;
        private bool _isDraggingNode;
        private WorkflowNode? _draggedNode;
        private Point _dragStartOffset;
        private WorkflowNode? _hoveredNode;
        private WorkflowConnection? _hoveredConnection;
        private Guid? _connectingFromNodeId;
        private Point _connectionStartPoint;

        // Animation
        private double _time;
        private readonly DispatcherTimer _animationTimer;

        // Visual constants
        private const double NodeWidth = 180;
        private const double NodeHeight = 90;
        private const double PortRadius = 8;

        // Colors
        private static readonly Brush CanvasBg = Freeze(new SolidColorBrush(Color.FromArgb(0x00, 0x00, 0x00, 0x00)));
        private static readonly Brush NodeBg = Freeze(new SolidColorBrush(Color.FromArgb(0xE0, 0x0E, 0x14, 0x1C)));
        private static readonly Brush NodeBorder = Freeze(new SolidColorBrush(Color.FromArgb(0x80, 0x4D, 0xD0, 0xE1)));
        private static readonly Brush NodeBorderActive = Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0x4D, 0xD0, 0xE1)));
        private static readonly Brush NodeHoverBorder = Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0xE0, 0xF7, 0xFA)));
        private static readonly Brush ConnectionLine = Freeze(new SolidColorBrush(Color.FromArgb(0x60, 0x4D, 0xD0, 0xE1)));
        private static readonly Brush ConnectionActive = Freeze(new SolidColorBrush(Color.FromArgb(0xC0, 0x4D, 0xD0, 0xE1)));
        private static readonly Brush ConnectionTransfer = Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0xE0, 0xF7, 0xFA)));
        private static readonly Brush NodeBgIdle = Freeze(new SolidColorBrush(Color.FromArgb(0xE0, 0x0E, 0x14, 0x1C)));
        private static readonly Brush NodeBgRunning = Freeze(new SolidColorBrush(Color.FromArgb(0xE0, 0x0A, 0x20, 0x15)));
        private static readonly Brush NodeBgCompleted = Freeze(new SolidColorBrush(Color.FromArgb(0xE0, 0x0A, 0x20, 0x15)));
        private static readonly Brush NodeBgFailed = Freeze(new SolidColorBrush(Color.FromArgb(0xE0, 0x2A, 0x0A, 0x15)));
        private static readonly Brush TextPrimary = Freeze(new SolidColorBrush(Color.FromRgb(0xE0, 0xF7, 0xFA)));
        private static readonly Brush TextMuted = Freeze(new SolidColorBrush(Color.FromRgb(0x9C, 0xA8, 0xB4)));
        private static readonly Brush TextDim = Freeze(new SolidColorBrush(Color.FromRgb(0x60, 0x6C, 0x78)));
        private static readonly Brush Accent = Freeze(new SolidColorBrush(Color.FromRgb(0x4D, 0xD0, 0xE1)));
        private static readonly Brush SuccessBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x00, 0xC8, 0x53)));
        private static readonly Brush WarningBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xD6, 0x00)));
        private static readonly Brush ErrorBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x52, 0x52)));
        private static readonly Brush StatusIdle = Freeze(new SolidColorBrush(Color.FromRgb(0x60, 0x6C, 0x78)));
        private static readonly Brush StatusReady = Freeze(new SolidColorBrush(Color.FromRgb(0x9C, 0xD8, 0xE3)));
        private static readonly Brush StatusRunning = Freeze(new SolidColorBrush(Color.FromRgb(0x29, 0xB6, 0xF6)));
        private static readonly Brush StatusCompleted = Freeze(new SolidColorBrush(Color.FromRgb(0x00, 0xC8, 0x53)));
        private static readonly Brush StatusFailed = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x52, 0x52)));
        private static readonly Brush StatusPaused = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x98, 0x00)));

        private static readonly Typeface Tf = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private static readonly Typeface TfBold = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private static readonly Typeface TfMono = new Typeface(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        private static T Freeze<T>(T b) where T : Freezable { b.Freeze(); return b; }

        public IReadOnlyList<WorkflowNode> Nodes => _nodes;
        public IReadOnlyList<WorkflowConnection> Connections => _connections;

        public event Action<WorkflowNode>? NodeClicked;
        public event Action<WorkflowNode>? NodeDoubleClicked;
        public event Action<WorkflowConnection>? ConnectionClicked;

        public WorkflowCanvas()
        {
            ClipToBounds = true;
            Focusable = true;

            _animationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _animationTimer.Tick += (s, e) =>
            {
                _time += 0.016;
                InvalidateVisual();
            };
            _animationTimer.Start();

            // Mouse events
            MouseMove += OnMouseMove;
            MouseLeftButtonDown += OnMouseLeftButtonDown;
            MouseLeftButtonUp += OnMouseLeftButtonUp;
            MouseRightButtonDown += OnMouseRightButtonDown;
            MouseRightButtonUp += OnMouseRightButtonUp;
            MouseWheel += OnMouseWheel;
            MouseLeave += (s, e) => { InvalidateVisual(); };
            KeyDown += OnKeyDown;

            _menu = new WidgetMenu(this);
            _menu.HideRequested += () => Hide();
            _menu.MoveRequested += () => MoveRequested?.Invoke();
            _menu.SettingsRequested += () => SettingsRequested?.Invoke();
            _menu.CloseRequested += () => CloseRequested?.Invoke();
        }

        private WidgetMenu? _menu;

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

        public void Start() { }
        public void Stop() { }

        // --- Node Management ---

        public WorkflowNode AddNode(string name, string type, Point position, string icon = "")
        {
            var node = new WorkflowNode
            {
                Name = name,
                Type = type,
                Position = position,
                Icon = icon
            };
            _nodes.Add(node);
            InvalidateVisual();
            return node;
        }

        public void RemoveNode(Guid nodeId)
        {
            var node = _nodes.FirstOrDefault(n => n.Id == nodeId);
            if (node != null)
            {
                _nodes.Remove(node);
                // Remove connections to/from this node
                var toRemove = _connections.Where(c => c.FromNodeId == nodeId || c.ToNodeId == nodeId).ToList();
                foreach (var conn in toRemove)
                {
                    _connections.Remove(conn);
                }
                InvalidateVisual();
            }
        }

        public WorkflowNode? GetNodeAt(Point pos)
        {
            for (int i = _nodes.Count - 1; i >= 0; i--)
            {
                var node = _nodes[i];
                var nodeRect = new Rect(node.Position.X, node.Position.Y, NodeWidth, NodeHeight);
                if (nodeRect.Contains(pos))
                    return node;
            }
            return null;
        }

        public void ConnectNodes(Guid fromNodeId, Guid toNodeId)
        {
            if (_connections.Any(c => c.FromNodeId == fromNodeId && c.ToNodeId == toNodeId))
                return;

            _connections.Add(new WorkflowConnection
            {
                FromNodeId = fromNodeId,
                ToNodeId = toNodeId
            });
            InvalidateVisual();
        }

        public void RemoveConnection(Guid connectionId)
        {
            var conn = _connections.FirstOrDefault(c => c.Id == connectionId);
            if (conn != null)
            {
                _connections.Remove(conn);
                InvalidateVisual();
            }
        }

        // --- Pan/Zoom ---

        public void ResetView()
        {
            _panOffset = new Point(0, 0);
            _zoom = 1.0;
            InvalidateVisual();
        }

        public void FitToContent()
        {
            if (_nodes.Count == 0) return;

            double minX = double.MaxValue, minY = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue;

            foreach (var node in _nodes)
            {
                minX = Math.Min(minX, node.Position.X);
                minY = Math.Min(minY, node.Position.Y);
                maxX = Math.Max(maxX, node.Position.X + NodeWidth);
                maxY = Math.Max(maxY, node.Position.Y + NodeHeight);
            }

            double contentW = maxX - minX;
            double contentH = maxY - minY;
            double padding = 50;

            double scaleX = (ActualWidth - padding * 2) / contentW;
            double scaleY = (ActualHeight - padding * 2) / contentH;
            _zoom = Math.Min(scaleX, scaleY);
            _zoom = Math.Clamp(_zoom, MinZoom, MaxZoom);

            _panOffset = new Point(
                -minX * _zoom + (ActualWidth - contentW * _zoom) / 2,
                -minY * _zoom + (ActualHeight - contentH * _zoom) / 2
            );
            InvalidateVisual();
        }

        // --- Mouse Event Handlers ---

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            Point pos = e.GetPosition(this);
            _lastMousePos = pos;

            // Update hover states
            UpdateHoverStates(pos);
            InvalidateVisual();
        }

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            Point pos = e.GetPosition(this);
            Focus();

            var node = GetNodeAt(pos);
            if (node != null)
            {
                _isDraggingNode = true;
                _draggedNode = node;
                _dragStartOffset = new Point(pos.X - node.Position.X, pos.Y - node.Position.Y);
                InvalidateVisual();
                e.Handled = true;
                return;
            }

            // Start panning
            _isPanning = true;
            _lastMousePos = pos;
            CaptureMouse();
            InvalidateVisual();
        }

        private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            Point pos = e.GetPosition(this);

            if (_isDraggingNode && _draggedNode != null)
            {
                _isDraggingNode = false;
                _draggedNode = null;
                InvalidateVisual();
                e.Handled = true;
                return;
            }

            if (_isPanning)
            {
                _isPanning = false;
                ReleaseMouseCapture();
                InvalidateVisual();
                return;
            }

            // Check for node click
            var node = GetNodeAt(pos);
            if (node != null)
            {
                NodeClicked?.Invoke(node);
            }

            // Check for connection click
            var connection = GetConnectionAt(pos);
            if (connection != null)
            {
                ConnectionClicked?.Invoke(connection);
            }

            InvalidateVisual();
        }

        private void OnMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            Point pos = e.GetPosition(this);
            var node = GetNodeAt(pos);

            if (node != null)
            {
                // Show context menu for node
                ShowNodeContextMenu(node, pos);
                e.Handled = true;
            }
        }

        private void OnMouseWheel(object sender, MouseWheelEventArgs e)
        {
            Point pos = e.GetPosition(this);
            double zoomFactor = e.Delta > 0 ? 1.1 : 1.0 / 1.1;
            double newZoom = Math.Clamp(_zoom * zoomFactor, MinZoom, MaxZoom);

            // Zoom towards mouse position
            Point relativePos = new Point(
                (pos.X - _panOffset.X) / _zoom,
                (pos.Y - _panOffset.Y) / _zoom);
            _zoom = newZoom;
            _panOffset = new Point(
                pos.X - relativePos.X * _zoom,
                pos.Y - relativePos.Y * _zoom
            );

            InvalidateVisual();
            e.Handled = true;
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Delete:
                    if (_hoveredNode != null)
                    {
                        RemoveNode(_hoveredNode.Id);
                    }
                    break;
                case Key.Escape:
                    _connectingFromNodeId = null;
                    _hoveredNode = null;
                    _hoveredConnection = null;
                    InvalidateVisual();
                    break;
                case Key.F:
                    FitToContent();
                    break;
                case Key.R:
                    ResetView();
                    break;
                case Key.Add:
                case Key.OemPlus:
                    {
                        double zoomFactor = 1.2;
                        double newZoom = Math.Clamp(_zoom * 1.2, MinZoom, MaxZoom);
                        Point center = new Point(ActualWidth / 2, ActualHeight / 2);
                        Point relativePos = new Point(
                            (ActualWidth / 2 - _panOffset.X) / _zoom,
                            (ActualHeight / 2 - _panOffset.Y) / _zoom);
                        _zoom = newZoom;
                        _panOffset = new Point(
                            ActualWidth / 2 - relativePos.X * _zoom,
                            ActualHeight / 2 - relativePos.Y * _zoom
                        );
                        InvalidateVisual();
                    }
                    break;
                case Key.Subtract:
                case Key.OemMinus:
                    {
                        double zoomFactor = 1.0 / 1.2;
                        double newZoom = Math.Clamp(_zoom * (1.0 / 1.2), MinZoom, MaxZoom);
                        Point center = new Point(ActualWidth / 2, ActualHeight / 2);
                        Point relativePos = new Point(
                            (ActualWidth / 2 - _panOffset.X) / _zoom,
                            (ActualHeight / 2 - _panOffset.Y) / _zoom);
                        _zoom = newZoom;
                        _panOffset = new Point(
                            ActualWidth / 2 - relativePos.X * _zoom,
                            ActualHeight / 2 - relativePos.Y * _zoom
                        );
                        InvalidateVisual();
                    }
                    break;
            }
        }

        // --- Hit Testing ---

        private void UpdateHoverStates(Point pos)
        {
            _hoveredNode = GetNodeAt(pos);
            _hoveredConnection = GetConnectionAt(pos);
        }

        private WorkflowConnection? GetConnectionAt(Point pos)
        {
            foreach (var conn in _connections)
            {
                var fromNode = _nodes.FirstOrDefault(n => n.Id == conn.FromNodeId);
                var toNode = _nodes.FirstOrDefault(n => n.Id == conn.ToNodeId);
                if (fromNode == null || toNode == null) continue;

                Point from = new Point(
                    fromNode.Position.X + NodeWidth / 2,
                    fromNode.Position.Y + NodeHeight / 2);
                Point to = new Point(
                    toNode.Position.X + NodeWidth / 2,
                    toNode.Position.Y + NodeHeight / 2);

                double dist = DistanceToLine(pos, from, to);
                if (dist < 5) // 5px tolerance
                    return conn;
            }
            return null;
        }

        private static double DistanceToLine(Point p, Point a, Point b)
        {
            double len = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            if (len < 0.001) return Math.Sqrt((p.X - a.X) * (p.X - a.X) + (p.Y - a.Y) * (p.Y - a.Y));

            double t = ((p.X - a.X) * (b.X - a.X) + (p.Y - a.Y) * (b.Y - a.Y)) / (len * len);
            t = Math.Clamp(t, 0, 1);
            double projX = a.X + t * (b.X - a.X);
            double projY = a.Y + t * (b.Y - a.Y);
            return Math.Sqrt((p.X - projX) * (p.X - projX) + (p.Y - projY) * (p.Y - projY));
        }

        private void ShowNodeContextMenu(WorkflowNode node, Point pos)
        {
            NovaActivityBus.Publish("WORKFLOW", $"Node context menu: {node.Name}");
        }

        // --- Rendering ---

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;

            // Background
            var bgBrush = new SolidColorBrush(Color.FromArgb(0x00, 0x00, 0x00, 0x00));
            bgBrush.Freeze();
            dc.DrawRectangle(bgBrush, null, new Rect(0, 0, ActualWidth, ActualHeight));

            // Apply pan/zoom transform
            dc.PushTransform(new MatrixTransform(_zoom, 0, 0, _zoom, _panOffset.X, _panOffset.Y));

            // Draw grid background
            DrawGridBackground(dc);

            // Draw connections first (behind nodes)
            foreach (var conn in _connections)
            {
                DrawConnection(dc, conn);
            }

            // Draw nodes
            foreach (var node in _nodes)
            {
                DrawNode(dc, node);
            }

            // Draw temporary connection being created
            if (_connectingFromNodeId.HasValue)
            {
                var fromNode = _nodes.FirstOrDefault(n => n.Id == _connectingFromNodeId);
                if (fromNode != null)
                {
                    Point from = new Point(
                        fromNode.Position.X + NodeWidth / 2,
                        fromNode.Position.Y + NodeHeight / 2);
                    var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x80, 0x4D, 0xD0, 0xE1)), 2);
                    pen.Freeze();
                    dc.DrawLine(pen, new Point(fromNode.Position.X + NodeWidth / 2, fromNode.Position.Y + NodeHeight / 2), _connectionStartPoint);
                }
            }

            dc.Pop(); // Pop transform
        }

        private void DrawGridBackground(DrawingContext dc)
        {
            double spacing = 50;
            var gridBrush = new SolidColorBrush(Color.FromArgb(0x08, 0x4D, 0xD0, 0xE1));
            gridBrush.Freeze();
            var pen = new Pen(gridBrush, 0.5);
            pen.Freeze();

            // Calculate visible grid bounds in world coordinates
            var transform = new MatrixTransform(_zoom, 0, 0, _zoom, _panOffset.X, _panOffset.Y);
            var invTransform = transform.Value;
            invTransform.Invert();

            Point topLeft = invTransform.Transform(new Point(0, 0));
            Point bottomRight = invTransform.Transform(new Point(ActualWidth, ActualHeight));

            double minX = Math.Floor(Math.Min(0, topLeft.X) / 50) * 50;
            double maxX = Math.Ceiling(Math.Max(ActualWidth, bottomRight.X) / 50) * 50;
            double minY = Math.Floor(Math.Min(0, topLeft.Y) / 50) * 50;
            double maxY = Math.Ceiling(Math.Max(ActualHeight, bottomRight.Y) / 50) * 50;

            for (double x = minX; x <= maxX; x += 50)
            {
                dc.DrawLine(pen, new Point(x, minY), new Point(x, maxY));
            }
            for (double y = minY; y <= maxY; y += 50)
            {
                dc.DrawLine(pen, new Point(minX, y), new Point(maxX, y));
            }
        }

        private void DrawNode(DrawingContext dc, WorkflowNode node)
        {
            bool isHovered = _hoveredNode?.Id == node.Id;

            // Node background
            Brush bgBrush = GetNodeBackgroundBrush(node.Status);
            Brush borderBrush = GetNodeBorderBrush(node.Status, false);

            dc.DrawRoundedRectangle(
                bgBrush,
                new Pen(borderBrush, 1.5),
                new Rect(node.Position.X, node.Position.Y, NodeWidth, NodeHeight),
                8, 8);

            // Status indicator
            Brush statusBrush = GetStatusBrush(node.Status);
            dc.DrawEllipse(GetStatusBrush(node.Status), null,
                new Point(node.Position.X + 16, node.Position.Y + 16), 6, 6);

            // Icon
            if (!string.IsNullOrEmpty(node.Icon))
            {
                var iconFt = new FormattedText(node.Icon, System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, TfBold, 20, TextPrimary, 1.0);
                dc.DrawText(iconFt, new Point(node.Position.X + 16, node.Position.Y + 12));
            }

            // Name
            var nameFt = new FormattedText(node.Name, System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, TfBold, 13, TextPrimary, 1.0);
            dc.DrawText(nameFt, new Point(node.Position.X + 40, node.Position.Y + 10));

            // Type
            var typeFt = new FormattedText(node.Type, System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Tf, 9, TextMuted, 1.0);
            dc.DrawText(typeFt, new Point(node.Position.X + 40, node.Position.Y + 30));

            // Current action
            if (!string.IsNullOrEmpty(node.CurrentAction))
            {
                var actionFt = new FormattedText(node.CurrentAction, System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, Tf, 9, TextDim, 1.0);
                dc.DrawText(actionFt, new Point(node.Position.X + 40, node.Position.Y + 50));
            }

            // Progress bar
            if (node.Progress > 0 && node.Progress < 100)
            {
                double barW = (NodeWidth - 24) * (node.Progress / 100.0);
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x40, 0x4D, 0xD0, 0xE1)), null,
                    new Rect(node.Position.X + 12, node.Position.Y + NodeHeight - 10, NodeWidth - 24, 4), 2, 2);
                if (node.Progress > 0)
                {
                    dc.DrawRoundedRectangle(Accent, null,
                        new Rect(node.Position.X + 12, node.Position.Y + NodeHeight - 10, Math.Max(4, (NodeWidth - 24) * (node.Progress / 100.0)), 4), 2, 2);
                }
            }

            // Status badge
            var statusText = node.Status.ToString().ToUpperInvariant();
            var statusFt = new FormattedText(statusText, System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, TfBold, 8, GetStatusBrush(node.Status), 1.0);
            dc.DrawText(statusFt, new Point(NodeWidth - statusFt.Width - 12, 8));
        }

        private Brush GetNodeBackgroundBrush(WorkflowNodeStatus status)
        {
            return status switch
            {
                WorkflowNodeStatus.Running => NodeBgRunning,
                WorkflowNodeStatus.Completed => NodeBgCompleted,
                WorkflowNodeStatus.Failed => NodeBgFailed,
                _ => NodeBgIdle
            };
        }

        private Brush GetNodeBorderBrush(WorkflowNodeStatus status, bool isHovered)
        {
            if (isHovered) return NodeHoverBorder;
            return status switch
            {
                WorkflowNodeStatus.Running => NodeBorderActive,
                WorkflowNodeStatus.Completed => SuccessBrush,
                WorkflowNodeStatus.Failed => ErrorBrush,
                _ => NodeBorder
            };
        }

        private Brush GetStatusBrush(WorkflowNodeStatus status)
        {
            return status switch
            {
                WorkflowNodeStatus.Idle => StatusIdle,
                WorkflowNodeStatus.Pending => StatusReady,
                WorkflowNodeStatus.Running => StatusRunning,
                WorkflowNodeStatus.Waiting => WarningBrush,
                WorkflowNodeStatus.Completed => StatusCompleted,
                WorkflowNodeStatus.Failed => StatusFailed,
                WorkflowNodeStatus.Paused => StatusPaused,
                _ => StatusIdle
            };
        }

        private void DrawConnection(DrawingContext dc, WorkflowConnection conn)
        {
            var fromNode = _nodes.FirstOrDefault(n => n.Id == conn.FromNodeId);
            var toNode = _nodes.FirstOrDefault(n => n.Id == conn.ToNodeId);
            if (fromNode == null || toNode == null) return;

            Point from = new Point(
                fromNode.Position.X + NodeWidth / 2,
                fromNode.Position.Y + NodeHeight / 2);
            Point to = new Point(
                toNode.Position.X + NodeWidth / 2,
                toNode.Position.Y + NodeHeight / 2);

            // Connection line color based on status
            Brush lineBrush = conn.Status switch
            {
                ConnectionStatus.Active => ConnectionActive,
                ConnectionStatus.Transferring => ConnectionTransfer,
                ConnectionStatus.Completed => SuccessBrush,
                ConnectionStatus.Failed => ErrorBrush,
                _ => ConnectionLine
            };

            var linePen = new Pen(lineBrush, 2.0);
            linePen.Freeze();

            // Draw curved connection
            DrawCurvedConnection(dc, from, to, linePen);

            // Data flow particle
            if (conn.Status == ConnectionStatus.Transferring && conn.DataFlowProgress > 0)
            {
                double t = conn.DataFlowProgress;
                Point p = LerpPoint(from, to, t);
                var particleBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0xE0, 0xF7, 0xFA));
                particleBrush.Freeze();
                dc.DrawEllipse(particleBrush, null, p, 4, 4);
            }
        }

        private static Point LerpPoint(Point a, Point b, double t)
        {
            double u = 1 - t;
            double x = u * u * a.X + 2 * u * t * (a.X + (b.X - a.X) * 0.5) + t * t * b.X;
            double y = u * u * a.Y + 2 * u * t * (a.Y + (b.Y - a.Y) * 0.5) + t * t * b.Y;
            return new Point(x, y);
        }

        private void DrawCurvedConnection(DrawingContext dc, Point a, Point b, Pen pen)
        {
            // Quadratic bezier with a midpoint offset perpendicular to the
            // line, so the curve arcs slightly outward — gives the
            // network an "orbit" feel rather than straight lines.
            var mid = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1) len = 1;
            var perp = new Point(-dy / len, dx / len);
            double curveAmount = Math.Min(40, len * 0.18);
            var ctrl = new Point(mid.X + perp.X * curveAmount, mid.Y + perp.Y * curveAmount);
            var geom = new StreamGeometry();
            using (var ctx = geom.Open())
            {
                ctx.BeginFigure(a, false, false);
                ctx.QuadraticBezierTo(ctrl, b, true, false);
            }
            geom.Freeze();
            dc.DrawGeometry(null, pen, geom);
        }

        public void SetTaskManager(ParallelTaskManager taskManager)
        {
            if (taskManager == null) return;

            // Clear existing nodes
            _nodes.Clear();
            _connections.Clear();

            var tasks = taskManager.GetAllTaskStatus().ToList();
            var nodeMap = new Dictionary<Guid, WorkflowNode>();

            // Create nodes for each task
            double startX = 50;
            double startY = 50;
            double xSpacing = 220;
            double ySpacing = 120;
            int col = 0;
            int row = 0;

            foreach (var task in tasks)
            {
                var node = new WorkflowNode
                {
                    Id = task.TaskId,
                    Name = task.Name,
                    Type = task.Status.ToString().ToLowerInvariant(),
                    Position = new Point(startX + col * xSpacing, startY + row * ySpacing),
                    Status = MapTaskStatus(task.Status, task.IsPaused),
                    CurrentAction = task.Objective,
                    Progress = task.ProgressPercent / 100.0
                };
                _nodes.Add(node);
                nodeMap[task.TaskId] = node;

                col++;
                if (col >= 3)
                {
                    col = 0;
                    row++;
                }
            }

            // Create connections based on dependencies
            foreach (var task in tasks)
            {
                if (nodeMap.TryGetValue(task.TaskId, out var toNode))
                {
                    foreach (var depId in task.Dependencies)
                    {
                        if (nodeMap.TryGetValue(depId, out var fromNode))
                        {
                            _connections.Add(new WorkflowConnection
                            {
                                FromNodeId = fromNode.Id,
                                ToNodeId = toNode.Id,
                                Status = ConnectionStatus.Active
                            });
                        }
                    }
                }
            }

            InvalidateVisual();
            FitToContent();
        }

        private static WorkflowNodeStatus MapTaskStatus(TaskStatus status, bool isPaused)
        {
            if (isPaused) return WorkflowNodeStatus.Paused;
            return status switch
            {
                TaskStatus.Running => WorkflowNodeStatus.Running,
                TaskStatus.Queued => WorkflowNodeStatus.Pending,
                TaskStatus.Planning => WorkflowNodeStatus.Pending,
                TaskStatus.Waiting => WorkflowNodeStatus.Waiting,
                TaskStatus.Blocked => WorkflowNodeStatus.Failed,
                TaskStatus.Completed => WorkflowNodeStatus.Completed,
                TaskStatus.Failed => WorkflowNodeStatus.Failed,
                TaskStatus.Cancelled => WorkflowNodeStatus.Idle,
                _ => WorkflowNodeStatus.Idle
            };
        }
    }
}