using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Nova.Core.Agent;
using TaskStatus = Nova.Core.Agent.TaskStatus;
using Nova.Utilities;

namespace Nova.CommandCenter
{
    /// <summary>
    /// Visual Task Manager panel for the Nova Command Center.
    /// Shows active tasks, their status, progress, and allows control.
    /// </summary>
    public sealed class TaskManagerPanel : FrameworkElement
    {
        private readonly ParallelTaskManager _taskManager;
        private readonly DispatcherTimer _refreshTimer;
        private List<TaskStatusInfo> _currentTasks = new();
        private bool _isHover;
        private Guid? _selectedTaskId;
        private Point _mousePos;
        private WidgetMenu? _menu;

        // Colors - Gold/amber theme
        private static readonly Brush BgBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xB0, 0x0A, 0x0C, 0x10)));
        private static readonly Brush BorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x40, 0x4A, 0x50, 0x58)));
        private static readonly Brush TopHighlight = Freeze(new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)));
        private static readonly Brush HeaderBg = Freeze(new SolidColorBrush(Color.FromRgb(0x0E, 0x14, 0x1C)));
        private static readonly Brush TextPrimary = Freeze(new SolidColorBrush(Color.FromRgb(0xE0, 0xF7, 0xFA)));
        private static readonly Brush TextSecondary = Freeze(new SolidColorBrush(Color.FromRgb(0x9C, 0xA8, 0xB4)));
        private static readonly Brush TextMuted = Freeze(new SolidColorBrush(Color.FromRgb(0x6B, 0x7A, 0x8A)));
        private static readonly Brush AccentBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xBF, 0x3B))); // Gold/amber
        private static readonly Brush SuccessBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x00, 0xC8, 0x53)));
        private static readonly Brush WarningBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xD6, 0x00)));
        private static readonly Brush ErrorBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x52, 0x52)));
        private static readonly Brush RunningBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x29, 0xB6, 0xF6)));
        private static readonly Brush QueuedBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x9C, 0xA8, 0xB4)));
        private static readonly Brush PausedBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x98, 0x00)));
        private static readonly Brush BlockedBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x52, 0x52)));
        private static readonly Typeface Tf = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private static readonly Typeface TfBold = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private static readonly Typeface TfMono = new Typeface(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        private static T Freeze<T>(T b) where T : Freezable { b.Freeze(); return b; }

        public TaskManagerPanel()
        {
            _taskManager = null;
            IsHitTestVisible = true;
            Width = 400;
            Height = 500;
            MinWidth = 350;
            MinHeight = 400;

            // Refresh timer
            _refreshTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _refreshTimer.Tick += (s, e) => RefreshTasks();
            _refreshTimer.Start();

            // Mouse events
            MouseEnter += (s, e) => { _isHover = true; InvalidateVisual(); };
            MouseLeave += (s, e) => { _isHover = false; InvalidateVisual(); };
            MouseLeftButtonUp += OnMouseLeftButtonUp;
            MouseMove += OnMouseMove;

            _menu = new WidgetMenu(this);
            _menu.HideRequested += () => Hide();
            _menu.MoveRequested += () => MoveRequested?.Invoke();
            _menu.SettingsRequested += () => SettingsRequested?.Invoke();
            _menu.CloseRequested += () => CloseRequested?.Invoke();

            MouseRightButtonUp += OnMouseRightButtonUp;
        }

        public TaskManagerPanel(ParallelTaskManager taskManager)
        {
            _taskManager = taskManager ?? throw new ArgumentNullException(nameof(taskManager));
            IsHitTestVisible = true;
            Width = 400;
            Height = 500;
            MinWidth = 350;
            MinHeight = 400;

            // Refresh timer
            _refreshTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _refreshTimer.Tick += (s, e) => RefreshTasks();
            _refreshTimer.Start();

            // Initial load
            RefreshTasks();

            // Mouse events
            MouseEnter += (s, e) => { _isHover = true; InvalidateVisual(); };
            MouseLeave += (s, e) => { _isHover = false; InvalidateVisual(); };
            MouseLeftButtonUp += OnMouseLeftButtonUp;
            MouseMove += OnMouseMove;

            _menu = new WidgetMenu(this);
            _menu.HideRequested += () => Hide();
            _menu.MoveRequested += () => MoveRequested?.Invoke();
            _menu.SettingsRequested += () => SettingsRequested?.Invoke();
            _menu.CloseRequested += () => CloseRequested?.Invoke();

            MouseRightButtonUp += OnMouseRightButtonUp;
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

        private void RefreshTasks()
        {
            if (_taskManager == null)
            {
                _currentTasks.Clear();
                InvalidateVisual();
                return;
            }
            var tasks = _taskManager.GetAllTaskStatus();
            _currentTasks = tasks.ToList();
            InvalidateVisual();
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            _mousePos = e.GetPosition(this);
            InvalidateVisual();
        }

        private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            var pos = e.GetPosition(this);
            HandleClick(pos);
        }

        private void HandleClick(Point pos)
        {
            double y = 40; // Header height
            const double rowHeight = 70;

            // Check if clicked on header (close button)
            if (pos.Y < y && pos.X > ActualWidth - 40)
            {
                Visibility = Visibility.Collapsed;
                return;
            }

            y += 10; // Padding

            foreach (var task in _currentTasks)
            {
                double rowTop = y;
                double rowBottom = y + rowHeight;

                if (pos.Y >= rowTop && pos.Y <= rowBottom)
                {
                    _selectedTaskId = task.TaskId;

                    // Check if clicked on action buttons (right side)
                    double actionX = ActualWidth - 10;
                    double buttonWidth = 80;
                    double buttonSpacing = 5;

                    if (pos.X > actionX - buttonWidth)
                    {
                        // Determine which button based on task status
                        if (task.Status == TaskStatus.Running || task.Status == TaskStatus.Waiting || task.Status == TaskStatus.Queued || task.Status == TaskStatus.Blocked)
                        {
                            if (task.IsPaused)
                            {
                                _taskManager.ResumeTask(task.TaskId);
                            }
                            else
                            {
                                _taskManager.PauseTask(task.TaskId);
                            }
                        }
                        else if (task.Status == TaskStatus.Running || task.Status == TaskStatus.Queued || task.Status == TaskStatus.Waiting)
                        {
                            _taskManager.CancelTask(task.TaskId);
                        }
                    }
                    else if (pos.X > actionX - buttonWidth * 2 - buttonSpacing && task.Status == TaskStatus.Completed)
                    {
                        // Show completed task details
                        ShowTaskDetails(task);
                    }

                    RefreshTasks();
                    return;
                }

                y += rowHeight + 5;
            }

            _selectedTaskId = null;
            InvalidateVisual();
        }

        private void ShowTaskDetails(TaskStatusInfo task)
        {
            var lines = new List<string>
            {
                $"Task: {task.Name}",
                $"ID: {task.TaskId}",
                $"Status: {task.Status}",
                $"Progress: {task.ProgressPercent:F1}%",
                $"Priority: {task.Priority}",
                $"Started: {task.StartedAtUtc?.ToString("yyyy-MM-dd HH:mm:ss") ?? "N/A"}",
                $"Completed: {task.CompletedAtUtc?.ToString("yyyy-MM-dd HH:mm:ss") ?? "N/A"}",
            };

            if (!string.IsNullOrWhiteSpace(task.LastError))
                lines.Add($"Error: {task.LastError}");
            if (task.Dependencies.Count > 0)
                lines.Add($"Dependencies: {string.Join(", ", task.Dependencies)}");

            MessageBox.Show(string.Join("\n", lines), "Task Details", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth;
            double h = ActualHeight;
            if (w <= 0 || h <= 0) return;

            // Background
            dc.DrawRoundedRectangle(BgBrush, new Pen(BorderBrush, 1), new Rect(0, 0, w, h), 8, 8);
            // Soft top inner highlight
            dc.DrawLine(new Pen(TopHighlight, 1.0), new Point(12, 1), new Point(w - 12, 1));

            // Header
            double headerHeight = 40;
            dc.DrawRoundedRectangle(HeaderBg, null, new Rect(0, 0, w, headerHeight), 8, 8);
            dc.DrawRectangle(BorderBrush, null, new Rect(0, headerHeight, w, 1));

            // Title
            var titleText = new FormattedText("TASK MANAGER", System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, TfBold, 13, TextPrimary, 1.0);
            dc.DrawText(titleText, new Point(16, (headerHeight - titleText.Height) / 2));

            // Task count
            var countText = new FormattedText($"{_currentTasks.Count} active", System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Tf, 11, TextSecondary, 1.0);
            dc.DrawText(countText, new Point(w - 16 - countText.Width, (headerHeight - countText.Height) / 2));

            // Close button
            bool isCloseHover = _isHover && _mousePos.X > w - 40 && _mousePos.Y < headerHeight;
            var closeBtn = new FormattedText("✕", System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Tf, 12, isCloseHover ? AccentBrush : TextMuted, 1.0);
            dc.DrawText(closeBtn, new Point(w - 32, (headerHeight - closeBtn.Height) / 2));

            // Task rows
            double y = headerHeight + 10;
            const double rowHeight = 70;
            const double padding = 16;

            foreach (var task in _currentTasks)
            {
                bool isSelected = _selectedTaskId == task.TaskId;
                bool isHovered = false; // Would need mouse position tracking per row

                // Row background
                var rowBg = isSelected
                    ? Freeze(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xBF, 0x3B)))
                    : (isHovered ? Freeze(new SolidColorBrush(Color.FromArgb(0x15, 0xFF, 0xFF, 0xFF))) : Brushes.Transparent);

                dc.DrawRoundedRectangle(rowBg, null, new Rect(padding, y, w - padding * 2, rowHeight), 6, 6);

                // Status indicator
                var statusColor = GetStatusBrush(task.Status, task.IsPaused);
                dc.DrawEllipse(statusColor, null, new Point(padding + 8, y + rowHeight / 2), 6, 6);

                // Task name
                var nameText = new FormattedText(Truncate(task.Name, 30), System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, TfBold, 12, TextPrimary, 1.0);
                dc.DrawText(nameText, new Point(padding + 24, y + 8));

                // Objective (truncated)
                var objText = new FormattedText(Truncate(task.Objective, 50), System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, Tf, 10, TextSecondary, 1.0);
                dc.DrawText(objText, new Point(padding + 24, y + 28));

                // Progress bar
                double progressWidth = (w - padding * 2 - 24) * (task.ProgressPercent / 100.0);
                var progressBg = Freeze(new SolidColorBrush(Color.FromRgb(0x1A, 0x1F, 0x26)));
                dc.DrawRoundedRectangle(progressBg, null, new Rect(padding + 24, y + 48, w - padding * 2 - 48, 6), 3, 3);
                if (task.ProgressPercent > 0)
                {
                    dc.DrawRoundedRectangle(statusColor, null, new Rect(padding + 24, y + 48, Math.Max(6, progressWidth), 6), 3, 3);
                }

                // Progress text
                var progressText = new FormattedText($"{task.ProgressPercent:F0}%", System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, TfMono, 9, TextMuted, 1.0);
                dc.DrawText(progressText, new Point(w - padding - 100, y + 46));

                // Status badge
                var statusText = new FormattedText(task.Status.ToString().ToUpperInvariant(), System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, TfBold, 9, statusColor, 1.0);
                dc.DrawText(statusText, new Point(w - padding - 200, y + 10));

                // Action buttons (Pause/Resume or Cancel)
                if (task.Status == TaskStatus.Running || task.Status == TaskStatus.Waiting || task.Status == TaskStatus.Queued || task.Status == TaskStatus.Blocked)
                {
                    string btnText = task.IsPaused ? "▶ RESUME" : "⏸ PAUSE";
                    var btnBrush = task.IsPaused ? SuccessBrush : WarningBrush;
                    var btnTextFmt = new FormattedText(btnText, System.Globalization.CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, TfBold, 10, TextPrimary, 1.0);
                    double btnX = w - padding - btnTextFmt.Width - 16;
                    double btnY = y + (rowHeight - btnTextFmt.Height) / 2;
                    dc.DrawRoundedRectangle(btnBrush, null, new Rect(btnX - 8, btnY - 4, btnTextFmt.Width + 16, btnTextFmt.Height + 8), 4, 4);
                    dc.DrawText(btnTextFmt, new Point(btnX, btnY));

                    // Cancel button
                    var cancelText = new FormattedText("✕ CANCEL", System.Globalization.CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, TfBold, 10, TextPrimary, 1.0);
                    double cancelX = btnX - cancelText.Width - 20;
                    double cancelY = y + (rowHeight - cancelText.Height) / 2;
                    dc.DrawRoundedRectangle(ErrorBrush, null, new Rect(cancelX - 8, cancelY - 4, cancelText.Width + 16, cancelText.Height + 8), 4, 4);
                    dc.DrawText(cancelText, new Point(cancelX, cancelY));
                }
                else if (task.Status == TaskStatus.Completed || task.Status == TaskStatus.Failed)
                {
                    var detailText = new FormattedText("🔍 DETAILS", System.Globalization.CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, TfBold, 10, TextPrimary, 1.0);
                    double detailX = w - padding - detailText.Width - 16;
                    double detailY = y + (rowHeight - detailText.Height) / 2;
                    var detailBrush = task.Status == TaskStatus.Completed ? SuccessBrush : ErrorBrush;
                    dc.DrawRoundedRectangle(detailBrush, null, new Rect(detailX - 8, detailY - 4, detailText.Width + 16, detailText.Height + 8), 4, 4);
                    dc.DrawText(detailText, new Point(detailX, detailY));
                }

                y += rowHeight + 5;
            }

            // Empty state
            if (_currentTasks.Count == 0)
            {
                var emptyText = new FormattedText("No active tasks", System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, Tf, 13, TextMuted, 1.0);
                dc.DrawText(emptyText, new Point((w - emptyText.Width) / 2, (h - emptyText.Height) / 2));

                var hintText = new FormattedText("Tasks submitted via agent tools will appear here", System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, Tf, 10, TextMuted, 1.0);
                dc.DrawText(hintText, new Point((w - hintText.Width) / 2, (h - hintText.Height) / 2 + 30));
            }
        }

        private Brush GetStatusBrush(TaskStatus status, bool isPaused)
        {
            // Use a tuple of (Status, IsPaused) to distinguish paused from waiting
            return (status, isPaused) switch
            {
                (TaskStatus.Running, _) => RunningBrush,
                (TaskStatus.Queued, _) => QueuedBrush,
                (TaskStatus.Planning, _) => RunningBrush,
                (TaskStatus.Blocked, _) => BlockedBrush,
                (TaskStatus.Completed, _) => SuccessBrush,
                (TaskStatus.Failed, _) => ErrorBrush,
                (TaskStatus.Cancelled, _) => TextMuted,
                (TaskStatus.Waiting, true) => PausedBrush,
                (TaskStatus.Waiting, false) => WarningBrush,
                _ => TextMuted
            };
        }

        private string Truncate(string text, int maxLen)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text.Length <= maxLen ? text : text.Substring(0, maxLen - 3) + "...";
        }
    }
}