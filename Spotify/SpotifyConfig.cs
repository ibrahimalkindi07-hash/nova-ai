using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nova.Utilities;

namespace Nova.Spotify
{
    /// <summary>
    /// Spotify Web API configuration. Self-persistent to
    /// <c>Data/spotify_settings.json</c> so the user only has
    /// to enter the Client ID once via the Settings dialog.
    ///
    /// No client secret is ever needed (PKCE flow). The
    /// RedirectPort must match a redirect URI registered on
    /// the Spotify developer dashboard for this Client ID —
    /// 8888 is the de-facto default for Spotify desktop apps.
    /// </summary>
    public sealed class SpotifyConfig
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        public string ClientId { get; set; } = string.Empty;
        public int RedirectPort { get; set; } = 8888;
        public string Scopes { get; set; } =
            "user-read-playback-state user-read-currently-playing user-modify-playback-state user-read-private";

        [JsonIgnore]
        public string FilePath { get; private set; } = string.Empty;

        public bool IsConfigured() => !string.IsNullOrWhiteSpace(ClientId);

        public string RedirectUri => $"http://localhost:{RedirectPort}/callback";

        public static SpotifyConfig LoadOrCreate(string dataFolder)
        {
            if (string.IsNullOrWhiteSpace(dataFolder))
            {
                throw new ArgumentException("Data folder path cannot be empty.", nameof(dataFolder));
            }
            if (!Directory.Exists(dataFolder))
            {
                Directory.CreateDirectory(dataFolder);
            }
            var filePath = Path.Combine(dataFolder, "spotify_settings.json");
            try
            {
                if (File.Exists(filePath))
                {
                    var json = File.ReadAllText(filePath);
                    var loaded = JsonSerializer.Deserialize<SpotifyConfig>(json, JsonOptions);
                    if (loaded != null)
                    {
                        loaded.FilePath = filePath;
                        return loaded;
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Spotify: loading settings");
            }
            return new SpotifyConfig { FilePath = filePath };
        }

        public void Save()
        {
            try
            {
                if (string.IsNullOrEmpty(FilePath)) return;
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
                Logger.LogInfo("Spotify: settings saved.");
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Spotify: saving settings");
            }
        }
    }
}
