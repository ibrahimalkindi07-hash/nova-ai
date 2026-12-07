using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Nova.Spotify;
using Nova.Utilities;

namespace Nova.CommandCenter
{
    /// <summary>
    /// Compact Spotify control panel for the right sidebar.
    /// Renders the connected-device now-playing info (title,
    /// artist, album art thumbnail, live progress bar) and
    /// real Prev / Play-Pause / Next buttons that route
    /// through the existing <see cref="SpotifyPlayerService"/>.
    /// No fake playback state — every label and bar is bound
    /// to the service's live data.
    /// </summary>
    public sealed class SpotifyWidget : FrameworkElement
    {
        private readonly SpotifyPlayerService _player;
        private readonly SpotifyAuthService _auth;
        private readonly DispatcherTimer _progressTimer;
        private SpotifyNowPlaying? _last;
        private DateTime _lastPollLocal = DateTime.MinValue;
        private static readonly HttpClient _artClient = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        private string _lastArtUrl = string.Empty;
        private BitmapImage? _currentArt;
        private WidgetMenu? _menu;

        // Vibe: translucent dark surface, extremely subtle non-gold border.
        private static readonly Brush CardBg = Freeze(new SolidColorBrush(Color.FromArgb(0xB0, 0x0A, 0x0C, 0x10)));
        private static readonly Brush CardBorder = Freeze(new SolidColorBrush(Color.FromArgb(0x40, 0x4A, 0x50, 0x58)));
        private static readonly Brush CardTopHighlight = Freeze(new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)));
        private static readonly Brush TextPrimary = Freeze(new SolidColorBrush(Color.FromRgb(0xE0, 0xF7, 0xFA)));
        private static readonly Brush TextMuted = Freeze(new SolidColorBrush(Color.FromRgb(0x9C, 0xA8, 0xB4)));
        private static readonly Brush TextDim = Freeze(new SolidColorBrush(Color.FromRgb(0x60, 0x6C, 0x78)));
        private static readonly Brush Accent = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xBF, 0x3B))); // Gold/amber
        private static readonly Brush AccentDim = Freeze(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xBF, 0x3B)));
        private static readonly Brush PlayButtonBg = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xBF, 0x3B))); // Gold/amber
        private static readonly Brush IconBtnBg = Freeze(new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)));
        private static readonly Brush IconBtnBorder = Freeze(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xBF, 0x3B)));

        private static T Freeze<T>(T b) where T : Freezable { b.Freeze(); return b; }
        private static readonly Typeface Tf = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        public SpotifyWidget()
        {
            _player = null;
            _auth = null;
            IsHitTestVisible = true;
            _progressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _progressTimer.Tick += (s, e) => InvalidateVisual();
            _progressTimer.Start();

            _menu = new WidgetMenu(this);
            _menu.HideRequested += () => Hide();
            _menu.MoveRequested += () => MoveRequested?.Invoke();
            _menu.SettingsRequested += () => SettingsRequested?.Invoke();
            _menu.CloseRequested += () => CloseRequested?.Invoke();

            MouseRightButtonUp += OnMouseRightButtonUp;
        }

        public SpotifyWidget(SpotifyPlayerService player, SpotifyAuthService auth)
        {
            _player = player;
            _auth = auth;
            IsHitTestVisible = true;
            _progressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _progressTimer.Tick += (s, e) => InvalidateVisual();
            _progressTimer.Start();
            if (_player != null)
            {
                _player.NowPlayingChanged += (s, np) => DispatcherUpdate(() => { _last = np; _lastPollLocal = DateTime.UtcNow; InvalidateVisual(); });
                _player.StatusChanged += (s, st) => DispatcherUpdate(() => InvalidateVisual());
            }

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

        public void Stop() => _progressTimer.Stop();

        private void DispatcherUpdate(Action a)
        {
            var app = Application.Current;
            if (app?.Dispatcher == null || app.Dispatcher.CheckAccess()) a();
            else app.Dispatcher.BeginInvoke(a);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;

            dc.DrawRoundedRectangle(CardBg, new Pen(CardBorder, 1.0), new Rect(0, 0, w, h), 10, 10);
            // Soft top inner highlight
            dc.DrawLine(new Pen(CardTopHighlight, 1.0), new Point(14, 1), new Point(w - 14, 1));

            // Header
            var headerFt = new FormattedText("Spotify", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 11, TextMuted, 1.0);
            dc.DrawText(headerFt, new Point(12, 10));

            if (_player == null)
            {
                var offFt = new FormattedText("OFFLINE", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 12, TextMuted, 1.0);
                dc.DrawText(offFt, new Point(20, 40));
                return;
            }

            // Status pill on the right of the header
            string statusText;
            switch (_player.Status)
            {
                case SpotifyStatus.Active: statusText = "PLAYING"; break;
                case SpotifyStatus.NoActiveDevice: statusText = "NO DEVICE"; break;
                case SpotifyStatus.NotConnected: statusText = "NOT CONNECTED"; break;
                case SpotifyStatus.AuthError: statusText = "RECONNECT"; break;
                case SpotifyStatus.Unconfigured: statusText = "NOT CONFIGURED"; break;
                default: statusText = "—"; break;
            }
            var statusFt = new FormattedText(statusText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 9, Accent, 1.0);
            dc.DrawText(statusFt, new Point(w - statusFt.Width - 12, 12));

            // Divider under header
            var sepPen = new Pen(new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)), 0.7);
            sepPen.Freeze();
            dc.DrawLine(sepPen, new Point(8, 30), new Point(w - 8, 30));

            if (_player.Status == SpotifyStatus.Unconfigured)
            {
                DrawUnconfigured(dc, w, h);
                return;
            }
            if (_player.Status == SpotifyStatus.NotConnected || _player.Status == SpotifyStatus.AuthError)
            {
                DrawConnectPrompt(dc, w, h);
                return;
            }
            if (_player.Status == SpotifyStatus.NoActiveDevice || _player.NowPlaying == null)
            {
                DrawNoDevice(dc, w, h);
                return;
            }
            DrawNowPlaying(dc, w, h);
        }

        private void DrawUnconfigured(DrawingContext dc, double w, double h)
        {
            var ft = new FormattedText("Add your Client ID in Settings → Spotify.", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, TextMuted, 1.0);
            dc.DrawText(ft, new Point(12, 40));
        }

        private void DrawConnectPrompt(DrawingContext dc, double w, double h)
        {
            var ft1 = new FormattedText(_player.Status == SpotifyStatus.AuthError ? "Session expired." : "Spotify is authorized, but you haven't connected yet.", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, TextMuted, 1.0);
            dc.DrawText(ft1, new Point(12, 40));
            // Centered "Connect" button
            double btnW = 100, btnH = 30;
            double btnX = (w - btnW) / 2, btnY = 60;
            var rect = new Rect(btnX, btnY, btnW, btnH);
            dc.DrawRoundedRectangle(Accent, null, rect, 6, 6);
            var ft2 = new FormattedText(_player.Status == SpotifyStatus.AuthError ? "Reconnect" : "Connect Spotify", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 11, Freeze(new SolidColorBrush(Color.FromRgb(0x0A, 0x14, 0x1E))), 1.0);
            dc.DrawText(ft2, new Point(btnX + (btnW - ft2.Width) / 2, btnY + (btnH - ft2.Height) / 2));
            _connectButtonRect = rect;
        }

        private Rect _connectButtonRect = Rect.Empty;
        private Rect _playButtonRect = Rect.Empty;
        private Rect _prevButtonRect = Rect.Empty;
        private Rect _nextButtonRect = Rect.Empty;

        private void DrawNoDevice(DrawingContext dc, double w, double h)
        {
            var ft = new FormattedText("No active device. Open Spotify desktop and start playing a track.", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, TextMuted, 1.0);
            dc.DrawText(ft, new Point(12, 42));
            var ft2 = new FormattedText("Nova will pick it up automatically.", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 9, TextDim, 1.0);
            dc.DrawText(ft2, new Point(12, 58));
        }

        private void DrawNowPlaying(DrawingContext dc, double w, double h)
        {
            var np = _player.NowPlaying!;
            // Album art (small thumbnail).
            double artSize = 60;
            double artX = 12, artY = 40;
            if (_currentArt != null)
            {
                dc.DrawImage(_currentArt, new Rect(artX, artY, artSize, artSize));
            }
            else
            {
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xBF, 0x3B)), null, new Rect(artX, artY, artSize, artSize), 4, 4);
                var placeholder = new FormattedText("♪", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 24, Accent, 1.0);
                dc.DrawText(placeholder, new Point(artX + (artSize - placeholder.Width) / 2, artY + (artSize - placeholder.Height) / 2 - 4));
            }
            if (!string.IsNullOrEmpty(np.AlbumArtUrl) && np.AlbumArtUrl != _lastArtUrl)
            {
                _lastArtUrl = np.AlbumArtUrl;
                _ = LoadArt(np.AlbumArtUrl);
            }

            // Title + artist (right of art).
            double textX = artX + artSize + 12;
            double textW = w - textX - 12;
            var titleFt = new FormattedText(Trim(np.Title, 28), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 11, TextPrimary, 1.0);
            dc.DrawText(titleFt, new Point(textX, artY + 4));
            var artistFt = new FormattedText(Trim(np.Artist, 32), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 10, TextMuted, 1.0);
            dc.DrawText(artistFt, new Point(textX, artY + 22));
            var albumFt = new FormattedText(Trim(np.Album, 32), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 9, TextDim, 1.0);
            dc.DrawText(albumFt, new Point(textX, artY + 40));
            // Device label
            if (!string.IsNullOrEmpty(np.DeviceName))
            {
                var devFt = new FormattedText("On " + Trim(np.DeviceName, 22), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 8, TextDim, 1.0);
                dc.DrawText(devFt, new Point(textX, artY + 54));
            }

            // Progress bar (interpolated between polls).
            double barY = artY + artSize + 14;
            double barH = 3;
            double barW = w - 24;
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)), null, new Rect(12, barY, barW, barH), 1.5, 1.5);
            // Interpolate progress locally so the bar moves smoothly
            double positionMs = np.ProgressMs;
            if (np.IsPlaying && _lastPollLocal != DateTime.MinValue)
            {
                positionMs += (DateTime.UtcNow - _lastPollLocal).TotalMilliseconds;
            }
            double pct = np.DurationMs > 0 ? Math.Clamp(positionMs / np.DurationMs, 0, 1) : 0;
            if (pct > 0)
            {
                dc.DrawRoundedRectangle(Accent, null, new Rect(12, barY, barW * pct, barH), 1.5, 1.5);
            }

            // Time labels.
            var timeFt = new FormattedText($"{FormatTime((long)positionMs)} / {FormatTime(np.DurationMs)}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, 8, TextDim, 1.0);
            dc.DrawText(timeFt, new Point(12, barY + 6));

            // Transport buttons centered.
            double tY = barY + 22;
            double btnSize = 26;
            double playSize = 34;
            double totalW = btnSize + 12 + playSize + 12 + btnSize;
            double startX = (w - totalW) / 2;
            _prevButtonRect = DrawRoundButton(dc, new Point(startX + btnSize / 2, tY + playSize / 2), btnSize, "⏮", false, true);
            _playButtonRect = DrawRoundButton(dc, new Point(startX + btnSize + 12 + playSize / 2, tY + playSize / 2), playSize, np.IsPlaying ? "⏸" : "▶", true, true);
            _nextButtonRect = DrawRoundButton(dc, new Point(startX + totalW - btnSize / 2, tY + playSize / 2), btnSize, "⏭", false, true);
        }

        private Rect DrawRoundButton(DrawingContext dc, Point center, double size, string glyph, bool primary, bool hit)
        {
            var r = new Rect(center.X - size / 2, center.Y - size / 2, size, size);
            Brush bg = primary ? PlayButtonBg : IconBtnBg;
            Pen? pen = hit ? new Pen(IconBtnBorder, 1.0) : null;
            if (pen != null) pen.Freeze();
            dc.DrawEllipse(bg, pen, center, size / 2, size / 2);
            var ft = new FormattedText(glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Tf, primary ? 14 : 11, primary ? Freeze(new SolidColorBrush(Color.FromRgb(0x0A, 0x14, 0x1E))) : TextPrimary, 1.0);
            dc.DrawText(ft, new Point(r.X + (r.Width - ft.Width) / 2, r.Y + (r.Height - ft.Height) / 2));
            return r;
        }

        private async System.Threading.Tasks.Task LoadArt(string url)
        {
            try
            {
                var bytes = await _artClient.GetByteArrayAsync(url);
                DispatcherUpdate(() =>
                {
                    try
                    {
                        var bmp = new BitmapImage();
                        using var ms = new MemoryStream(bytes);
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.StreamSource = ms;
                        bmp.DecodePixelWidth = 120; // small, saves memory
                        bmp.EndInit();
                        bmp.Freeze();
                        _currentArt = bmp;
                        InvalidateVisual();
                    }
                    catch { }
                });
            }
            catch { }
        }

        private static string Trim(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        }

        private static string FormatTime(long ms)
        {
            if (ms <= 0) return "0:00";
            int total = (int)(ms / 1000);
            int m = total / 60, s = total % 60;
            return $"{m}:{s:D2}";
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            var p = e.GetPosition(this);
            if (_connectButtonRect.Contains(p))
            {
                _ = _auth.AuthorizeAsync();
                return;
            }
            if (_player.NowPlaying == null) return;
            if (_prevButtonRect.Contains(p))
            {
                _ = _player.PreviousAsync();
            }
            else if (_playButtonRect.Contains(p))
            {
                _ = _player.NowPlaying.IsPlaying ? _player.PauseAsync() : _player.PlayAsync();
            }
            else if (_nextButtonRect.Contains(p))
            {
                _ = _player.NextAsync();
            }
        }
    }
}