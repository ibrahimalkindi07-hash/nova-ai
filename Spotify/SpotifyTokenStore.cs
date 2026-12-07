using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nova.Utilities;

namespace Nova.Spotify
{
    /// <summary>
    /// Persists Spotify OAuth tokens to
    /// <c>Data/spotify_tokens.json</c> so the user only has to
    /// authorize Nova once. The file holds the access token,
    /// the refresh token, and the absolute UTC expiry time
    /// (computed from the API's <c>expires_in</c> field on
    /// every token response, with a small safety margin).
    ///
    /// Reads on construction; writes happen on every
    /// successful token exchange / refresh via
    /// <see cref="Save"/>. <see cref="Clear"/> wipes the file
    /// (and is the way the "Disconnect" button on the Music
    /// panel revokes Nova's local session).
    /// </summary>
    public sealed class SpotifyTokenStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private readonly object _lock = new();
        private readonly string _filePath;
        private SpotifyTokenData _data = new();

        public SpotifyTokenStore(string dataFolder)
        {
            if (string.IsNullOrWhiteSpace(dataFolder))
            {
                throw new ArgumentException("Data folder path cannot be empty.", nameof(dataFolder));
            }
            if (!Directory.Exists(dataFolder))
            {
                Directory.CreateDirectory(dataFolder);
            }
            _filePath = Path.Combine(dataFolder, "spotify_tokens.json");
            Load();
        }

        public string FilePath => _filePath;

        /// <summary>True when both an access and refresh token are present (regardless of expiry).</summary>
        public bool HasRefreshToken => !string.IsNullOrEmpty(_data.RefreshToken);

        /// <summary>True when the access token exists and isn't within 30s of expiry.</summary>
        public bool AccessTokenIsFresh()
        {
            if (string.IsNullOrEmpty(_data.AccessToken)) return false;
            return DateTime.UtcNow < _data.ExpiresAtUtc.AddSeconds(-30);
        }

        public string GetAccessToken() => _data.AccessToken ?? string.Empty;
        public string GetRefreshToken() => _data.RefreshToken ?? string.Empty;

        public void Save(string accessToken, string refreshToken, int expiresInSeconds)
        {
            lock (_lock)
            {
                _data.AccessToken = accessToken;
                _data.RefreshToken = refreshToken;
                _data.ExpiresAtUtc = DateTime.UtcNow.AddSeconds(expiresInSeconds);
                Persist();
            }
            Logger.LogInfo("Spotify: tokens saved.");
        }

        /// <summary>Save only an access-token update (refresh-token response doesn't include a new refresh token).</summary>
        public void SaveAccessToken(string accessToken, int expiresInSeconds)
        {
            lock (_lock)
            {
                _data.AccessToken = accessToken;
                _data.ExpiresAtUtc = DateTime.UtcNow.AddSeconds(expiresInSeconds);
                Persist();
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                _data = new SpotifyTokenData();
                try
                {
                    if (File.Exists(_filePath)) File.Delete(_filePath);
                }
                catch (Exception ex)
                {
                    Logger.LogWarning($"Spotify: could not delete token file — {ex.Message}");
                }
            }
            Logger.LogInfo("Spotify: tokens cleared.");
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_filePath)) return;
                var json = File.ReadAllText(_filePath);
                var loaded = JsonSerializer.Deserialize<SpotifyTokenData>(json, JsonOptions);
                if (loaded != null) _data = loaded;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Spotify: loading tokens");
                _data = new SpotifyTokenData();
            }
        }

        private void Persist()
        {
            try
            {
                File.WriteAllText(_filePath, JsonSerializer.Serialize(_data, JsonOptions));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Spotify: saving tokens");
            }
        }

        private sealed class SpotifyTokenData
        {
            public string? AccessToken { get; set; }
            public string? RefreshToken { get; set; }
            public DateTime ExpiresAtUtc { get; set; }
        }
    }
}
