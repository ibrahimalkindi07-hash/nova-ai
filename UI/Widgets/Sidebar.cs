using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Nova.Browser;
using Nova.Core;
using Nova.Core.Agent;
using Nova.Orchestrator.Agent.Tools;
using Nova.Spotify;
using Nova.Utilities;

namespace Nova.UI.Widgets
{
    /// <summary>
    /// The permanent right-side panel. Replaces the prototype-looking
    /// form list with four professional cards (Weather / Calendar /
    /// Tasks / Music) and a Settings entry, all on one dark glass
    /// surface. Reads from the same CalendarStore and TaskStore the
    /// agent writes to, so chat-side and sidebar-side stay in sync.
    /// </summary>
    public class Sidebar
    {
        private const double PanelWidth = 340;
        private const double TabWidth = 22;
        private const double SmoothingRate = 6.0;
        private const string DefaultLocation = "Karachi";

        private static readonly SolidColorBrush PanelBg = new SolidColorBrush(Color.FromArgb(0xEE, 0x0E, 0x0E, 0x12));
        private static readonly SolidColorBrush PanelBorder = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));

        private readonly TranslateTransform _panelTransform;
        private readonly TextBlock _tabArrow;
        private readonly CalendarStore _calendarStore;
        private readonly TaskStore _taskStore;
        private readonly BrowserLauncher _browserLauncher;
        private readonly IMemoryStore _memoryStore;
        private readonly WeatherCard _weatherCard;
        private readonly CalendarCard _calendarCard;
        private readonly TasksCard _tasksCard;
        private readonly MusicCard _musicCard;
        private readonly SettingsCard _settingsCard;

        private bool _collapsed;
        private double _currentOffset;
        private double _targetOffset;

        public Sidebar(
            Grid host,
            IMemoryStore memoryStore,
            CalendarStore calendarStore,
            TaskStore taskStore,
            BrowserLauncher browserLauncher,
            SpotifyPlayerService spotifyPlayer,
            SpotifyAuthService spotifyAuth,
            Action onOpenSettings)
        {
            _calendarStore = calendarStore;
            _taskStore = taskStore;
            _browserLauncher = browserLauncher;
            _memoryStore = memoryStore;

            // Determine the default weather location from memory
            // (or fall back to the project's hard-coded default).
            var savedLocation = ResolveSavedWeatherLocation() ?? DefaultLocation;

            _weatherCard = new WeatherCard(savedLocation, OnLocationChanged);
            _calendarCard = new CalendarCard(_calendarStore);
            _tasksCard = new TasksCard(_taskStore);
            _musicCard = new MusicCard(spotifyPlayer, spotifyAuth, _browserLauncher);
            _settingsCard = new SettingsCard(onOpenSettings);

            var panel = BuildPanel();
            _panelTransform = new TranslateTransform();
            panel.RenderTransform = _panelTransform;
            host.Children.Add(panel);

            var tab = BuildTab(out _tabArrow);
            tab.PreviewMouseLeftButtonDown += (s, e) => Toggle();
            host.Children.Add(tab);

            AnimationManager.Register(OnFrame);
        }

        /// <summary>
        /// Read the most recent memory entry tagged
        /// <c>weather-location</c> — that's the persisted default
        /// location the agent stores when the user says "set my
        /// location to X". Returns null if there's no such entry.
        /// </summary>
        private string? ResolveSavedWeatherLocation()
        {
            try
            {
                var hit = _memoryStore.Search("weather-location", MemoryCategory.Preference)
                    .OrderByDescending(m => m.CreatedAt)
                    .FirstOrDefault();
                if (hit == null) return null;
                var v = hit.Content?.Trim();
                return string.IsNullOrWhiteSpace(v) ? null : v;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Called by the WeatherCard's "change location" affordance
        /// (a small, well-styled text button — never a raw input
        /// field on the card itself). Prompts the user via a small
        /// inline dialog, remembers the result, and refreshes.
        /// </summary>
        private void OnLocationChanged(string newLocation)
        {
            if (string.IsNullOrWhiteSpace(newLocation)) return;
            _memoryStore.Remember(MemoryCategory.Preference, newLocation.Trim(), new List<string> { "weather-location" });
            _weatherCard.SetLocation(newLocation.Trim());
        }

        private void Toggle()
        {
            _collapsed = !_collapsed;
            _targetOffset = _collapsed ? PanelWidth + TabWidth + 20.0 : 0.0;
            _tabArrow.Text = _collapsed ? "\u2039" : "\u203A";
        }

        private void OnFrame(TimeSpan delta)
        {
            var seconds = delta.TotalSeconds;
            if (seconds <= 0) return;
            var smoothing = Math.Min(1.0, SmoothingRate * seconds);
            _currentOffset += (_targetOffset - _currentOffset) * smoothing;
            _panelTransform.X = _currentOffset;
        }

        private Border BuildPanel()
        {
            var stack = new StackPanel { Margin = new Thickness(0, 18, 0, 18) };

            // Header
            var header = new StackPanel { Margin = new Thickness(18, 0, 18, 14) };
            header.Children.Add(new TextBlock
            {
                Text = "NOVA",
                Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xCE)),
                FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Opacity = 0.7
            });
            stack.Children.Add(header);

            // Cards
            stack.Children.Add(_weatherCard.Root);
            stack.Children.Add(Spacer(14));
            stack.Children.Add(_calendarCard.Root);
            stack.Children.Add(Spacer(14));
            stack.Children.Add(_tasksCard.Root);
            stack.Children.Add(Spacer(14));
            stack.Children.Add(_musicCard.Root);
            stack.Children.Add(Spacer(14));
            stack.Children.Add(_settingsCard.Root);

            var scroll = new ScrollViewer
            {
                Content = stack,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };

            return new Border
            {
                Width = PanelWidth,
                Margin = new Thickness(0, 0, TabWidth, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Stretch,
                Background = PanelBg,
                BorderBrush = PanelBorder,
                BorderThickness = new Thickness(1, 0, 0, 0),
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 28,
                    ShadowDepth = 0,
                    Opacity = 0.55
                },
                Child = scroll
            };
        }

        private static FrameworkElement Spacer(double height) => new Border { Height = height, Background = Brushes.Transparent };

        private Border BuildTab(out TextBlock arrow)
        {
            arrow = new TextBlock
            {
                Text = "\u203A",
                Foreground = new SolidColorBrush(Color.FromRgb(0xE0, 0xE0, 0xE6)),
                FontSize = 13,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            return new Border
            {
                Width = TabWidth,
                Height = 64,
                Margin = new Thickness(0, 0, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Background = PanelBg,
                BorderBrush = PanelBorder,
                BorderThickness = new Thickness(1, 1, 0, 1),
                CornerRadius = new CornerRadius(8, 0, 0, 8),
                Cursor = Cursors.Hand,
                Child = arrow
            };
        }
    }

    // ============================================================
    //                    Individual cards
    // ============================================================

    /// <summary>
    /// A reusable card chrome — title row, body content, optional
    /// accent line. Single class so every card looks the same.
    /// </summary>
    internal static class CardChrome
    {
        public static Border Wrap(UIElement body, string title, string? subtitle = null, Brush? accentBrush = null)
        {
            var stack = new StackPanel();
            var header = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            header.Children.Add(new TextBlock
            {
                Text = title.ToUpperInvariant(),
                Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x8E, 0x93)),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold
            });
            if (!string.IsNullOrEmpty(subtitle))
            {
                header.Children.Add(new TextBlock
                {
                    Text = subtitle,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x70, 0x70, 0x78)),
                    FontSize = 10,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }
            stack.Children.Add(header);
            stack.Children.Add(body);

            var card = new Border
            {
                Margin = new Thickness(18, 0, 18, 0),
                Background = new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x18)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(16, 14, 16, 16),
                Child = stack
            };
            if (accentBrush != null)
            {
                card.BorderBrush = accentBrush;
                card.BorderThickness = new Thickness(1);
            }
            return card;
        }
    }

    /// <summary>
    /// Weather card. Default location comes from
    /// <see cref="Sidebar"/>; user can change it via the inline
    /// "change" affordance which remembers the new value. No
    /// permanent text input on the card itself — the user never
    /// has to type into a form every time.
    /// </summary>
    internal sealed class WeatherCard
    {
        private const string IconPath = "M0,-22 A22,22 0 1,0 -10,-19 A18,18 0 1,1 0,-22 Z"; // simple sun-shape path
        public Border Root { get; }
        private readonly TextBlock _tempText;
        private readonly TextBlock _statusText;
        private readonly TextBlock _humidityText;
        private readonly TextBlock _locationText;
        private readonly TextBlock _emptyText;
        private readonly Grid _bodyGrid;
        private readonly Action<string> _onChange;
        private string _location;

        public WeatherCard(string initialLocation, Action<string> onChange)
        {
            _location = initialLocation;
            _onChange = onChange;

            _bodyGrid = new Grid();
            _bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(78) });
            _bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Weather icon (path-based, recolored to a soft warm gold for default sunny)
            var iconBorder = new Border
            {
                Width = 64,
                Height = 64,
                CornerRadius = new CornerRadius(32),
                Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x16, 0x0E)),
                Child = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M16,4 A12,12 0 1,0 16,28 A12,12 0 1,0 16,4 Z M16,0 L16,3 M16,29 L16,32 M0,16 L3,16 M29,16 L32,16 M4,4 L6,6 M26,26 L28,28 M4,28 L6,26 M26,6 L28,4"),
                    Stroke = new SolidColorBrush(Color.FromRgb(0xC2, 0xA0, 0x4A)),
                    StrokeThickness = 1.5,
                    Width = 32,
                    Height = 32,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false
                },
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(0xC2, 0xA0, 0x4A),
                    BlurRadius = 24,
                    ShadowDepth = 0,
                    Opacity = 0.35
                }
            };
            Grid.SetColumn(iconBorder, 0);
            _bodyGrid.Children.Add(iconBorder);

            // Right column: temp + status + humidity + location
            var rightStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
            _tempText = new TextBlock
            {
                Text = "—",
                Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6)),
                FontSize = 32,
                FontWeight = FontWeights.SemiBold
            };
            _statusText = new TextBlock
            {
                Text = "Loading…",
                Foreground = new SolidColorBrush(Color.FromRgb(0xA1, 0xA1, 0xAA)),
                FontSize = 13,
                Margin = new Thickness(0, 2, 0, 0)
            };
            _humidityText = new TextBlock
            {
                Text = "—",
                Foreground = new SolidColorBrush(Color.FromRgb(0x70, 0x70, 0x78)),
                FontSize = 11,
                Margin = new Thickness(0, 8, 0, 0)
            };
            rightStack.Children.Add(_tempText);
            rightStack.Children.Add(_statusText);
            rightStack.Children.Add(_humidityText);
            Grid.SetColumn(rightStack, 1);
            _bodyGrid.Children.Add(rightStack);

            // Below: location + change-link
            var footerStack = new StackPanel { Margin = new Thickness(0, 12, 0, 0), Orientation = Orientation.Horizontal };
            _locationText = new TextBlock
            {
                Text = initialLocation,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x8E, 0x93)),
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
            var changeLink = new TextBlock
            {
                Text = "change",
                Foreground = new SolidColorBrush(Color.FromRgb(0x4A, 0x8E, 0xC2)),
                FontSize = 11,
                Margin = new Thickness(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                TextDecorations = TextDecorations.Underline
            };
            changeLink.PreviewMouseLeftButtonDown += (s, e) => PromptForNewLocation();
            footerStack.Children.Add(_locationText);
            footerStack.Children.Add(changeLink);

            var body = new StackPanel();
            _emptyText = new TextBlock
            {
                Text = "—",
                Foreground = new SolidColorBrush(Color.FromRgb(0x70, 0x70, 0x78)),
                FontSize = 11,
                Margin = new Thickness(0, 0, 0, 0),
                Visibility = Visibility.Collapsed
            };
            body.Children.Add(_bodyGrid);
            body.Children.Add(footerStack);

            Root = CardChrome.Wrap(body, "Weather", "Live conditions");
            _ = FetchAsync();
        }

        public void SetLocation(string location)
        {
            _location = location;
            _locationText.Text = location;
            _ = FetchAsync();
        }

        private async Task FetchAsync()
        {
            try
            {
                var tool = new WeatherTool();
                var result = await tool.ExecuteAsync(ToolParameters.From(("location", _location)), CancellationToken.None);
                if (result.IsSuccess)
                {
                    // Tool summary is "Clear sky in Karachi, 28.0°C ..."
                    var summary = result.Summary ?? string.Empty;
                    var tempMatch = System.Text.RegularExpressions.Regex.Match(summary, @"(-?\d+(?:\.\d+)?)\s*°C");
                    var humidityMatch = System.Text.RegularExpressions.Regex.Match(summary, @"humidity\s*(\d+(?:\.\d+)?)%");
                    var cityMatch = System.Text.RegularExpressions.Regex.Match(summary, @"in (.+?),\s*-?\d");
                    var status = summary.Split(',')[0].Trim();
                    _tempText.Text = tempMatch.Success ? $"{tempMatch.Groups[1].Value}°" : "—";
                    _statusText.Text = status;
                    _humidityText.Text = humidityMatch.Success ? $"Humidity {humidityMatch.Groups[1].Value}%" : "—";
                }
                else
                {
                    _tempText.Text = "—";
                    _statusText.Text = result.Summary;
                }
            }
            catch
            {
                _tempText.Text = "—";
                _statusText.Text = "Couldn't fetch weather.";
            }
        }

        private void PromptForNewLocation()
        {
            // Use a small InputBox-style dialog (not a raw textbox on the card).
            var dlg = new LocationInputWindow(_location) { Owner = Application.Current?.MainWindow };
            if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.EnteredLocation))
            {
                _onChange(dlg.EnteredLocation);
            }
        }
    }

    /// <summary>
    /// Calendar card. Shows the next 3 events from <see cref="CalendarStore"/>.
    /// The user normally adds events through Nova's natural-language
    /// agent (e.g. "Nova, I have a meeting tomorrow at 3 PM.").
    /// </summary>
    internal sealed class CalendarCard
    {
        public Border Root { get; }
        private readonly CalendarStore _store;
        private readonly StackPanel _list;
        private readonly TextBlock _emptyText;

        public CalendarCard(CalendarStore store)
        {
            _store = store;
            _list = new StackPanel();
            _emptyText = new TextBlock
            {
                Text = "No events. Try saying \"Nova, schedule a meeting tomorrow at 3pm.\"",
                Foreground = new SolidColorBrush(Color.FromRgb(0x70, 0x70, 0x78)),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap
            };
            var body = new StackPanel();
            body.Children.Add(_list);
            body.Children.Add(_emptyText);
            Root = CardChrome.Wrap(body, "Calendar", "Upcoming");
            Refresh();
        }

        public void Refresh()
        {
            _list.Children.Clear();
            var events = _store.Upcoming(3);
            if (events.Count == 0)
            {
                _emptyText.Visibility = Visibility.Visible;
                return;
            }
            _emptyText.Visibility = Visibility.Collapsed;
            foreach (var ev in events)
            {
                _list.Children.Add(EventRow(ev));
            }
        }

        private FrameworkElement EventRow(CalendarEvent ev)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Date pill
            var local = ev.StartUtc.ToLocalTime();
            var datePill = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x1A, 0x1F)),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(6, 6, 6, 6),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Width = 44,
                Height = 44,
                Child = new StackPanel
                {
                    Children =
                    {
                        new TextBlock
                        {
                            Text = local.ToString("ddd").ToUpper(),
                            Foreground = new SolidColorBrush(Color.FromRgb(0x4A, 0x8E, 0xC2)),
                            FontSize = 9,
                            FontWeight = FontWeights.SemiBold,
                            HorizontalAlignment = HorizontalAlignment.Center
                        },
                        new TextBlock
                        {
                            Text = local.Day.ToString(),
                            Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6)),
                            FontSize = 16,
                            FontWeight = FontWeights.SemiBold,
                            HorizontalAlignment = HorizontalAlignment.Center
                        }
                    }
                }
            };
            Grid.SetColumn(datePill, 0);
            grid.Children.Add(datePill);

            // Title + time + location
            var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            right.Children.Add(new TextBlock
            {
                Text = ev.Title,
                Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6)),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            });
            right.Children.Add(new TextBlock
            {
                Text = local.ToString("HH:mm") + (string.IsNullOrWhiteSpace(ev.Location) ? string.Empty : $"  ·  {ev.Location}"),
                Foreground = new SolidColorBrush(Color.FromRgb(0xA1, 0xA1, 0xAA)),
                FontSize = 11,
                Margin = new Thickness(0, 2, 0, 0)
            });
            Grid.SetColumn(right, 1);
            grid.Children.Add(right);

            return grid;
        }
    }

    /// <summary>
    /// Tasks card. Shows open tasks with click-to-complete. The user
    /// normally adds tasks through Nova's natural-language agent
    /// (e.g. "I need to finish the Nova UI tomorrow" → task added).
    /// </summary>
    internal sealed class TasksCard
    {
        public Border Root { get; }
        private readonly TaskStore _store;
        private readonly StackPanel _list;
        private readonly TextBlock _emptyText;

        public TasksCard(TaskStore store)
        {
            _store = store;
            _list = new StackPanel();
            _emptyText = new TextBlock
            {
                Text = "Nothing on your list. Tell Nova what you're working on — she'll remember it here.",
                Foreground = new SolidColorBrush(Color.FromRgb(0x70, 0x70, 0x78)),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap
            };
            var body = new StackPanel();
            body.Children.Add(_list);
            body.Children.Add(_emptyText);
            Root = CardChrome.Wrap(body, "Tasks", "Open");
            Refresh();
        }

        public void Refresh()
        {
            _list.Children.Clear();
            var items = _store.Open;
            if (items.Count == 0)
            {
                _emptyText.Visibility = Visibility.Visible;
                return;
            }
            _emptyText.Visibility = Visibility.Collapsed;
            foreach (var t in items.Take(8))
            {
                _list.Children.Add(TaskRow(t));
            }
        }

        private FrameworkElement TaskRow(TaskItem t)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var check = new CheckBox
            {
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2, 8, 0)
            };
            var captured = t;
            check.Checked += (s, e) =>
            {
                _store.Complete(captured.Id);
                Refresh();
            };
            Grid.SetColumn(check, 0);
            grid.Children.Add(check);

            var right = new StackPanel();
            right.Children.Add(new TextBlock
            {
                Text = t.Title,
                Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6)),
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap
            });
            var meta = new TextBlock
            {
                Foreground = new SolidColorBrush(Color.FromRgb(0x70, 0x70, 0x78)),
                FontSize = 10,
                Margin = new Thickness(0, 2, 0, 0)
            };
            var bits = new List<string>();
            if (t.DueUtc.HasValue) bits.Add($"due {t.DueUtc.Value.ToLocalTime():MMM d}");
            if (!string.IsNullOrWhiteSpace(t.Project)) bits.Add(t.Project);
            meta.Text = bits.Count == 0 ? string.Empty : string.Join("  ·  ", bits);
            right.Children.Add(meta);
            Grid.SetColumn(right, 1);
            grid.Children.Add(right);

            return grid;
        }
    }

    /// <summary>
    /// Music card. Drives the real Spotify integration:
    /// shows the now-playing track, real album art, a live
    /// progress bar, and working Play / Pause / Next /
    /// Previous controls.
    ///
    /// UI state machine driven by <see cref="Nova.Spotify.SpotifyPlayerService"/>:
    /// <list type="bullet">
    /// <item>Unconfigured → "Set Spotify Client ID in Settings" hint.</item>
    /// <item>NotConnected → "Connect Spotify" button (PKCE flow).</item>
    /// <item>AuthError → "Reconnect Spotify" button.</item>
    /// <item>NoActiveDevice → controls disabled, "Open Spotify desktop" hint.</item>
    /// <item>Active → full now-playing UI; controls work.</item>
    /// </list>
    /// </summary>
    internal sealed class MusicCard
    {
        public Border Root { get; }
        private readonly Nova.Spotify.SpotifyPlayerService _player;
        private readonly Nova.Spotify.SpotifyAuthService _auth;
        private readonly BrowserLauncher _browser;

        private readonly Border _artBorder;
        private readonly TextBlock _titleText;
        private readonly TextBlock _artistText;
        private readonly TextBlock _statusText;
        private readonly TextBlock _progressText;
        private readonly Border _progressTrack;
        private readonly Border _progressFill;
        private readonly Border _previousBtn;
        private readonly Border _playPauseBtn;
        private readonly Border _nextBtn;
        private readonly Border _connectBtn;
        private readonly TextBlock _connectBtnText;
        private readonly StackPanel _linkRow;

        private Nova.Spotify.SpotifyNowPlaying? _lastRendered;
        private string _lastArtUrl = string.Empty;
        private DateTime _lastPollLocal = DateTime.MinValue;
        private readonly System.Windows.Threading.DispatcherTimer _progressTimer;
        private static readonly HttpClient _artClient = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };

        public MusicCard(Nova.Spotify.SpotifyPlayerService player, Nova.Spotify.SpotifyAuthService auth, BrowserLauncher browser)
        {
            _player = player;
            _auth = auth;
            _browser = browser;

            _artBorder = new Border
            {
                Width = 220,
                Height = 110,
                CornerRadius = new CornerRadius(10),
                ClipToBounds = true,
                Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(Color.FromRgb(0x18, 0x30, 0x24), 0.0),
                        new GradientStop(Color.FromRgb(0x0A, 0x14, 0x0E), 1.0)
                    },
                    new Point(0, 0), new Point(1, 1))
            };
            SetPlaceholderArt();

            _titleText = new TextBlock
            {
                Text = "Spotify",
                Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6)),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _artistText = new TextBlock
            {
                Text = "Connect to start playing",
                Foreground = new SolidColorBrush(Color.FromRgb(0xA1, 0xA1, 0xAA)),
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _statusText = new TextBlock
            {
                Text = "",
                Foreground = new SolidColorBrush(Color.FromRgb(0x70, 0x70, 0x78)),
                FontSize = 10,
                Margin = new Thickness(0, 6, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };

            _progressTrack = new Border
            {
                Height = 3,
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
                Margin = new Thickness(0, 8, 0, 0)
            };
            _progressFill = new Border
            {
                Width = 0,
                Height = 3,
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush(Color.FromRgb(0x4A, 0xC2, 0x6E)),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            _progressText = new TextBlock
            {
                Text = "0:00 / 0:00",
                Foreground = new SolidColorBrush(Color.FromRgb(0x70, 0x70, 0x78)),
                FontSize = 9,
                Margin = new Thickness(0, 2, 0, 0)
            };
            var progressHost = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            progressHost.Children.Add(_progressTrack);
            progressHost.Children.Add(_progressFill);

            _previousBtn = TransportButton("\u23EE", "Previous", () => _player.PreviousAsync());
            _playPauseBtn = TransportButton("\u25B6", "Play", async () => { PromptAndPlay(); await Task.CompletedTask; }, big: true);
            _nextBtn = TransportButton("\u23ED", "Next", () => _player.NextAsync());
            var transport = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 0)
            };
            transport.Children.Add(_previousBtn);
            transport.Children.Add(_playPauseBtn);
            transport.Children.Add(_nextBtn);

            _connectBtnText = new TextBlock
            {
                Text = "Connect Spotify",
                Foreground = new SolidColorBrush(Color.FromRgb(0x0E, 0x0E, 0x12)),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _connectBtn = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x4A, 0xC2, 0x6E)),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16, 8, 16, 8),
                Margin = new Thickness(0, 10, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                Cursor = Cursors.Hand,
                Child = _connectBtnText
            };
            _connectBtn.PreviewMouseLeftButtonDown += async (s, e) => await ConnectAsync();

            _linkRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0)
            };
            var openSpotify = MakeLinkButton("Open Spotify desktop", () => _browser.OpenUrl("https://open.spotify.com", "chrome"));
            _linkRow.Children.Add(openSpotify);

            var body = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
            body.Children.Add(_artBorder);
            body.Children.Add(_titleText);
            body.Children.Add(_artistText);
            body.Children.Add(progressHost);
            body.Children.Add(_progressText);
            body.Children.Add(transport);
            body.Children.Add(_connectBtn);
            body.Children.Add(_linkRow);
            body.Children.Add(_statusText);

            Root = CardChrome.Wrap(body, "Music", "Spotify");

            _progressTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(500)
            };
            _progressTimer.Tick += (s, e) => OnProgressTick();
            _progressTimer.Start();

            _player.NowPlayingChanged += (s, np) => DispatcherUpdate(() => RenderNowPlaying(np));
            _player.StatusChanged += (s, st) => DispatcherUpdate(() => RenderStatus(st));
            RenderStatus(_player.Status);
            RenderNowPlaying(_player.NowPlaying);
        }

        private async Task ConnectAsync()
        {
            try
            {
                _connectBtnText.Text = "Opening browser…";
                _connectBtn.IsEnabled = false;
                var ok = await _auth.AuthorizeAsync();
                if (!ok)
                {
                    _statusText.Text = "Authorization didn\'t complete. You can try again.";
                }
            }
            catch (Exception ex)
            {
                _statusText.Text = "Connect failed: " + ex.Message;
            }
            finally
            {
                _connectBtn.IsEnabled = true;
            }
        }

        private void DispatcherUpdate(Action a)
        {
            var app = Application.Current;
            if (app?.Dispatcher == null || app.Dispatcher.CheckAccess()) a();
            else app.Dispatcher.BeginInvoke(a);
        }

        private void RenderStatus(Nova.Spotify.SpotifyStatus status)
        {
            switch (status)
            {
                case Nova.Spotify.SpotifyStatus.Unconfigured:
                    _connectBtn.Visibility = Visibility.Visible;
                    _connectBtnText.Text = "Set Spotify Client ID in Settings";
                    _progressTrack.Visibility = Visibility.Collapsed;
                    _progressText.Visibility = Visibility.Collapsed;
                    _linkRow.Visibility = Visibility.Collapsed;
                    _titleText.Text = "Spotify not configured";
                    _artistText.Text = "Add your Client ID in Settings to begin";
                    SetPlaceholderArt();
                    SetTransportEnabled(false);
                    _statusText.Text = "Get a free Client ID at developer.spotify.com → Create app (type: Web API). Add the redirect URI http://localhost:8888/callback.";
                    break;
                case Nova.Spotify.SpotifyStatus.NotConnected:
                    _connectBtn.Visibility = Visibility.Visible;
                    _connectBtnText.Text = "Connect Spotify";
                    _progressTrack.Visibility = Visibility.Collapsed;
                    _progressText.Visibility = Visibility.Collapsed;
                    _linkRow.Visibility = Visibility.Collapsed;
                    _titleText.Text = "Spotify";
                    _artistText.Text = "Not connected";
                    SetPlaceholderArt();
                    SetTransportEnabled(false);
                    _statusText.Text = "";
                    break;
                case Nova.Spotify.SpotifyStatus.AuthError:
                    _connectBtn.Visibility = Visibility.Visible;
                    _connectBtnText.Text = "Reconnect Spotify";
                    _progressTrack.Visibility = Visibility.Collapsed;
                    _progressText.Visibility = Visibility.Collapsed;
                    _linkRow.Visibility = Visibility.Collapsed;
                    _titleText.Text = "Spotify";
                    _artistText.Text = "Session expired";
                    SetPlaceholderArt();
                    SetTransportEnabled(false);
                    _statusText.Text = "Reconnect to refresh the access token.";
                    break;
                case Nova.Spotify.SpotifyStatus.NoActiveDevice:
                    _connectBtn.Visibility = Visibility.Collapsed;
                    _progressTrack.Visibility = Visibility.Collapsed;
                    _progressText.Visibility = Visibility.Collapsed;
                    _linkRow.Visibility = Visibility.Visible;
                    _titleText.Text = "Spotify";
                    _artistText.Text = "No active device";
                    SetPlaceholderArt();
                    SetTransportEnabled(false);
                    _statusText.Text = "Open Spotify desktop and start playing a track — Nova will pick it up automatically.";
                    break;
                case Nova.Spotify.SpotifyStatus.Active:
                    _connectBtn.Visibility = Visibility.Collapsed;
                    _progressTrack.Visibility = Visibility.Visible;
                    _progressText.Visibility = Visibility.Visible;
                    _linkRow.Visibility = Visibility.Collapsed;
                    SetTransportEnabled(true);
                    break;
            }
        }

        private void RenderNowPlaying(Nova.Spotify.SpotifyNowPlaying? np)
        {
            _lastRendered = np;
            _lastPollLocal = DateTime.UtcNow;
            if (np == null)
            {
                _titleText.Text = "Nothing playing";
                _artistText.Text = "";
                _progressFill.Width = 0;
                _progressText.Text = "0:00 / 0:00";
                SetPlaceholderArt();
                SetPlayPauseGlyph(isPlaying: false);
                return;
            }
            _titleText.Text = np.Title;
            _artistText.Text = string.IsNullOrEmpty(np.Artist) ? np.Album : (np.Artist + (string.IsNullOrEmpty(np.Album) ? string.Empty : "  ·  " + np.Album));
            _statusText.Text = string.IsNullOrEmpty(np.DeviceName) ? "" : ("On " + np.DeviceName);
            UpdateProgressFill(np.ProgressMs, np.DurationMs);
            _progressText.Text = FormatTime(np.ProgressMs) + " / " + FormatTime(np.DurationMs);
            SetPlayPauseGlyph(np.IsPlaying);
            if (!string.IsNullOrEmpty(np.AlbumArtUrl) && np.AlbumArtUrl != _lastArtUrl)
            {
                _lastArtUrl = np.AlbumArtUrl;
                _ = LoadAlbumArtAsync(np.AlbumArtUrl);
            }
        }

        private void OnProgressTick()
        {
            if (_lastRendered == null) return;
            if (!_lastRendered.IsPlaying) return;
            var sinceMs = (DateTime.UtcNow - _lastPollLocal).TotalMilliseconds;
            var interpolated = _lastRendered.ProgressMs + (long)sinceMs;
            if (interpolated > _lastRendered.DurationMs) interpolated = _lastRendered.DurationMs;
            UpdateProgressFill(interpolated, _lastRendered.DurationMs);
            _progressText.Text = FormatTime(interpolated) + " / " + FormatTime(_lastRendered.DurationMs);
        }

        private void UpdateProgressFill(long positionMs, long durationMs)
        {
            if (durationMs <= 0) { _progressFill.Width = 0; return; }
            var pct = Math.Clamp(positionMs / (double)durationMs, 0, 1);
            var trackWidth = _progressTrack.ActualWidth > 0 ? _progressTrack.ActualWidth : 220;
            _progressFill.Width = trackWidth * pct;
        }

        private void SetPlayPauseGlyph(bool isPlaying)
        {
            if (_playPauseBtn.Child is TextBlock tb)
            {
                tb.Text = isPlaying ? "\u23F8" : "\u25B6";
            }
        }

        private void SetTransportEnabled(bool enabled)
        {
            _previousBtn.IsEnabled = enabled;
            _playPauseBtn.IsEnabled = enabled;
            _nextBtn.IsEnabled = enabled;
        }

        private void SetPlaceholderArt()
        {
            var disc = new Ellipse
            {
                Width = 70,
                Height = 70,
                Fill = new SolidColorBrush(Color.FromArgb(0x66, 0x4A, 0xC2, 0x6E)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            var hole = new Ellipse
            {
                Width = 14,
                Height = 14,
                Fill = new SolidColorBrush(Color.FromRgb(0x0A, 0x14, 0x0E)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            var discLayer = new Grid { IsHitTestVisible = false };
            discLayer.Children.Add(disc);
            discLayer.Children.Add(hole);
            _artBorder.Child = discLayer;
            _lastArtUrl = string.Empty;
        }

        private async Task LoadAlbumArtAsync(string url)
        {
            try
            {
                var bytes = await _artClient.GetByteArrayAsync(url);
                DispatcherUpdate(() =>
                {
                    try
                    {
                        var bmp = new System.Windows.Media.Imaging.BitmapImage();
                        using var ms = new System.IO.MemoryStream(bytes);
                        bmp.BeginInit();
                        bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                        bmp.StreamSource = ms;
                        bmp.EndInit();
                        bmp.Freeze();
                        var img = new System.Windows.Controls.Image
                        {
                            Source = bmp,
                            Stretch = System.Windows.Media.Stretch.UniformToFill
                        };
                        _artBorder.Child = img;
                    }
                    catch (Exception ex)
                    {
                        Logger.LogWarning("Album art render failed: " + ex.Message);
                    }
                });
            }
            catch (Exception ex)
            {
                Logger.LogWarning("Album art download failed: " + ex.Message);
            }
        }

        private static string FormatTime(long ms)
        {
            if (ms <= 0) return "0:00";
            var totalSec = (int)(ms / 1000);
            var m = totalSec / 60;
            var s = totalSec % 60;
            return m + ":" + s.ToString("D2");
        }

        private void PromptAndPlay()
        {
            if (_player.Status == Nova.Spotify.SpotifyStatus.Active && _player.NowPlaying != null)
            {
                _ = _player.NowPlaying.IsPlaying ? _player.PauseAsync() : _player.PlayAsync();
                return;
            }
            var dlg = new LocationInputWindow(
                initial: "",
                title: "Play on Spotify",
                promptLabel: "Song or artist to search:",
                placeholder: "e.g. Daft Punk — Get Lucky") { Owner = Application.Current?.MainWindow };
            if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.EnteredLocation))
            {
                _ = _player.SearchAndPlayAsync(dlg.EnteredLocation);
            }
        }

        private static Border TransportButton(string glyph, string tooltip, Func<Task> onClick, bool big = false)
        {
            var fontSize = big ? 18.0 : 14.0;
            var size = big ? 44.0 : 36.0;
            var text = new TextBlock
            {
                Text = glyph,
                Foreground = big
                    ? new SolidColorBrush(Color.FromRgb(0x0E, 0x0E, 0x12))
                    : new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6)),
                FontSize = fontSize,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                FontWeight = big ? FontWeights.SemiBold : FontWeights.Normal
            };
            var btn = new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size / 2.0),
                Background = big
                    ? new SolidColorBrush(Color.FromRgb(0x4A, 0xC2, 0x6E))
                    : new SolidColorBrush(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF)),
                Margin = new Thickness(8, 0, 8, 0),
                Cursor = Cursors.Hand,
                ToolTip = tooltip,
                Child = text
            };
            btn.PreviewMouseLeftButtonDown += async (s, e) => { try { await onClick(); } catch { /* swallow UI errors */ } };
            return btn;
        }

        private static FrameworkElement MakeLinkButton(string label, Action onClick)
        {
            var t = new TextBlock
            {
                Text = label,
                Foreground = new SolidColorBrush(Color.FromRgb(0x4A, 0xC2, 0x6E)),
                FontSize = 11,
                Cursor = Cursors.Hand,
                TextDecorations = TextDecorations.Underline
            };
            t.PreviewMouseLeftButtonDown += (s, e) => onClick();
            return t;
        }
    }

    /// <summary>
    /// Settings entry card — just a clean "Open settings" button on
    /// the sidebar. The actual settings window is the redesigned
    /// Settings Center.
    /// </summary>
    internal sealed class SettingsCard
    {
        public Border Root { get; }
        public SettingsCard(Action onOpen)
        {
            var body = new StackPanel();
            body.Children.Add(new TextBlock
            {
                Text = "Nova startup, AI providers, voice, memory, and agent behavior — all in one place.",
                Foreground = new SolidColorBrush(Color.FromRgb(0xA1, 0xA1, 0xAA)),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            });
            var btn = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x4A, 0x8E, 0xC2)),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 8, 14, 8),
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 12, 0, 0),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = "Open settings",
                    Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)),
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold
                }
            };
            btn.PreviewMouseLeftButtonDown += (s, e) => onOpen();
            body.Children.Add(btn);
            Root = CardChrome.Wrap(body, "Settings");
        }
    }

    /// <summary>
    /// Tiny modal that asks the user for a single string. Used by
    /// the weather and music cards so the cards themselves never
    /// show a prototype-looking raw textbox.
    /// </summary>
    internal class LocationInputWindow : Window
    {
        public string EnteredLocation { get; private set; } = string.Empty;

        public LocationInputWindow(string initial, string title = "Enter location", string promptLabel = "Location:", string placeholder = "City name")
        {
            Title = title;
            Width = 380;
            Height = 200;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.NoResize;
            Background = new SolidColorBrush(Color.FromRgb(0x12, 0x12, 0x16));
            Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6));

            var stack = new StackPanel { Margin = new Thickness(20) };
            stack.Children.Add(new TextBlock
            {
                Text = promptLabel,
                Foreground = new SolidColorBrush(Color.FromRgb(0xA1, 0xA1, 0xAA)),
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 6)
            });
            var input = new TextBox
            {
                Text = initial,
                Background = new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x1E)),
                Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6)),
                CaretBrush = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 10, 8),
                FontSize = 14
            };
            stack.Children.Add(input);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var cancel = MakeButton("Cancel", false);
            cancel.PreviewMouseLeftButtonDown += (s, e) => { DialogResult = false; Close(); };
            var ok = MakeButton("Save", true);
            MouseButtonEventHandler okClick = (s, e) =>
            {
                EnteredLocation = input.Text?.Trim() ?? string.Empty;
                DialogResult = !string.IsNullOrWhiteSpace(EnteredLocation);
                Close();
            };
            ok.PreviewMouseLeftButtonDown += okClick;
            row.Children.Add(cancel);
            row.Children.Add(ok);
            stack.Children.Add(row);
            Content = stack;
            input.Focus();
            input.SelectAll();
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { DialogResult = false; Close(); }
                if (e.Key == Key.Enter) { okClick(ok, null!); }
            };
        }

        private static Border MakeButton(string label, bool primary)
        {
            return new Border
            {
                Background = primary
                    ? new SolidColorBrush(Color.FromRgb(0x4A, 0x8E, 0xC2))
                    : new SolidColorBrush(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF)),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 6, 14, 6),
                Margin = new Thickness(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = label,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6)),
                    FontSize = 12,
                    FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal
                }
            };
        }
    }
}
