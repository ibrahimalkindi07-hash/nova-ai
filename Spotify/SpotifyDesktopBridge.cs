using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Nova.Utilities;

namespace Nova.Spotify
{
    /// <summary>
    /// Makes Nova drive the <b>Spotify desktop app</b> instead of a browser tab.
    ///
    /// The Web API does not play audio itself — it aims playback at a
    /// Spotify Connect device. The desktop app is such a device, so the
    /// whole job is: make sure the app is running, wait for it to appear
    /// in <c>/me/player/devices</c>, then transfer playback onto it. After
    /// that every play / pause / next / volume call from
    /// <see cref="SpotifyPlayerService"/> lands in the desktop app.
    ///
    /// Call <see cref="EnsureDesktopReadyAsync"/> before any playback
    /// command, and on the Music panel's "Connect" button. It is cheap and
    /// idempotent once the device is bound.
    ///
    /// The only time a browser opens is the one-time Spotify consent screen
    /// in <see cref="SpotifyAuthService"/>. That is required by OAuth and
    /// happens once per machine; the refresh token is stored afterwards.
    /// </summary>
    public sealed class SpotifyDesktopBridge : IDisposable
    {
        private const string ApiBase = "https://api.spotify.com/v1";
        private const string ProcessName = "Spotify";

        private static readonly JsonSerializerOptions JsonOpts =
            new() { PropertyNameCaseInsensitive = true };

        private readonly SpotifyAuthService _auth;
        private readonly SpotifyTokenStore _tokens;
        private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };
        private readonly SemaphoreSlim _gate = new(1, 1);

        private string _boundDeviceId = string.Empty;
        private string _boundDeviceName = string.Empty;
        private DateTime _lastVerifiedUtc = DateTime.MinValue;

        /// <summary>How long a successful bind is trusted before we re-check the device list.</summary>
        private static readonly TimeSpan BindTtl = TimeSpan.FromSeconds(30);

        public SpotifyDesktopBridge(SpotifyAuthService auth, SpotifyTokenStore tokens)
        {
            _auth = auth ?? throw new ArgumentNullException(nameof(auth));
            _tokens = tokens ?? throw new ArgumentNullException(nameof(tokens));
        }

        /// <summary>Raised whenever the bridge changes what it is doing, for the Music panel's status line.</summary>
        public event EventHandler<string>? Progress;

        /// <summary>The desktop device Nova is currently aimed at. Empty until the first successful bind.</summary>
        public string BoundDeviceName => _boundDeviceName;

        public bool IsBound => !string.IsNullOrEmpty(_boundDeviceId);

        /// <summary>True when the Spotify desktop app has a live process on this machine.</summary>
        public static bool IsDesktopAppRunning()
        {
            try { return Process.GetProcessesByName(ProcessName).Length > 0; }
            catch { return false; }
        }

        // ------------------------------------------------------------------
        // Main entry point
        // ------------------------------------------------------------------

        /// <summary>
        /// Guarantees that the Spotify desktop app is running and is the
        /// active playback device. Returns the device id, or empty on failure.
        /// </summary>
        /// <param name="startPlaying">
        /// When true, playback resumes on the desktop app the moment it takes
        /// over. When false (the default) the transfer is silent — the app just
        /// becomes the target for the next command.
        /// </param>
        public async Task<string> EnsureDesktopReadyAsync(bool startPlaying = false, CancellationToken ct = default)
        {
            await _gate.WaitAsync(ct);
            try
            {
                if (IsBound && DateTime.UtcNow - _lastVerifiedUtc < BindTtl)
                {
                    return _boundDeviceId;
                }

                if (!_auth.IsClientIdConfigured || !_tokens.HasRefreshToken)
                {
                    Report("Spotify is not connected yet — open Settings and connect your account.");
                    return string.Empty;
                }

                // 1. The app has to be alive before it can register as a device.
                if (!IsDesktopAppRunning())
                {
                    Report("Starting the Spotify app…");
                    if (!LaunchDesktopApp())
                    {
                        Report("Couldn't start Spotify. Open the app once, then try again.");
                        return string.Empty;
                    }
                }

                // 2. Wait for it to show up on Spotify Connect. A cold start
                //    typically takes 3–8 seconds to register.
                var device = await WaitForDesktopDeviceAsync(TimeSpan.FromSeconds(20), ct);
                if (device == null)
                {
                    Report("Spotify is open but hasn't come online yet. Make sure you're signed in to the app.");
                    return string.Empty;
                }

                // 3. Aim playback at it.
                if (!device.IsActive)
                {
                    Report($"Handing playback to {device.Name}…");
                    var transferred = await TransferPlaybackAsync(device.Id, startPlaying, ct);
                    if (!transferred)
                    {
                        Report("Spotify refused the handover. A Premium account is required to control playback.");
                        return string.Empty;
                    }
                    // Spotify applies the transfer asynchronously.
                    await Task.Delay(TimeSpan.FromMilliseconds(600), ct);
                }

                _boundDeviceId = device.Id;
                _boundDeviceName = device.Name;
                _lastVerifiedUtc = DateTime.UtcNow;
                Report($"Playing on {device.Name}");
                Logger.LogInfo($"Spotify: bound to desktop device '{device.Name}' ({device.Id}).");
                return _boundDeviceId;
            }
            catch (OperationCanceledException)
            {
                return string.Empty;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Spotify: ensure desktop ready");
                return string.Empty;
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>Forgets the bound device so the next call re-discovers it. Call this on disconnect or when the user picks a different device.</summary>
        public void Invalidate()
        {
            _boundDeviceId = string.Empty;
            _boundDeviceName = string.Empty;
            _lastVerifiedUtc = DateTime.MinValue;
        }

        // ------------------------------------------------------------------
        // Launching the app
        // ------------------------------------------------------------------

        /// <summary>
        /// Starts the Spotify desktop app. Tries the <c>spotify:</c> URI handler
        /// first — it works for the Microsoft Store build, the standalone
        /// installer, and any future packaging — then falls back to the two
        /// well-known install paths.
        /// </summary>
        public static bool LaunchDesktopApp()
        {
            // Preferred: the protocol handler Spotify registers on install.
            try
            {
                Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true });
                return true;
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"Spotify: protocol launch failed — {ex.Message}");
            }

