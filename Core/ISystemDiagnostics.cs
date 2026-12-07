using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Nova.Core
{
    public sealed class StorageInfo
    {
        public string DriveLetter { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public long TotalBytes { get; set; }
        public long FreeBytes { get; set; }
        public long UsedBytes => TotalBytes - FreeBytes;
        public double UsedPercent => TotalBytes > 0 ? (double)UsedBytes / TotalBytes * 100 : 0;
        public System.IO.DriveType DriveType { get; set; }
        public bool IsReady { get; set; }
        public bool IsSystemDrive { get; set; }
    }

    public sealed class LargeFileEntry
    {
        public string Path { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public long SizeBytes { get; set; }
        public DateTime LastAccessTime { get; set; }
        public FileCategory Category { get; set; }
    }

    public enum FileCategory
    {
        Unknown,
        System,
        Application,
        Personal,
        Temporary,
        Cache,
        Downloads,
        Media,
        Documents
    }

    public sealed class SystemDiagnosticsReport
    {
        public DateTime GeneratedAt { get; set; } = DateTime.Now;
        public List<StorageInfo> Drives { get; set; } = new();
        public List<LargeFileEntry> LargestFiles { get; set; } = new();
        public List<string> Issues { get; set; } = new();
        public List<string> Recommendations { get; set; } = new();
        public long TotalSystemSize { get; set; }
        public long TotalFreeSpace { get; set; }
    }

    public interface ISystemDiagnostics
    {
        Task<SystemDiagnosticsReport> GenerateReportAsync(CancellationToken ct = default);
        Task<List<LargeFileEntry>> FindLargeFilesAsync(long minSizeBytes = 100_000_000, int maxResults = 50, CancellationToken ct = default);
        Task<bool> CleanupTempFilesAsync(bool includeDownloads = false, CancellationToken ct = default);
        Task<StorageAnalysis> AnalyzeDriveAsync(string driveLetter, CancellationToken ct = default);
    }

    public sealed class StorageAnalysis
    {
        public string DriveLetter { get; set; } = string.Empty;
        public long TotalSize { get; set; }
        public long FreeSpace { get; set; }
        public Dictionary<FileCategory, long> CategorySizes { get; set; } = new();
        public List<LargeFileEntry> TopFiles { get; set; } = new();
        public List<string> CleanupCandidates { get; set; } = new();
    }

    public interface IDownloadManager
    {
        string DefaultDownloadPath { get; set; }
        Task<string> DownloadAsync(string url, string? destinationPath = null, string? fileName = null, IProgress<double>? progress = null, CancellationToken ct = default);
        Task<bool> VerifyDownloadAsync(string filePath, string? expectedHash = null, CancellationToken ct = default);
        Task<List<string>> GetRecentDownloadsAsync(int count = 20, CancellationToken ct = default);
    }
}