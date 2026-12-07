using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Nova.Configuration;
using Nova.Utilities;

namespace Nova.Spotify
{
    /// <summary>
    /// Owns the Spotify OAuth flow. Implements the standard
    /// Authorization Code with PKCE pattern (RFC 7636) so no
    /// client secret ever has to live in the user's machine.
    ///
    /// <list type="number">
    /// <item>User clicks "Connect Spotify" in the Music panel.</item>
    /// <item>This service generates a <c>code_verifier</c> +
    ///   <c>code_challenge</c> pair and opens the system browser
    ///   to <c>https://accounts.spotify.com/authorize</c>.</item>
    /// <item>Spotify asks the user to log in and approve. It
    ///   then redirects to <c>http://localhost:{port}/callback?code=…</c>.</item>
    /// <item>An <see cref="HttpListener"/> on that port catches
    ///   the redirect, validates the <c>state</c> token, and
    ///   POSTs the code (with the original code_verifier) to
    ///   <c>https://accounts.spotify.com/api/token</c> to
    ///   exchange it for an access token + refresh token.</item>
    /// <item>Tokens go to <see cref="SpotifyTokenStore"/>.</item>
    /// </list>
    ///
    /// The browser is only used for the user-facing login step
    /// — no audio / music playback ever goes through it.
    /// </summary>
    public sealed class SpotifyAuthService : IDisposable
    {
        private const string AuthorizeEndpoint = "https://accounts.spotify.com/authorize";
        private const string TokenEndpoint = "https://accounts.spotify.com/api/token";

        private readonly SpotifyConfig _config;
        private readonly SpotifyTokenStore _tokens;
        private readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        private HttpListener? _listener;
        private string _expectedState = string.Empty;
        private string _codeVerifier = string.Empty;
        private readonly SemaphoreSlim _callbackLock = new(1, 1);

        public event EventHandler? AuthSucceeded;
        public event EventHandler<string>? AuthFailed;

        public SpotifyAuthService(SpotifyConfig config, SpotifyTokenStore tokens)
        {
            _config = config;
            _tokens = tokens;
        }

        public string RedirectUri => $"http://localhost:{_config.RedirectPort}/callback";

        public bool IsClientIdConfigured => !string.IsNullOrWhiteSpace(_config.ClientId);

        public bool IsConnected => _tokens.HasRefreshToken && _tokens.AccessTokenIsFresh();

        /// <summary>
        /// Launches the browser to Spotify's authorize URL and
        /// blocks until the user completes (or cancels) the
        /// flow. Safe to call from a UI button — the listener
        /// runs on a background thread and signals completion
        /// via the wait handle.
        /// </summary>
        public async Task<bool> AuthorizeAsync(CancellationToken ct = default)
        {
            if (!IsClientIdConfigured)
            {
                AuthFailed?.Invoke(this, "Spotify Client ID is not configured. Open Settings to set it.");
                return false;
            }

            await _callbackLock.WaitAsync(ct);
            try
            {
                _codeVerifier = GenerateCodeVerifier();
                var codeChallenge = ComputeCodeChallenge(_codeVerifier);
                _expectedState = GenerateRandomUrlSafe(32);

                var authUrl = BuildAuthorizeUrl(codeChallenge, _expectedState);

                StopListener();
                StartListener();

                Logger.LogInfo("Spotify: opening browser for authorization.");
                OpenBrowser(authUrl);

                // Wait up to 5 minutes for the user to finish the
                // login + consent screen. The listener signals
                // via _callbackReceived.
                var tcs = new TaskCompletionSource<bool>();
                void OnReceived(HttpListenerContext ctx)
                {
                    try
                    {
                        HandleCallback(ctx, tcs);
                    }
                    catch (Exception ex)
                    {
                        Logger.LogError($"Spotify: callback handler error — {ex.Message}");
                        tcs.TrySetResult(false);
                    }
                }
                _callbackHandler = OnReceived;
                using var timeoutCts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
                using var registration = linkedCts.Token.Register(() => tcs.TrySetResult(false));
                var ok = await tcs.Task;
                if (!ok)
                {
                    AuthFailed?.Invoke(this, "Spotify authorization was cancelled or timed out.");
                }
                else
                {
                    AuthSucceeded?.Invoke(this, EventArgs.Empty);
                }
                return ok;
            }
            finally
            {
                StopListener();
                _callbackLock.Release();
            }
        }

