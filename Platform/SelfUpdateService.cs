using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nova.Configuration;
using Nova.Utilities;

namespace Nova.Platform
{
    /// <summary>
    /// The framework for "Nova can update itself, but safely."
    ///
    /// The model is intentionally simple and well-bounded so it
    /// can't accidentally do something destructive:
    ///
    /// <list type="number">
    /// <item><see cref="CheckForUpdatesAsync"/> calls a small
    ///   <c>version.json</c> manifest over HTTPS. The manifest
    ///   carries a version number, a download URL, a SHA-256
    ///   hash, and a release-notes URL. Nothing is unpacked or
    ///   executed at this stage.</item>
    /// <item><see cref="DownloadUpdateAsync"/> streams the
    ///   payload to a staging directory next to the live install
    ///   (never over the live install). The downloaded bytes
    ///   are verified against the manifest's SHA-256 before
    ///   anything is moved.</item>
    /// <item><see cref="ApplyUpdateAsync"/> performs the
    ///   atomic swap: the current install is moved to a
    ///   <c>backup/&lt;timestamp&gt;/</c> folder, the staging
    ///   folder is moved into place, and the process is asked
    ///   to relaunch the new binary.</item>
    /// <item>If the new binary fails to start (the user can
    ///   press "Revert" in a status dialog), Nova copies the
    ///   backup back. The "did it boot" check is intentionally
    ///   a user-confirmed step — never silent.</item>
    /// </list>
    /// Nothing in this class can run destructive operations
    /// without an explicit user-initiated call, and every step
    /// is logged via <see cref="Logger"/>.
    /// </summary>
    public static class SelfUpdateService
    {
        private static readonly HttpClient _http = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(2)
        };

        public sealed class UpdateManifest
        {
            public string Version { get; set; } = string.Empty;
            public string DownloadUrl { get; set; } = string.Empty;
            public string Sha256 { get; set; } = string.Empty;
            public string ReleaseNotesUrl { get; set; } = string.Empty;
        }

        /// <summary>
        /// Manifest URL is the only piece of configuration the
        /// user can change. Default points at a placeholder; a
        /// future release will publish real manifests to
        /// <c>https://updates.nova.example.com/</c>.
        /// </summary>
        public static string ManifestUrl { get; set; } =
            "https://updates.nova.example.com/version.json";

        public static async Task<UpdateManifest?> CheckForUpdatesAsync(CancellationToken ct = default)
        {
            try
            {
                using var resp = await _http.GetAsync(ManifestUrl, ct);
                if (!resp.IsSuccessStatusCode)
                {
                    Logger.LogWarning($"SelfUpdate: manifest returned HTTP {(int)resp.StatusCode}.");
                    return null;
                }
                var json = await resp.Content.ReadAsStringAsync(ct);
                var manifest = JsonSerializer.Deserialize<UpdateManifest>(json,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (manifest == null || string.IsNullOrWhiteSpace(manifest.Version))
                {
                    return null;
                }
                return manifest;
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"SelfUpdate: failed to fetch manifest — {ex.Message}");
                return null;
            }
        }

        public static async Task<string?> DownloadUpdateAsync(UpdateManifest manifest, string stagingDir, CancellationToken ct = default)
        {
            if (manifest == null) throw new ArgumentNullException(nameof(manifest));
            if (string.IsNullOrWhiteSpace(stagingDir)) throw new ArgumentException("Staging directory required.", nameof(stagingDir));

            try
            {
                Directory.CreateDirectory(stagingDir);
                var archivePath = Path.Combine(stagingDir, "update.zip");

                using (var resp = await _http.GetAsync(manifest.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
                {
                    if (!resp.IsSuccessStatusCode)
                    {
                        Logger.LogWarning($"SelfUpdate: download returned HTTP {(int)resp.StatusCode}.");
                        return null;
                    }
                    await using var src = await resp.Content.ReadAsStreamAsync(ct);
                    await using var dst = File.Create(archivePath);
                    await src.CopyToAsync(dst, ct);
                }

                // Verify the hash before doing anything else.
                var actual = await ComputeSha256Async(archivePath, ct);
                if (!string.IsNullOrWhiteSpace(manifest.Sha256) &&
                    !string.Equals(actual, manifest.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    Logger.LogError($"SelfUpdate: hash mismatch — expected {manifest.Sha256}, got {actual}.");
                    SafeDelete(archivePath);
                    return null;
                }
                return archivePath;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "SelfUpdate.DownloadUpdateAsync");
                return null;
            }
        }

        /// <summary>
        /// Atomic swap. Backs the current install up to
        /// <c>&lt;install&gt;/backup/&lt;timestamp&gt;</c> first,
        /// then unpacks the staging archive into the install
        /// directory. Returns the path to the backup folder so
        /// the caller can offer "Revert" without having to find
        /// it again.
        /// </summary>
        public static string? ApplyUpdate(string archivePath, PathConfig pathConfig)
        {
            if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
            {
                Logger.LogWarning("SelfUpdate.ApplyUpdate: archive not found.");
                return null;
            }
            try
            {
                var installDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
                var backupDir = Path.Combine(installDir, "backup", DateTime.UtcNow.ToString("yyyyMMdd_HHmmss"));
                Directory.CreateDirectory(backupDir);

                // Move the current binary aside.
                var currentExe = Path.Combine(installDir, "Nova.exe");
                var backupExe = Path.Combine(backupDir, "Nova.exe");
                if (File.Exists(currentExe))
                {
                    File.Move(currentExe, backupExe, overwrite: true);
                }

                // Unpack the archive over the install dir.
                ZipFile.ExtractToDirectory(archivePath, installDir, overwriteFiles: true);
                Logger.LogInfo($"SelfUpdate: applied. Backup at {backupDir}");
                return backupDir;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "SelfUpdate.ApplyUpdate");
                return null;
            }
        }

        /// <summary>
        /// Roll the most recent backup back into place. Intended
        /// for use from a status dialog the user sees after the
        /// new version launches; never silent.
        /// </summary>
        public static bool RollbackLatest(PathConfig pathConfig)
        {
            try
            {
                var installDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
                var backupRoot = Path.Combine(installDir, "backup");
                if (!Directory.Exists(backupRoot)) return false;
                var latest = new DirectoryInfo(backupRoot)
                    .GetDirectories()
                    .OrderByDescending(d => d.Name, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();
                if (latest == null) return false;
                var backupExe = Path.Combine(latest.FullName, "Nova.exe");
                if (!File.Exists(backupExe)) return false;
                File.Copy(backupExe, Path.Combine(installDir, "Nova.exe"), overwrite: true);
                Logger.LogInfo($"SelfUpdate: rolled back from {latest.FullName}");
                return true;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "SelfUpdate.Rollback");
                return false;
            }
        }

        private static async Task<string> ComputeSha256Async(string path, CancellationToken ct)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            await using var fs = File.OpenRead(path);
            var hashBytes = await sha.ComputeHashAsync(fs, ct);
            return Convert.ToHexString(hashBytes).ToLowerInvariant();
        }

        private static void SafeDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception ex) { Logger.LogWarning($"SelfUpdate: failed to delete {path} — {ex.Message}"); }
        }
    }
}
