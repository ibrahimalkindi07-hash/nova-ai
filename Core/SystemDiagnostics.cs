using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.AccessControl;
using System.Threading;
using System.Threading.Tasks;
using Nova.Utilities;

namespace Nova.Core
{
    public sealed class SystemDiagnostics : ISystemDiagnostics
    {
        public async Task<SystemDiagnosticsReport> GenerateReportAsync(CancellationToken ct = default)
        {
            var report = new SystemDiagnosticsReport();

            try
            {
                report.Drives = GetDriveInfo();
                report.TotalSystemSize = report.Drives.Where(d => d.IsReady).Sum(d => d.TotalBytes);
                report.TotalFreeSpace = report.Drives.Where(d => d.IsReady).Sum(d => d.FreeBytes);
                report.LargestFiles = await FindLargeFilesAsync(100_000_000, 20, ct);
                AnalyzeIssues(report);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "SystemDiagnostics.GenerateReportAsync");
                report.Issues.Add($"Failed to generate full report: {ex.Message}");
            }

            return report;
        }

        public async Task<List<LargeFileEntry>> FindLargeFilesAsync(long minSizeBytes = 100_000_000, int maxResults = 50, CancellationToken ct = default)
        {
            return await Task.Run(() =>
            {
                var results = new List<LargeFileEntry>();
                var drives = DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed).ToList();

                foreach (var drive in drives)
                {
                    try
                    {
                        var files = EnumerateLargeFiles(drive.RootDirectory.FullName, minSizeBytes, ct);
                        results.AddRange(files);
                    }
                    catch (UnauthorizedAccessException) { }
                    catch (Exception ex)
                    {
                        Logger.LogWarning($"FindLargeFilesAsync error on {drive.Name}: {ex.Message}");
                    }
                }

                return results
                    .OrderByDescending(f => f.SizeBytes)
                    .Take(maxResults)
                    .ToList();
            }, ct);
        }

        public async Task<bool> CleanupTempFilesAsync(bool includeDownloads = false, CancellationToken ct = default)
        {
            try
            {
                var cleaned = 0L;
                var tempPaths = new[]
                {
                    Path.GetTempPath(),
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + @"\Temp",
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows) + @"\Temp"
                };

                if (includeDownloads)
                {
                    tempPaths = tempPaths.Concat(new[] { GetDownloadsPath() }).ToArray();
                }

                foreach (var path in tempPaths)
                {
                    if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) continue;

                    try
                    {
                        foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                        {
                            ct.ThrowIfCancellationRequested();
                            try
                            {
                                var fi = new FileInfo(file);
                                if ((DateTime.Now - fi.LastAccessTime).TotalDays > 7)
                                {
                                    fi.Delete();
                                    cleaned += fi.Length;
                                }
                            }
                            catch { }
                        }
                    }
                    catch { }
                }

                Logger.LogInfo($"Cleaned up {cleaned / (1024.0 * 1024.0):0.0} MB of temp files");
                return cleaned > 0;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "SystemDiagnostics.CleanupTempFilesAsync");
                return false;
            }
        }

        public async Task<StorageAnalysis> AnalyzeDriveAsync(string driveLetter, CancellationToken ct = default)
        {
            return await Task.Run(() =>
            {
                var drive = DriveInfo.GetDrives().FirstOrDefault(d => d.Name.StartsWith(driveLetter, StringComparison.OrdinalIgnoreCase));
                if (drive == null || !drive.IsReady)
                    return new StorageAnalysis { DriveLetter = driveLetter.ToUpperInvariant() };

                var analysis = new StorageAnalysis
                {
                    DriveLetter = drive.Name,
                    TotalSize = drive.TotalSize,
                    FreeSpace = drive.AvailableFreeSpace
                };

                var categorySizes = new Dictionary<FileCategory, long>();
                var topFiles = new List<LargeFileEntry>();

                try
                {
                    var files = EnumerateLargeFiles(drive.RootDirectory.FullName, 10_000_000, ct).Take(1000).ToList();
                    topFiles = files.OrderByDescending(f => f.SizeBytes).Take(50).ToList();

                    foreach (var file in files)
                    {
                        categorySizes[file.Category] = categorySizes.GetValueOrDefault(file.Category, 0) + file.SizeBytes;
                    }
                }
                catch { }

                analysis.CategorySizes = categorySizes;
                analysis.TopFiles = topFiles;
                analysis.CleanupCandidates = IdentifyCleanupCandidates(topFiles);

                return analysis;
            }, ct);
        }

        private static List<StorageInfo> GetDriveInfo()
        {
            return DriveInfo.GetDrives()
                .Where(d => d.IsReady)
                .Select(d => new StorageInfo
                {
                    DriveLetter = d.Name,
                    Label = d.VolumeLabel,
                    TotalBytes = d.TotalSize,
                    FreeBytes = d.AvailableFreeSpace,
                    DriveType = d.DriveType,
                    IsReady = true,
                    IsSystemDrive = d.Name.Equals(Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase)
                })
                .ToList();
        }

        private static IEnumerable<LargeFileEntry> EnumerateLargeFiles(string rootPath, long minSize, CancellationToken ct)
        {
            var results = new List<LargeFileEntry>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var queue = new Queue<string>();
            queue.Enqueue(rootPath);

            while (queue.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                var current = queue.Dequeue();

                if (!visited.Add(current)) continue;

                try
                {
                    foreach (var file in Directory.EnumerateFiles(current))
                    {
                        ct.ThrowIfCancellationRequested();
                        try
                        {
                            var fi = new FileInfo(file);
                            if (fi.Length >= minSize)
                            {
                                results.Add(new LargeFileEntry
                                {
                                    Path = file,
                                    Name = fi.Name,
                                    SizeBytes = fi.Length,
                                    LastAccessTime = fi.LastAccessTime,
                                    Category = CategorizeFile(file)
                                });
                            }
                        }
                        catch { }
                    }

                    foreach (var dir in Directory.EnumerateDirectories(current))
                    {
                        ct.ThrowIfCancellationRequested();
                        try
                        {
                            var di = new DirectoryInfo(dir);
                            if ((di.Attributes & (FileAttributes.System | FileAttributes.Hidden | FileAttributes.ReparsePoint)) == 0)
                                queue.Enqueue(dir);
                        }
                        catch { }
                    }
                }
                catch (UnauthorizedAccessException) { }
                catch (Exception ex)
                {
                    Logger.LogWarning($"EnumerateLargeFiles error in {current}: {ex.Message}");
                }
            }

            return results;
        }

        private static FileCategory CategorizeFile(string path)
        {
            var lower = path.ToLowerInvariant();

            if (lower.Contains(@"\windows\") || lower.Contains(@"\program files\") || lower.Contains(@"\programdata\"))
                return FileCategory.System;
            if (lower.Contains(@"\appdata\local\") || lower.Contains(@"\appdata\roaming\"))
                return FileCategory.Application;
            if (lower.Contains(@"\users\") && (lower.Contains(@"\documents\") || lower.Contains(@"\pictures\") || lower.Contains(@"\videos\") || lower.Contains(@"\music\")))
                return FileCategory.Personal;
            if (lower.Contains(@"\downloads\"))
                return FileCategory.Downloads;
            if (lower.Contains(@"\temp\") || lower.Contains(@"\tmp\") || lower.Contains(@"\cache\"))
                return FileCategory.Temporary;
            if (lower.EndsWith(".mp4") || lower.EndsWith(".mkv") || lower.EndsWith(".avi") || lower.EndsWith(".mp3") || lower.EndsWith(".flac"))
                return FileCategory.Media;

            return FileCategory.Unknown;
        }

        private static List<string> IdentifyCleanupCandidates(List<LargeFileEntry> files)
        {
            var candidates = new List<string>();

            foreach (var file in files)
            {
                var daysSinceAccess = (DateTime.Now - file.LastAccessTime).TotalDays;

                if (file.Category == FileCategory.Temporary && daysSinceAccess > 7)
                    candidates.Add($"{file.Path} ({file.SizeBytes / (1024*1024)} MB, temp, not accessed {daysSinceAccess:0} days)");
                else if (file.Category == FileCategory.Downloads && daysSinceAccess > 30)
                    candidates.Add($"{file.Path} ({file.SizeBytes / (1024*1024)} MB, download, not accessed {daysSinceAccess:0} days)");
                else if (file.Category == FileCategory.Cache && daysSinceAccess > 14)
                    candidates.Add($"{file.Path} ({file.SizeBytes / (1024*1024)} MB, cache, not accessed {daysSinceAccess:0} days)");
            }

            return candidates.Take(20).ToList();
        }

        private void AnalyzeIssues(SystemDiagnosticsReport report)
        {
            foreach (var drive in report.Drives.Where(d => d.IsReady))
            {
                if (drive.UsedPercent > 90)
                {
                    report.Issues.Add($"CRITICAL: Drive {drive.DriveLetter} is {drive.UsedPercent:0}% full ({drive.FreeBytes / (1024*1024*1024):0.0} GB free)");
                    report.Recommendations.Add($"Immediate cleanup needed on {drive.DriveLetter}. Run 'cleanup temp files' or review large files.");
                }
                else if (drive.UsedPercent > 80)
                {
                    report.Issues.Add($"WARNING: Drive {drive.DriveLetter} is {drive.UsedPercent:0}% full ({drive.FreeBytes / (1024*1024*1024):0.0} GB free)");
                    report.Recommendations.Add($"Consider cleaning up {drive.DriveLetter}. Review downloads, temp files, and old backups.");
                }
            }

            if (report.LargestFiles.Count > 0)
            {
                var topFile = report.LargestFiles[0];
                if (topFile.SizeBytes > 5_000_000_000)
                {
                    report.Recommendations.Add($"Large file detected: {topFile.Name} ({topFile.SizeBytes / (1024*1024*1024):0.0} GB) at {topFile.Path}. Verify if still needed.");
                }
            }

            if (report.Issues.Count == 0)
            {
                report.Recommendations.Add("System storage looks healthy. No immediate action required.");
            }
        }

        private static string GetDownloadsPath()
        {
            var downloadsGuid = new Guid("{374DE290-123F-4565-9164-39C4925E467B}");
            try
            {
                return GetKnownFolderPath(downloadsGuid);
            }
            catch
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            }
        }

        private static string GetKnownFolderPath(Guid folderId)
        {
            var shell = Type.GetTypeFromProgID("Shell.Application");
            if (shell == null) throw new PlatformNotSupportedException();
            var shellInstance = Activator.CreateInstance(shell);
            var namespaceMethod = shell.GetMethod("NameSpace");
            var folder = namespaceMethod?.Invoke(shellInstance, new object[] { folderId.ToString("B") });
            if (folder == null) throw new DirectoryNotFoundException();
            var self = folder.GetType().GetProperty("Self")?.GetValue(folder);
            return self?.GetType().GetProperty("Path")?.GetValue(self)?.ToString() ?? throw new DirectoryNotFoundException();
        }
    }

    public sealed class DownloadManager : IDownloadManager
    {
        private static readonly HttpClient _httpClient = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate
        })
        {
            Timeout = TimeSpan.FromMinutes(30)
        };

        public string DefaultDownloadPath { get; set; } = GetDefaultDownloadsPath();

        public async Task<string> DownloadAsync(string url, string? destinationPath = null, string? fileName = null, IProgress<double>? progress = null, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(url))
                throw new ArgumentException("URL cannot be empty", nameof(url));

            var destDir = destinationPath ?? DefaultDownloadPath;
            if (!Directory.Exists(destDir))
                Directory.CreateDirectory(destDir);

            var finalFileName = fileName ?? ExtractFileNameFromUrl(url);
            var destPath = Path.Combine(destDir, finalFileName);

            int attempt = 0;
            const int maxAttempts = 3;

            while (attempt < maxAttempts)
            {
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, url);
                    request.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Nova/1.0");

                    using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
                    response.EnsureSuccessStatusCode();

                    var totalBytes = response.Content.Headers.ContentLength ?? -1L;
                    var downloadedBytes = 0L;

                    using var contentStream = await response.Content.ReadAsStreamAsync(ct);
                    using var fileStream = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true);

                    var buffer = new byte[8192];
                    int bytesRead;
                    while ((bytesRead = await contentStream.ReadAsync(buffer, ct)) > 0)
                    {
                        await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                        downloadedBytes += bytesRead;

                        if (totalBytes > 0 && progress != null)
                        {
                            progress.Report((double)downloadedBytes / totalBytes);
                        }
                    }

                    return destPath;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex) when (attempt < maxAttempts - 1)
                {
                    attempt++;
                    Logger.LogWarning($"Download attempt {attempt} failed for {url}: {ex.Message}. Retrying...");
                    await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), ct);
                }
            }

            throw new InvalidOperationException($"Failed to download {url} after {maxAttempts} attempts");
        }

        public async Task<bool> VerifyDownloadAsync(string filePath, string? expectedHash = null, CancellationToken ct = default)
        {
            if (!File.Exists(filePath)) return false;

            if (!string.IsNullOrWhiteSpace(expectedHash))
            {
                using var sha256 = System.Security.Cryptography.SHA256.Create();
                using var stream = File.OpenRead(filePath);
                var hash = await sha256.ComputeHashAsync(stream, ct);
                var actualHash = Convert.ToHexString(hash).ToLowerInvariant();
                return actualHash.Equals(expectedHash.ToLowerInvariant());
            }

            return new FileInfo(filePath).Length > 0;
        }

        public async Task<List<string>> GetRecentDownloadsAsync(int count = 20, CancellationToken ct = default)
        {
            return await Task.Run(() =>
            {
                var downloadsPath = DefaultDownloadPath;
                if (!Directory.Exists(downloadsPath)) return new List<string>();

                try
                {
                    return Directory.EnumerateFiles(downloadsPath)
                        .Select(f => new FileInfo(f))
                        .OrderByDescending(f => f.LastWriteTime)
                        .Take(count)
                        .Select(f => f.FullName)
                        .ToList();
                }
                catch
                {
                    return new List<string>();
                }
            }, ct);
        }

        private static string GetDefaultDownloadsPath()
        {
            var downloadsGuid = new Guid("{374DE290-123F-4565-9164-39C4925E467B}");
            try
            {
                return GetKnownFolderPath(downloadsGuid);
            }
            catch
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            }
        }

        private static string GetKnownFolderPath(Guid folderId)
        {
            var shell = Type.GetTypeFromProgID("Shell.Application");
            if (shell == null) throw new PlatformNotSupportedException();
            var shellInstance = Activator.CreateInstance(shell);
            var namespaceMethod = shell.GetMethod("NameSpace");
            var folder = namespaceMethod?.Invoke(shellInstance, new object[] { folderId.ToString("B") });
            if (folder == null) throw new DirectoryNotFoundException();
            var self = folder.GetType().GetProperty("Self")?.GetValue(folder);
            return self?.GetType().GetProperty("Path")?.GetValue(self)?.ToString() ?? throw new DirectoryNotFoundException();
        }

        private static string ExtractFileNameFromUrl(string url)
        {
            try
            {
                var uri = new Uri(url);
                var name = Path.GetFileName(uri.LocalPath);
                if (string.IsNullOrWhiteSpace(name) || name.Contains("?"))
                    name = $"download_{DateTime.Now:yyyyMMdd_HHmmss}";
                return name;
            }
            catch
            {
                return $"download_{DateTime.Now:yyyyMMdd_HHmmss}";
            }
        }
    }
}