        /// <summary>
        /// Exchange a refresh token for a fresh access token.
        /// Called by the player service whenever the access
        /// token is within 30s of expiry. Returns the new
        /// access token; persists it via the token store.
        /// </summary>
        public async Task<string?> RefreshAccessTokenAsync(CancellationToken ct = default)
        {
            var refresh = _tokens.GetRefreshToken();
            if (string.IsNullOrEmpty(refresh))
            {
                Logger.LogWarning("Spotify: no refresh token; user must reconnect.");
                return null;
            }
            if (!IsClientIdConfigured)
            {
                Logger.LogWarning("Spotify: Client ID not set; cannot refresh.");
                return null;
            }

            try
            {
                using var form = new FormUrlEncodedContent(new[]
                {
                    new KeyValuePair<string, string>("grant_type", "refresh_token"),
                    new KeyValuePair<string, string>("refresh_token", refresh),
                    new KeyValuePair<string, string>("client_id", _config.ClientId),
                });
                using var resp = await _http.PostAsync(TokenEndpoint, form, ct);
                var body = await resp.Content.ReadAsStringAsync(ct);
                if (!resp.IsSuccessStatusCode)
                {
                    Logger.LogError($"Spotify: refresh failed ({(int)resp.StatusCode}) — {body}");
                    return null;
                }
                var token = JsonSerializer.Deserialize<TokenResponse>(body, JsonOpts);
                if (token?.AccessToken == null) return null;
                _tokens.SaveAccessToken(token.AccessToken, token.ExpiresIn);
                return token.AccessToken;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Spotify: refresh access token");
                return null;
            }
        }

        public void Disconnect() => _tokens.Clear();

        // ---- internals ----

        private Action<HttpListenerContext>? _callbackHandler;

        private void StartListener()
        {
            _listener = new HttpListener();
            _listener.Prefixes.Add(RedirectUri + "/");
            _listener.Start();
            _listener.BeginGetContext(OnContext, null);
        }

        private void StopListener()
        {
            try
            {
                _listener?.Stop();
                _listener?.Close();
            }
            catch { /* ignore */ }
            _listener = null;
        }

        private void OnContext(IAsyncResult ar)
        {
            if (_listener == null) return;
            HttpListenerContext ctx;
            try { ctx = _listener.EndGetContext(ar); }
            catch { return; }

            try
            {
                _callbackHandler?.Invoke(ctx);
            }
            catch (Exception ex)
            {
                Logger.LogError($"Spotify: callback processing failed — {ex.Message}");
            }

            // Keep accepting requests only if the listener is
            // still alive; otherwise this is the last one.
            if (_listener?.IsListening == true)
            {
                try { _listener.BeginGetContext(OnContext, null); }
                catch { /* listener closed mid-call */ }
            }
        }

        private void HandleCallback(HttpListenerContext ctx, TaskCompletionSource<bool> tcs)
        {
            var query = HttpUtility.ParseQueryString(ctx.Request.Url?.Query ?? string.Empty);
            var code = query["code"];
            var error = query["error"];
            var state = query["state"];

            if (!string.IsNullOrEmpty(error))
            {
                WriteUserFacingResponse(ctx, "Spotify authorization denied.",
                    "You can close this window and try again from Nova.");
                tcs.TrySetResult(false);
                return;
            }
            if (string.IsNullOrEmpty(code) || state != _expectedState)
            {
                WriteUserFacingResponse(ctx, "Spotify authorization failed.",
                    "State mismatch or no code returned. Close this window and try again.");
                tcs.TrySetResult(false);
                return;
            }

            // Exchange the code for tokens. Synchronous wait
            // here is fine — we're on the listener thread which
            // has nothing else to do until the request finishes.
            try
            {
                var token = ExchangeCodeForTokenAsync(code, _codeVerifier).GetAwaiter().GetResult();
                if (token == null)
                {
                    WriteUserFacingResponse(ctx, "Spotify token exchange failed.",
                        "Check the log for the API response and try again.");
                    tcs.TrySetResult(false);
                    return;
                }
                WriteUserFacingResponse(ctx, "Spotify connected.",
                    "You can close this window and return to Nova.");
                tcs.TrySetResult(true);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Spotify: code exchange");
                WriteUserFacingResponse(ctx, "Spotify token exchange crashed.",
                    ex.Message);
                tcs.TrySetResult(false);
            }
        }

