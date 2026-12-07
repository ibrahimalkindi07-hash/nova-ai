using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Nova.Spotify
{
    /// <summary>
    /// A snapshot of what's currently playing on one of the
    /// user's Spotify devices. Built from the
    /// <c>/me/player/currently-playing</c> response, the
    /// devices response, and (for the progress bar) a local
    /// timer that advances between polls so the bar moves
    /// smoothly instead of jumping every 3s.
    /// </summary>
    public sealed class SpotifyNowPlaying
    {
        public bool IsPlaying { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Artist { get; set; } = string.Empty;
        public string Album { get; set; } = string.Empty;
        public string AlbumArtUrl { get; set; } = string.Empty;
        public string DeviceName { get; set; } = string.Empty;
        public string DeviceId { get; set; } = string.Empty;
        public long DurationMs { get; set; }
        public long ProgressMs { get; set; }
        public string TrackUri { get; set; } = string.Empty;
        public DateTime FetchedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>A single Spotify Connect device.</summary>
    public sealed class SpotifyDevice
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty; // Computer, Smartphone, Speaker, etc.
        public bool IsActive { get; set; }
        public int VolumePercent { get; set; }
    }

    /// <summary>
    /// Connection status of the whole Spotify subsystem.
    /// Drives the Music panel's "Connect / Reconnect /
    /// Disconnect" affordance and the startup report entry.
    /// </summary>
    public enum SpotifyStatus
    {
        /// <summary>Client ID not set, or the file is malformed. User must configure.</summary>
        Unconfigured,
        /// <summary>Client ID set, no tokens yet. User must click "Connect".</summary>
        NotConnected,
        /// <summary>Tokens present, but the latest API call failed. Auto-recovers on the next poll.</summary>
        AuthError,
        /// <summary>Tokens valid, no device active. User must open Spotify desktop.</summary>
        NoActiveDevice,
        /// <summary>Connected, playing (or paused) on a real device.</summary>
        Active
    }
}
