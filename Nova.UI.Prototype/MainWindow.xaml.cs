using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Nova.Core;

namespace Nova.UI
{
    public partial class MainWindow : Window
    {
        private bool _isTaskMode = false;

        public MainWindow()
        {
            InitializeComponent();
            
            Title = "Nova";
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
            ResizeMode = ResizeMode.CanResize;
            Background = System.Windows.Media.Brushes.Black;

            // Wire up chat input
            if (ChatInput != null)
            {
                ChatInput.MessageSubmitted += OnChatMessageSubmitted;
            }

            // Listen for agent phase changes
            Core.NovaStateManager.StateChanged += OnNovaStateChanged;
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var settingsWindow = new Nova.UI.Settings.SettingsWindow();
                settingsWindow.Owner = this;
                settingsWindow.ShowDialog();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Settings error: {ex.Message}");
            }
        }

        private void OnChatMessageSubmitted(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            
            // Enter task mode when user sends a message
            if (!_isTaskMode)
            {
                EnterTaskMode();
            }
            
            // Submit to agent/orchestrator - just log for now
            // Actual backend integration would be done via the orchestrator
            try
            {
                Nova.Utilities.Logger.LogInfo($"Chat message: {message}");
            }
            catch { }
        }

        private void OnNovaStateChanged(NovaState newState)
        {
            Dispatcher.Invoke(() =>
            {
                switch (newState)
                {
                    case NovaState.Active:
                    case NovaState.Thinking:
                        if (!_isTaskMode) EnterTaskMode();
                        break;
                    case NovaState.Idle:
                    case NovaState.Listening:
                    case NovaState.Speaking:
                    case NovaState.Sleep:
                        if (_isTaskMode) ExitTaskMode();
                        break;
                }
            });
        }

        private void EnterTaskMode()
        {
            _isTaskMode = true;
            
            // Animate NovaCore: shrink and move to top-right
            var coreScaleAnim = new DoubleAnimation(1.0, 0.35, TimeSpan.FromMilliseconds(600))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };
            var coreTranslateXAnim = new DoubleAnimation(0, GetTopRightX(), TimeSpan.FromMilliseconds(600))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };
            var coreTranslateYAnim = new DoubleAnimation(0, GetTopRightY(), TimeSpan.FromMilliseconds(600))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };

            CoreScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, coreScaleAnim);
            CoreScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, coreScaleAnim);
            CoreTranslateTransform.BeginAnimation(TranslateTransform.XProperty, coreTranslateXAnim);
            CoreTranslateTransform.BeginAnimation(TranslateTransform.YProperty, coreTranslateYAnim);

            // Fade in WorkflowCanvas
            WorkflowCanvas.Visibility = Visibility.Visible;
            var canvasScaleAnim = new DoubleAnimation(0.1, 1.0, TimeSpan.FromMilliseconds(600))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
                BeginTime = TimeSpan.FromMilliseconds(200)
            };
            var canvasFadeAnim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(600))
            {
                BeginTime = TimeSpan.FromMilliseconds(200)
            };
            
            CanvasScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, canvasScaleAnim);
            CanvasScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, canvasScaleAnim);
            WorkflowCanvas.BeginAnimation(UIElement.OpacityProperty, canvasFadeAnim);

            // Show task mode indicator
            TaskModeIndicator.Visibility = Visibility.Visible;
        }

        private void ExitTaskMode()
        {
            _isTaskMode = false;

            // Animate NovaCore: grow and move back to center
            var coreScaleAnim = new DoubleAnimation(0.35, 1.0, TimeSpan.FromMilliseconds(600))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };
            var coreTranslateXAnim = new DoubleAnimation(GetTopRightX(), 0, TimeSpan.FromMilliseconds(600))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };
            var coreTranslateYAnim = new DoubleAnimation(GetTopRightY(), 0, TimeSpan.FromMilliseconds(600))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };

            CoreScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, coreScaleAnim);
            CoreScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, coreScaleAnim);
            CoreTranslateTransform.BeginAnimation(TranslateTransform.XProperty, coreTranslateXAnim);
            CoreTranslateTransform.BeginAnimation(TranslateTransform.YProperty, coreTranslateYAnim);

            // Fade out WorkflowCanvas
            var canvasScaleAnim = new DoubleAnimation(1.0, 0.1, TimeSpan.FromMilliseconds(400))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };
            var canvasFadeAnim = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(400));
            
            CanvasScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, canvasScaleAnim);
            CanvasScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, canvasScaleAnim);
            WorkflowCanvas.BeginAnimation(UIElement.OpacityProperty, canvasFadeAnim);

            // Hide task mode indicator
            TaskModeIndicator.Visibility = Visibility.Collapsed;

            // Collapse canvas after animation
            var timer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(500)
            };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                WorkflowCanvas.Visibility = Visibility.Collapsed;
            };
            timer.Start();
        }

        private double GetTopRightX()
        {
            double windowWidth = ActualWidth > 0 ? ActualWidth : 1920;
            double coreWidth = 280;
            double centerX = windowWidth / 2.0;
            double targetX = windowWidth - coreWidth * 0.35 - 40;
            return targetX - centerX;
        }

        private double GetTopRightY()
        {
            double windowHeight = ActualHeight > 0 ? ActualHeight : 1080;
            double centerY = windowHeight / 2.0;
            double targetY = 60;
            return targetY - centerY;
        }

        protected override void OnClosed(EventArgs e)
        {
            Core.NovaStateManager.StateChanged -= OnNovaStateChanged;
            base.OnClosed(e);
        }
    }
}