        private async Task<TokenResponse?> ExchangeCodeForTokenAsync(string code, string codeVerifier)
        {
            using var form = new FormUrlEncodedContent(new[]
            {
                new KeyValuePair<string, string>("grant_type", "authorization_code"),
                new KeyValuePair<string, string>("code", code),
                new KeyValuePair<string, string>("redirect_uri", RedirectUri),
                new KeyValuePair<string, string>("client_id", _config.ClientId),
                new KeyValuePair<string, string>("code_verifier", codeVerifier),
            });
            using var resp = await _http.PostAsync(TokenEndpoint, form);
            var body = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
            {
                Logger.LogError($"Spotify: code exchange failed ({(int)resp.StatusCode}) — {body}");
                return null;
            }
            var token = JsonSerializer.Deserialize<TokenResponse>(body, JsonOpts);
            if (token?.AccessToken == null) return null;
            _tokens.Save(token.AccessToken, token.RefreshToken ?? _tokens.GetRefreshToken(), token.ExpiresIn);
            return token;
        }

        private string BuildAuthorizeUrl(string codeChallenge, string state)
        {
            var qb = new StringBuilder();
            qb.Append(AuthorizeEndpoint);
            qb.Append("?response_type=code");
            qb.Append("&client_id=").Append(Uri.EscapeDataString(_config.ClientId));
            qb.Append("&redirect_uri=").Append(Uri.EscapeDataString(RedirectUri));
            qb.Append("&code_challenge_method=S256");
            qb.Append("&code_challenge=").Append(Uri.EscapeDataString(codeChallenge));
            qb.Append("&state=").Append(Uri.EscapeDataString(state));
            qb.Append("&scope=").Append(Uri.EscapeDataString(_config.Scopes));
            return qb.ToString();
        }

        private static void OpenBrowser(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Logger.LogError($"Spotify: failed to launch browser — {ex.Message}");
            }
        }

        private static void WriteUserFacingResponse(HttpListenerContext ctx, string title, string body)
        {
            try
            {
                var html = $"<!doctype html><html><head><meta charset='utf-8'><title>{title}</title></head>" +
                           $"<body style='font-family:sans-serif;background:#111;color:#eee;padding:40px;'>" +
                           $"<h1>{title}</h1><p>{body}</p></body></html>";
                var bytes = Encoding.UTF8.GetBytes(html);
                ctx.Response.ContentType = "text/html; charset=utf-8";
                ctx.Response.ContentLength64 = bytes.Length;
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                ctx.Response.OutputStream.Close();
            }
            catch { /* best-effort */ }
        }

        // ---- PKCE helpers ----

        private static string GenerateCodeVerifier()
        {
            // Spotify requires 43–128 chars, [A-Z][a-z][0-9]-_
            var bytes = new byte[48];
            RandomNumberGenerator.Fill(bytes);
            return Base64UrlEncode(bytes);
        }

        private static string ComputeCodeChallenge(string codeVerifier)
        {
            using var sha = SHA256.Create();
            var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(codeVerifier));
            return Base64UrlEncode(hash);
        }

        private static string GenerateRandomUrlSafe(int byteLength)
        {
            var bytes = new byte[byteLength];
            RandomNumberGenerator.Fill(bytes);
            return Base64UrlEncode(bytes);
        }

        private static string Base64UrlEncode(byte[] bytes) =>
            Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private sealed class TokenResponse
        {
            [JsonPropertyName("access_token")]
            public string? AccessToken { get; set; }
            [JsonPropertyName("refresh_token")]
            public string? RefreshToken { get; set; }
            [JsonPropertyName("expires_in")]
            public int ExpiresIn { get; set; }
            [JsonPropertyName("token_type")]
            public string? TokenType { get; set; }
            [JsonPropertyName("scope")]
            public string? Scope { get; set; }
        }

        public void Dispose()
        {
            StopListener();
            _http.Dispose();
            _callbackLock.Dispose();
        }
    }
}