            foreach (var path in CandidateExecutablePaths())
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                    Logger.LogInfo($"Spotify: launched from {path}.");
                    return true;
                }
                catch (Exception ex)
                {
                    Logger.LogWarning($"Spotify: launch from '{path}' failed — {ex.Message}");
                }
            }

            return false;
        }

        private static IEnumerable<string> CandidateExecutablePaths()
        {
            // Standalone installer (per-user).
            yield return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Spotify", "Spotify.exe");

            // Some enterprise installs land in Program Files.
            yield return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "Spotify", "Spotify.exe");
        }

        // ------------------------------------------------------------------
        // Device discovery
        // ------------------------------------------------------------------

        /// <summary>
        /// Polls the device list until a Computer-type device on this machine
        /// appears, or the timeout elapses.
        /// </summary>
        private async Task<SpotifyDevice?> WaitForDesktopDeviceAsync(TimeSpan timeout, CancellationToken ct)
        {
            var deadline = DateTime.UtcNow + timeout;
            var delay = TimeSpan.FromMilliseconds(700);

            while (DateTime.UtcNow < deadline)
            {
                ct.ThrowIfCancellationRequested();

                var devices = await GetDevicesAsync(ct);
                var match = PickDesktopDevice(devices);
                if (match != null) return match;

                await Task.Delay(delay, ct);
                // Back off gently so a slow cold start doesn't hammer the API.
                delay = TimeSpan.FromMilliseconds(Math.Min(delay.TotalMilliseconds * 1.4, 2500));
            }

            return null;
        }

        /// <summary>
        /// Chooses the device that is this PC's Spotify app. Preference order:
        /// a Computer named after this machine, any active Computer, any
        /// Computer at all. Phones and speakers are never chosen — the point
        /// of this class is to stay on the desktop.
        /// </summary>
        private static SpotifyDevice? PickDesktopDevice(IReadOnlyList<SpotifyDevice> devices)
        {
            if (devices.Count == 0) return null;

            var computers = devices
                .Where(d => string.Equals(d.Type, "Computer", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (computers.Count == 0) return null;

            var machine = Environment.MachineName;
            var byName = computers.FirstOrDefault(d =>
                d.Name.Contains(machine, StringComparison.OrdinalIgnoreCase));
            if (byName != null) return byName;

            return computers.FirstOrDefault(d => d.IsActive) ?? computers[0];
        }

        /// <summary>Reads <c>/me/player/devices</c>. Returns an empty list rather than throwing.</summary>
        public async Task<List<SpotifyDevice>> GetDevicesAsync(CancellationToken ct = default)
        {
            var result = new List<SpotifyDevice>();
            try
            {
                using var resp = await SendAsync(HttpMethod.Get, "/me/player/devices", null, ct);
                if (resp == null || !resp.IsSuccessStatusCode) return result;

                var json = await resp.Content.ReadAsStringAsync(ct);
                var parsed = JsonSerializer.Deserialize<DevicesResponse>(json, JsonOpts);
                if (parsed?.Devices == null) return result;

                result.AddRange(parsed.Devices.Select(d => new SpotifyDevice
                {
                    Id = d.Id ?? string.Empty,
                    Name = d.Name ?? string.Empty,
                    Type = d.Type ?? string.Empty,
                    IsActive = d.IsActive,
                    VolumePercent = d.VolumePercent ?? 0
                }).Where(d => !string.IsNullOrEmpty(d.Id)));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                Logger.LogWarning($"Spotify: device list — {ex.Message}");
            }
            return result;
        }

        // ------------------------------------------------------------------
        // Transfer
        // ------------------------------------------------------------------

        /// <summary>
        /// PUT <c>/me/player</c> — moves the user's playback session onto
        /// <paramref name="deviceId"/>. This is the call that makes audio come
        /// out of the desktop app rather than anywhere else.
        /// </summary>
        public async Task<bool> TransferPlaybackAsync(string deviceId, bool play, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(deviceId)) return false;

            var body = new TransferRequest { DeviceIds = new[] { deviceId }, Play = play };
            using var resp = await SendAsync(HttpMethod.Put, "/me/player", body, ct);
            if (resp == null) return false;

            if (resp.IsSuccessStatusCode) return true;

            var detail = await SafeReadAsync(resp, ct);
            Logger.LogWarning($"Spotify: transfer → HTTP {(int)resp.StatusCode} {detail}");
            return false;
        }

        /// <summary>
        /// Lets the user aim Nova at a specific device from the Music panel's
        /// device list, without losing the "prefer desktop" default.
        /// </summary>
        public async Task<bool> SwitchToDeviceAsync(SpotifyDevice device, CancellationToken ct = default)
        {
            if (device == null || string.IsNullOrEmpty(device.Id)) return false;
            var ok = await TransferPlaybackAsync(device.Id, play: true, ct);
            if (!ok) return false;

            _boundDeviceId = device.Id;
            _boundDeviceName = device.Name;
            _lastVerifiedUtc = DateTime.UtcNow;
            Report($"Playing on {device.Name}");
            return true;
        }

        // ------------------------------------------------------------------
        // HTTP plumbing
        // ------------------------------------------------------------------

        /// <summary>
        /// Sends an authorised request, refreshing the access token when it is
        /// stale and retrying exactly once on a 401.
        /// </summary>
        private async Task<HttpResponseMessage?> SendAsync(
            HttpMethod method, string path, object? body, CancellationToken ct, bool isRetry = false)
        {
            try
            {
                if (!_tokens.AccessTokenIsFresh())
                {
                    var refreshed = await _auth.RefreshAccessTokenAsync(ct);
                    if (refreshed == null)
                    {
                        Logger.LogWarning("Spotify: token refresh failed; reconnect in Settings.");
                        return null;
                    }
                }

                using var req = new HttpRequestMessage(method, ApiBase + path);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _tokens.GetAccessToken());
                if (body != null)
                {
                    req.Content = new StringContent(
                        JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
                }

                var resp = await _http.SendAsync(req, ct);

                if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized && !isRetry)
                {
                    resp.Dispose();
                    var refreshed = await _auth.RefreshAccessTokenAsync(ct);
                    if (refreshed == null) return null;
                    return await SendAsync(method, path, body, ct, isRetry: true);
                }

                return resp;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                Logger.LogWarning($"Spotify: {method} {path} — {ex.Message}");
                return null;
            }
        }

        private static async Task<string> SafeReadAsync(HttpResponseMessage resp, CancellationToken ct)
        {
            try { return await resp.Content.ReadAsStringAsync(ct); }
            catch { return string.Empty; }
        }

        private void Report(string message) => Progress?.Invoke(this, message);

        // ------------------------------------------------------------------
        // DTOs
        // ------------------------------------------------------------------

        private sealed class TransferRequest
        {
            [JsonPropertyName("device_ids")] public string[] DeviceIds { get; set; } = Array.Empty<string>();
            [JsonPropertyName("play")] public bool Play { get; set; }
        }

        private sealed class DevicesResponse
        {
            [JsonPropertyName("devices")] public List<DeviceDto>? Devices { get; set; }
        }

        private sealed class DeviceDto
        {
            [JsonPropertyName("id")] public string? Id { get; set; }
            [JsonPropertyName("name")] public string? Name { get; set; }
            [JsonPropertyName("type")] public string? Type { get; set; }
            [JsonPropertyName("is_active")] public bool IsActive { get; set; }
            [JsonPropertyName("volume_percent")] public int? VolumePercent { get; set; }
        }

        public void Dispose()
        {
            _http.Dispose();
            _gate.Dispose();
        }
    }
}
