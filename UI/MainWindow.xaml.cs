using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Nova.CommandCenter;
using Nova.Core;

namespace Nova.UI
{
    public partial class MainWindow : Window
    {
        private bool _isTaskMode;
        private readonly ScaleTransform _avatarScale = new(1, 1);
        private RetractableSidebar _leftSidebar = null!;
        private RetractableSidebar _rightSidebar = null!;

        public MainWindow()
        {
            InitializeComponent();

            Background = MaroonTheme.FieldBrush;
            Avatar.RenderTransformOrigin = new Point(0.5, 0.5);
            Avatar.RenderTransform = _avatarScale;

            var firstName = Environment.UserName;
            GreetingTitle.Text = string.IsNullOrWhiteSpace(firstName) ? "Hello!  👋" : $"Hello {firstName}!  👋";

            BuildSidebars();
            RestorePreferences();

            ChatInput.MessageSubmitted += OnChatMessageSubmitted;
            NovaStateManager.StateChanged += OnNovaStateChanged;
            Avatar.BindToNovaState();
        }

        // ------------------------------------------------------------------
        // Sidebar content — same panels as before, parameterless
        // constructors preserved exactly so whatever backend wiring they
        // already do (service lookups, event subscriptions) is untouched.
        // ------------------------------------------------------------------

        private void BuildSidebars()
        {
            _leftSidebar = new RetractableSidebar(SidebarSide.Left, expandedWidth: 320);
            LeftSidebarSlot.Children.Add(_leftSidebar);

            _rightSidebar = new RetractableSidebar(SidebarSide.Right, expandedWidth: 320);
            RightSidebarSlot.Children.Add(_rightSidebar);

            var leftStack = new StackPanel();
            leftStack.Children.Add(new SystemMonitorCard { Width = 300, Height = 400, Margin = new Thickness(0, 0, 0, 12) });
            leftStack.Children.Add(new TaskManagerPanel { Width = 300, Height = 280, Margin = new Thickness(0, 0, 0, 12) });
            _leftSidebar.SetContent(new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = leftStack
            });

            var rightStack = new StackPanel();
            rightStack.Children.Add(new IntelligencePanel { Width = 300, Height = 500, Margin = new Thickness(0, 0, 0, 12) });
            rightStack.Children.Add(new SpotifyWidget { Width = 300, Height = 220, Margin = new Thickness(0, 0, 0, 12) });
            rightStack.Children.Add(new SystemInfoPanel { Width = 300, Height = 220, Margin = new Thickness(0, 0, 0, 12) });
            _rightSidebar.SetContent(new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = rightStack
            });

