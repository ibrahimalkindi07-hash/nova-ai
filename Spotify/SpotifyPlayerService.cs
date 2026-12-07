using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Nova.Configuration;
using Nova.Utilities;

namespace Nova.Spotify
{
    /// <summary>
    /// Talks to the Spotify Web API on behalf of Nova's
    /// Music panel and the agent's <c>music_control</c> tool.
    ///
    /// Three responsibilities, intentionally separate:
    /// <list type="bullet">
    /// <item><b>Token lifecycle</b> — keeps the access token
    ///   fresh by calling <see cref="SpotifyAuthService.RefreshAccessTokenAsync"/>
    ///   when the cached token is within 30s of expiry.</item>
    /// <item><b>Playback control</b> — play / pause / next /
    ///   previous / seek / volume. These are fire-and-forget
    ///   HTTP PUTs; if no device is active, the Spotify API
    ///   returns 404 NO_ACTIVE_DEVICE and we surface that
    ///   as a clear status.</item>
    /// <item><b>Now-playing poll</b> — runs a background
    ///   timer that fetches <c>/me/player/currently-playing</c>
    ///   every 2s and raises <see cref="NowPlayingChanged"/>
    ///   for the UI to bind to.</item>
    /// </list>
    /// </summary>
    public sealed class SpotifyPlayerService : IDisposable
    {
        private const string ApiBase = "https://api.spotify.com/v1";

        private readonly SpotifyConfig _config;
        private readonly SpotifyAuthService _auth;
        private readonly SpotifyTokenStore _tokens;
        private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };

        private CancellationTokenSource? _pollCts;
        private Task? _pollTask;
        private SpotifyStatus _status = SpotifyStatus.Unconfigured;
        private SpotifyNowPlaying? _nowPlaying;
        private readonly object _stateLock = new();

        public event EventHandler<SpotifyNowPlaying?>? NowPlayingChanged;
        public event EventHandler<SpotifyStatus>? StatusChanged;

        public SpotifyPlayerService(SpotifyConfig config, SpotifyAuthService auth, SpotifyTokenStore tokens)
        {
            _config = config;
            _auth = auth;
            _tokens = tokens;
            _status = ComputeStatus();
        }

        public SpotifyNowPlaying? NowPlaying { get { lock (_stateLock) return _nowPlaying; } }
        public SpotifyStatus Status { get { lock (_stateLock) return _status; } }

        /// <summary>Starts (or restarts) the background now-playing poller.</summary>
        public void StartPolling()
        {
            StopPolling();
            _pollCts = new CancellationTokenSource();
            _pollTask = Task.Run(() => PollLoopAsync(_pollCts.Token));
        }

        public void StopPolling()
        {
            try { _pollCts?.Cancel(); } catch { }
            _pollCts = null;
            _pollTask = null;
        }

        // ---- status ----

        private SpotifyStatus ComputeStatus()
        {
            if (!_auth.IsClientIdConfigured) return SpotifyStatus.Unconfigured;
            if (!_tokens.HasRefreshToken) return SpotifyStatus.NotConnected;
            if (!_tokens.AccessTokenIsFresh()) return SpotifyStatus.AuthError;
            // We only know the actual device state after a poll.
            return _status == SpotifyStatus.AuthError ? SpotifyStatus.AuthError : _status;
        }

        private void SetStatus(SpotifyStatus newStatus, bool raise = true)
        {
            SpotifyStatus old;
            lock (_stateLock) { old = _status; if (old == newStatus) return; _status = newStatus; }
            if (raise) StatusChanged?.Invoke(this, newStatus);
        }

        // ---- background poll ----

