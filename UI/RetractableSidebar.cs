using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Nova.UI
{
    /// <summary>Which edge of the window a sidebar hugs — decides which side the content clips toward and where its chevron sits.</summary>
    public enum SidebarSide { Left, Right }

    /// <summary>
    /// A sidebar column that can collapse to a thin rail and expand back,
    /// without disturbing the rest of the layout. Host it in a Grid column
    /// with <c>Width="Auto"</c> — this control's own <see cref="Width"/> is
    /// what animates, and an Auto column tracks it automatically, so the
    /// center area reflows for free.
    ///
    /// The chevron lives inside this control, pinned to the outer edge, so
    /// it's still clickable at both the expanded and collapsed width.
    /// </summary>
    public sealed class RetractableSidebar : Border
    {
        private const double RailWidth = 28;
        private readonly Grid _root;
        private readonly ContentPresenter _contentHost;
        private readonly Button _toggle;
        private readonly SidebarSide _side;
        private readonly double _expandedWidth;
        private bool _isExpanded = true;

        public event Action<bool>? ExpandedChanged;

        public bool IsExpanded => _isExpanded;

        public RetractableSidebar(SidebarSide side, double expandedWidth = 320)
        {
            _side = side;
            _expandedWidth = expandedWidth;
            Width = expandedWidth;
            Background = Brushes.Transparent;
            ClipToBounds = true;

            // Rail sits on the OUTER edge (the window edge), content toward
            // the center — matches the reference, where the chevron sits
            // just inside the window border, not next to the avatar.
            _root = new Grid();
            var railColumn = new ColumnDefinition { Width = new GridLength(RailWidth) };
            var contentColumn = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
            if (side == SidebarSide.Left)
            {
                _root.ColumnDefinitions.Add(railColumn);
                _root.ColumnDefinitions.Add(contentColumn);
            }
            else
            {
                _root.ColumnDefinitions.Add(contentColumn);
                _root.ColumnDefinitions.Add(railColumn);
            }
            Child = _root;

            _contentHost = new ContentPresenter
            {
                Margin = side == SidebarSide.Left ? new Thickness(6, 0, 0, 0) : new Thickness(0, 0, 6, 0)
            };
            Grid.SetColumn(_contentHost, side == SidebarSide.Left ? 1 : 0);
            _root.Children.Add(_contentHost);

            _toggle = BuildToggle();
            Grid.SetColumn(_toggle, side == SidebarSide.Left ? 0 : 1);
            _root.Children.Add(_toggle);
        }

        /// <summary>The panels this sidebar shows, typically a StackPanel inside a ScrollViewer.</summary>
        public void SetContent(UIElement content) => _contentHost.Content = content;

        public void Toggle() => SetExpanded(!_isExpanded);

        public void SetExpanded(bool expanded, bool animate = true)
        {
            if (_isExpanded == expanded) return;
            _isExpanded = expanded;

            var target = expanded ? _expandedWidth : RailWidth;
            _contentHost.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;

            if (!animate || !NovaAvatarAnimationsEnabled())
            {
                Width = target;
            }
            else
            {
                BeginAnimation(WidthProperty, new DoubleAnimation
                {
                    To = target,
                    Duration = TimeSpan.FromMilliseconds(260),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
                    FillBehavior = FillBehavior.HoldEnd
                });
            }

            _toggle.Content = ChevronGlyph();
            ExpandedChanged?.Invoke(expanded);
        }

        private static bool NovaAvatarAnimationsEnabled() => SystemParameters.ClientAreaAnimation;

        /// <summary>Points outward (toward the window edge) while expanded — "collapse this way" — and inward once collapsed — "bring it back".</summary>
        private string ChevronGlyph()
        {
            if (_side == SidebarSide.Left) return _isExpanded ? "‹" : "›";
            return _isExpanded ? "›" : "‹";
        }

        private Button BuildToggle()
        {
            var button = new Button
            {
                Content = ChevronGlyph(),
                Width = RailWidth,
                Foreground = MaroonTheme.TextSecondaryBrush,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FontFamily = MaroonTheme.Ui,
                FontSize = 15,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center
            };

            var template = new ControlTemplate(typeof(Button));
            var factory = new FrameworkElementFactory(typeof(Border));
            factory.SetValue(BackgroundProperty, MaroonTheme.SurfaceSunkenBrush);
            factory.SetValue(BorderBrushProperty, MaroonTheme.HairlineBrush);
            factory.SetValue(BorderThicknessProperty, new Thickness(1));
            factory.SetValue(CornerRadiusProperty, new CornerRadius(6));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            factory.AppendChild(presenter);
            template.VisualTree = factory;
            button.Template = template;

            button.MouseEnter += (_, _) => button.Foreground = MaroonTheme.EmberBrush;
            button.MouseLeave += (_, _) => button.Foreground = MaroonTheme.TextSecondaryBrush;
            button.Click += (_, _) => Toggle();

            return button;
        }
    }
}