            _leftSidebar.ExpandedChanged += expanded => UiPreferences.LeftSidebarExpanded = expanded;
            _rightSidebar.ExpandedChanged += expanded => UiPreferences.RightSidebarExpanded = expanded;
        }

        private void RestorePreferences()
        {
            _leftSidebar.SetExpanded(UiPreferences.LeftSidebarExpanded, animate: false);
            _rightSidebar.SetExpanded(UiPreferences.RightSidebarExpanded, animate: false);

            var chatVisible = UiPreferences.ChatBarVisible;
            ChatBarArea.Visibility = chatVisible ? Visibility.Visible : Visibility.Collapsed;
            ChatBarRestore.Visibility = chatVisible ? Visibility.Collapsed : Visibility.Visible;
        }

        // ------------------------------------------------------------------
        // Settings
        // ------------------------------------------------------------------

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var settingsWindow = new Nova.UI.Settings.SettingsWindow { Owner = this };
                settingsWindow.ShowDialog();
            }
            catch (Exception ex)
            {
                Utilities.ErrorHandler.Handle(ex, "Opening settings");
            }
        }

        // ------------------------------------------------------------------
        // Chat bar — temporary and removable, per spec. The bar itself is
        // never Nova's only interface; hiding it just removes the visible
        // affordance, it doesn't touch voice or any other input path.
        // ------------------------------------------------------------------

        private void ChatBarToggle_Click(object sender, RoutedEventArgs e)
        {
            ChatBarArea.Visibility = Visibility.Collapsed;
            ChatBarRestore.Visibility = Visibility.Visible;
            UiPreferences.ChatBarVisible = false;
        }

        private void ChatBarRestore_Click(object sender, RoutedEventArgs e)
        {
            ChatBarArea.Visibility = Visibility.Visible;
            ChatBarRestore.Visibility = Visibility.Collapsed;
            UiPreferences.ChatBarVisible = true;
        }

        private void OnChatMessageSubmitted(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            if (!_isTaskMode) EnterTaskMode();

            try
            {
                Utilities.Logger.LogInfo($"Chat message: {message}");
                // The orchestrator hook that actually routes this message
                // lived outside MainWindow before this rebuild too — wire
                // it here once you point me at where NovaOrchestrator /
                // IAgent get constructed (Program.cs currently only builds
                // the window, so that composition root isn't in this file).
            }
            catch { /* logging must never break the chat bar */ }
        }

        // ------------------------------------------------------------------
        // Quick actions
        // ------------------------------------------------------------------

        private void QuickAction_Click(object sender, RoutedEventArgs e)
        {
            var tag = (sender as Button)?.Tag as string ?? string.Empty;
            switch (tag)
            {
                case "Chat":
                    ChatBarArea.Visibility = Visibility.Visible;
                    ChatBarRestore.Visibility = Visibility.Collapsed;
                    UiPreferences.ChatBarVisible = true;
                    break;

                case "Voice":
                    // No microphone on this machine yet per your note — this
                    // just previews the Listening expression. Once
                    // ConversationManager has somewhere to be constructed
                    // (it needs an ISpeechToText/ITextToSpeech pair — see
                    // Voice/ConversationManager.cs), wire its Start here.
                    Avatar.SetState(AvatarState.Listening);
                    Utilities.Logger.LogInfo("Voice quick action clicked (no mic configured yet).");
                    break;

                case "Browse":
                case "Create":
                case "More":
                    Utilities.Logger.LogInfo($"Quick action '{tag}' clicked — not yet routed to a handler.");
                    break;
            }
        }

        // ------------------------------------------------------------------
        // State → avatar / task mode
        // ------------------------------------------------------------------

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

        /// <summary>
        /// Shrinks the avatar and brings the workflow canvas in. Simpler than
        /// the old orb's corner-docking animation (which relied on layout
        /// specifics that don't carry over to the new centered StackPanel),
        /// but the same signal: the avatar visibly steps back while a task runs.
        /// </summary>
        private void EnterTaskMode()
        {
            _isTaskMode = true;
            var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };

            var scaleAnim = new DoubleAnimation(1.0, 0.55, TimeSpan.FromMilliseconds(500)) { EasingFunction = ease };
            _avatarScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            _avatarScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
            Avatar.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, 0.6, TimeSpan.FromMilliseconds(500)));

            WorkflowCanvas.Visibility = Visibility.Visible;
            var canvasScale = new DoubleAnimation(0.1, 1.0, TimeSpan.FromMilliseconds(500))
            { EasingFunction = ease, BeginTime = TimeSpan.FromMilliseconds(150) };
            var canvasFade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(500)) { BeginTime = TimeSpan.FromMilliseconds(150) };
            CanvasScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, canvasScale);
            CanvasScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, canvasScale);
            WorkflowCanvas.BeginAnimation(OpacityProperty, canvasFade);

            TaskModeIndicator.Visibility = Visibility.Visible;
        }

        private void ExitTaskMode()
        {
            _isTaskMode = false;
            var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };

            var scaleAnim = new DoubleAnimation(0.55, 1.0, TimeSpan.FromMilliseconds(500)) { EasingFunction = ease };
            _avatarScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            _avatarScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
            Avatar.BeginAnimation(OpacityProperty, new DoubleAnimation(0.6, 1.0, TimeSpan.FromMilliseconds(500)));

            var canvasScale = new DoubleAnimation(1.0, 0.1, TimeSpan.FromMilliseconds(350)) { EasingFunction = ease };
            var canvasFade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(350));
            CanvasScaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, canvasScale);
            CanvasScaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, canvasScale);
            WorkflowCanvas.BeginAnimation(OpacityProperty, canvasFade);

            TaskModeIndicator.Visibility = Visibility.Collapsed;

            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            timer.Tick += (_, _) => { timer.Stop(); WorkflowCanvas.Visibility = Visibility.Collapsed; };
            timer.Start();
        }

        protected override void OnClosed(EventArgs e)
        {
            NovaStateManager.StateChanged -= OnNovaStateChanged;
            Avatar.UnbindFromNovaState();
            base.OnClosed(e);
        }
    }
}