        private async Task PollLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await PollOnceAsync(ct);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex)
                {
                    Logger.LogWarning($"Spotify poll: {ex.Message}");
                }
                try { await Task.Delay(TimeSpan.FromSeconds(2), ct); }
                catch (OperationCanceledException) { return; }
            }
        }

        private async Task PollOnceAsync(CancellationToken ct)
        {
            if (!_auth.IsClientIdConfigured)
            {
                SetStatus(SpotifyStatus.Unconfigured);
                return;
            }
            if (!_tokens.HasRefreshToken)
            {
                SetStatus(SpotifyStatus.NotConnected);
                return;
            }
            if (!_tokens.AccessTokenIsFresh())
            {
                var refreshed = await _auth.RefreshAccessTokenAsync(ct);
                if (refreshed == null)
                {
                    SetStatus(SpotifyStatus.AuthError);
                    return;
                }
            }

            var token = _tokens.GetAccessToken();
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, ApiBase + "/me/player/currently-playing");
                req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                using var resp = await _http.SendAsync(req, ct);
                if (resp.StatusCode == System.Net.HttpStatusCode.NoContent)
                {
                    // 204 = nothing playing
                    UpdateNowPlaying(null);
                    SetStatus(SpotifyStatus.NoActiveDevice);
                    return;
                }
                if (!resp.IsSuccessStatusCode)
                {
                    var errBody = await resp.Content.ReadAsStringAsync(ct);
                    if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                    {
                        Logger.LogWarning("Spotify poll: 401; will refresh and retry.");
                        var refreshed = await _auth.RefreshAccessTokenAsync(ct);
                        if (refreshed == null) SetStatus(SpotifyStatus.AuthError);
                    }
                    else
                    {
                        Logger.LogWarning($"Spotify poll: HTTP {(int)resp.StatusCode} — {errBody}");
                    }
                    return;
                }
                var json = await resp.Content.ReadAsStringAsync(ct);
                var playing = ParseNowPlaying(json);
                UpdateNowPlaying(playing);
                SetStatus(playing == null ? SpotifyStatus.NoActiveDevice : SpotifyStatus.Active);
            }
            catch (HttpRequestException ex)
            {
                Logger.LogWarning($"Spotify poll: network — {ex.Message}");
            }
        }

        private void UpdateNowPlaying(SpotifyNowPlaying? value)
        {
            SpotifyNowPlaying? old;
            lock (_stateLock) { old = _nowPlaying; _nowPlaying = value; }
            if (!ReferenceEquals(old, value)) NowPlayingChanged?.Invoke(this, value);
        }

        private static SpotifyNowPlaying? ParseNowPlaying(string json)
        {
            try
            {
                var doc = JsonSerializer.Deserialize<CurrentlyPlayingResponse>(json, JsonOpts);
                if (doc?.Item == null) return null;
                var item = doc.Item;
                return new SpotifyNowPlaying
                {
                    IsPlaying = doc.IsPlaying,
                    Title = item.Name ?? string.Empty,
                    Artist = item.Artists != null && item.Artists.Count > 0
                        ? string.Join(", ", item.Artists.Select(a => a.Name).Where(n => !string.IsNullOrEmpty(n)))
                        : string.Empty,
                    Album = item.Album?.Name ?? string.Empty,
                    AlbumArtUrl = item.Album?.Images?.FirstOrDefault()?.Url ?? string.Empty,
                    DeviceName = doc.Device?.Name ?? string.Empty,
                    DeviceId = doc.Device?.Id ?? string.Empty,
                    DurationMs = item.DurationMs,
                    ProgressMs = doc.ProgressMs,
                    TrackUri = item.Uri ?? string.Empty,
                    FetchedAtUtc = DateTime.UtcNow
                };
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"Spotify: parse error — {ex.Message}");
                return null;
            }
        }

        // ---- control surface (used by both the UI and the agent's music_control tool) ----

        public async Task<bool> PlayAsync(string? trackUri = null, CancellationToken ct = default)
        {
            return await SendControlAsync(HttpMethod.Put, "/me/player/play", ct,
                trackUri == null ? null : new { uris = new[] { trackUri } });
        }

        public async Task<bool> PauseAsync(CancellationToken ct = default) =>
            await SendControlAsync(HttpMethod.Put, "/me/player/pause", ct, body: null);

        public async Task<bool> NextAsync(CancellationToken ct = default) =>
            await SendControlAsync(HttpMethod.Post, "/me/player/next", ct, body: null);

        public async Task<bool> PreviousAsync(CancellationToken ct = default) =>
            await SendControlAsync(HttpMethod.Post, "/me/player/previous", ct, body: null);

        public async Task<bool> SeekAsync(int positionMs, CancellationToken ct = default) =>
            await SendControlAsync(HttpMethod.Put, $"/me/player/seek?position_ms={positionMs}", ct, body: null);

        public async Task<bool> SetVolumeAsync(int percent, CancellationToken ct = default)
        {
            percent = Math.Clamp(percent, 0, 100);
            return await SendControlAsync(HttpMethod.Put, $"/me/player/volume?volume_percent={percent}", ct, body: null);
        }

        public async Task<List<SpotifyDevice>> GetDevicesAsync(CancellationToken ct = default)
        {
            var result = new List<SpotifyDevice>();
            try
            {
                if (!_tokens.AccessTokenIsFresh())
                {
                    var refreshed = await _auth.RefreshAccessTokenAsync(ct);
                    if (refreshed == null) { SetStatus(SpotifyStatus.AuthError); return result; }
                }
                using var req = new HttpRequestMessage(HttpMethod.Get, ApiBase + "/me/player/devices");
                req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _tokens.GetAccessToken());
                using var resp = await _http.SendAsync(req, ct);
                if (!resp.IsSuccessStatusCode) return result;
                var json = await resp.Content.ReadAsStringAsync(ct);
                var parsed = JsonSerializer.Deserialize<DevicesResponse>(json, JsonOpts);
                if (parsed?.Devices != null)
                {
                    result.AddRange(parsed.Devices.Select(d => new SpotifyDevice
                    {
                        Id = d.Id ?? string.Empty,
                        Name = d.Name ?? string.Empty,
                        Type = d.Type ?? string.Empty,
                        IsActive = d.IsActive,
                        VolumePercent = d.VolumePercent
                    }));
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"Spotify: GetDevices — {ex.Message}");
            }
            return result;
        }

        /// <summary>
        /// Best-effort "play this query" — searches Spotify
        /// for the top matching track and starts playback on
        /// the active device. Used by the agent's
        /// <c>music_control</c> "play" action when no track
        /// URI was given.
        /// </summary>
        public async Task<bool> SearchAndPlayAsync(string query, CancellationToken ct = default)
        {
            try
            {
                if (!_tokens.AccessTokenIsFresh())
                {
                    var refreshed = await _auth.RefreshAccessTokenAsync(ct);
                    if (refreshed == null) { SetStatus(SpotifyStatus.AuthError); return false; }
                }
                var url = ApiBase + "/search?q=" + Uri.EscapeDataString(query) + "&type=track&limit=1";
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _tokens.GetAccessToken());
                using var resp = await _http.SendAsync(req, ct);
                if (!resp.IsSuccessStatusCode) return false;
                var json = await resp.Content.ReadAsStringAsync(ct);
                var doc = JsonSerializer.Deserialize<SearchResponse>(json, JsonOpts);
                var first = doc?.Tracks?.Items?.FirstOrDefault();
                if (first?.Uri == null) return false;
                return await PlayAsync(first.Uri, ct);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Spotify: search-and-play");
                return false;
            }
        }

        // ---- internal HTTP helper ----

        private async Task<bool> SendControlAsync(HttpMethod method, string pathAndQuery, CancellationToken ct, object? body)
        {
            try
            {
                if (!_tokens.AccessTokenIsFresh())
                {
                    var refreshed = await _auth.RefreshAccessTokenAsync(ct);
                    if (refreshed == null) { SetStatus(SpotifyStatus.AuthError); return false; }
                }
                var url = ApiBase + pathAndQuery;
                using var req = new HttpRequestMessage(method, url);
                req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _tokens.GetAccessToken());
                if (body != null)
                {
                    var json = JsonSerializer.Serialize(body);
                    req.Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
                }
                using var resp = await _http.SendAsync(req, ct);
                if (resp.IsSuccessStatusCode || resp.StatusCode == System.Net.HttpStatusCode.NoContent) return true;
                if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    Logger.LogWarning("Spotify control: 404 NO_ACTIVE_DEVICE — open Spotify desktop and start playing something first.");
                    SetStatus(SpotifyStatus.NoActiveDevice);
                    return false;
                }
                if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                {
                    var refreshed = await _auth.RefreshAccessTokenAsync(ct);
                    if (refreshed == null) { SetStatus(SpotifyStatus.AuthError); return false; }
                    return await SendControlAsync(method, pathAndQuery, ct, body); // one retry with fresh token
                }
                var err = await resp.Content.ReadAsStringAsync(ct);
                Logger.LogWarning($"Spotify control: HTTP {(int)resp.StatusCode} — {err}");
                return false;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Spotify: control");
                return false;
            }
        }

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true
        };

        // ---- JSON DTOs (private) ----

        private sealed class CurrentlyPlayingResponse
        {
            [JsonPropertyName("is_playing")] public bool IsPlaying { get; set; }
            [JsonPropertyName("progress_ms")] public long ProgressMs { get; set; }
            [JsonPropertyName("item")] public TrackItem? Item { get; set; }
            [JsonPropertyName("device")] public DeviceInfo? Device { get; set; }
        }
        private sealed class TrackItem
        {
            [JsonPropertyName("name")] public string? Name { get; set; }
            [JsonPropertyName("uri")] public string? Uri { get; set; }
            [JsonPropertyName("duration_ms")] public long DurationMs { get; set; }
            [JsonPropertyName("artists")] public List<ArtistInfo>? Artists { get; set; }
            [JsonPropertyName("album")] public AlbumInfo? Album { get; set; }
        }
        private sealed class ArtistInfo { [JsonPropertyName("name")] public string? Name { get; set; } }
        private sealed class AlbumInfo
        {
            [JsonPropertyName("name")] public string? Name { get; set; }
            [JsonPropertyName("images")] public List<ImageInfo>? Images { get; set; }
        }
        private sealed class ImageInfo { [JsonPropertyName("url")] public string? Url { get; set; } }
        private sealed class DeviceInfo
        {
            [JsonPropertyName("id")] public string? Id { get; set; }
            [JsonPropertyName("name")] public string? Name { get; set; }
        }
        private sealed class DevicesResponse { [JsonPropertyName("devices")] public List<DeviceFull>? Devices { get; set; } }
        private sealed class DeviceFull
        {
            [JsonPropertyName("id")] public string? Id { get; set; }
            [JsonPropertyName("name")] public string? Name { get; set; }
            [JsonPropertyName("type")] public string? Type { get; set; }
            [JsonPropertyName("is_active")] public bool IsActive { get; set; }
            [JsonPropertyName("volume_percent")] public int VolumePercent { get; set; }
        }
        private sealed class SearchResponse
        {
            [JsonPropertyName("tracks")] public TrackSearchResult? Tracks { get; set; }
        }
        private sealed class TrackSearchResult
        {
            [JsonPropertyName("items")] public List<TrackItem>? Items { get; set; }
        }

        public void Dispose()
        {
            StopPolling();
            _http.Dispose();
        }
    }
}
