using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Core.Agent;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent.Tools
{
    public sealed class SystemDiagnosticsTool : AgentToolBase
    {
        private readonly ISystemDiagnostics _diagnostics;

        public SystemDiagnosticsTool(ISystemDiagnostics diagnostics)
            : base("system_diagnostics", "Run system diagnostics: check disk space, find large files, analyze storage, get cleanup recommendations. Parameters: action (string: 'report', 'large_files', 'analyze_drive', 'cleanup'), drive (string, optional), min_size_mb (int, optional), include_downloads (bool, optional).", ToolCategory.SystemInfo, timeoutMs: 60_000)
        {
            _diagnostics = diagnostics;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var action = p.GetString("action")?.ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(action))
                return ToolResult.Failure("Missing 'action' parameter. Use: report, large_files, analyze_drive, cleanup");

            try
            {
                return action switch
                {
                    "report" => await ExecuteReportAsync(ct),
                    "large_files" => await ExecuteLargeFilesAsync(p, ct),
                    "analyze_drive" => await ExecuteAnalyzeDriveAsync(p, ct),
                    "cleanup" => await ExecuteCleanupAsync(p, ct),
                    _ => ToolResult.Failure($"Unknown action '{action}'. Use: report, large_files, analyze_drive, cleanup")
                };
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "system_diagnostics tool");
                return ToolResult.Failure($"Diagnostics failed: {ex.Message}");
            }
        }

        private async Task<ToolResult> ExecuteReportAsync(CancellationToken ct)
        {
            var report = await _diagnostics.GenerateReportAsync(ct);

            var lines = new List<string>
            {
                $"System Diagnostics Report - {report.GeneratedAt:yyyy-MM-dd HH:mm:ss}",
                $"Total System Size: {report.TotalSystemSize / (1024*1024*1024):0.0} GB",
                $"Total Free Space: {report.TotalFreeSpace / (1024*1024*1024):0.0} GB",
                "",
                "Drives:"
            };

            foreach (var drive in report.Drives)
            {
                lines.Add($"  {drive.DriveLetter} ({drive.Label}) - {drive.FreeBytes / (1024*1024*1024):0.0} GB free of {drive.TotalBytes / (1024*1024*1024):0.0} GB ({drive.UsedPercent:0}% used) {(drive.IsSystemDrive ? "[SYSTEM]" : "")}");
            }

            if (report.Issues.Count > 0)
            {
                lines.Add("");
                lines.Add("Issues:");
                lines.AddRange(report.Issues.Select(i => $"  - {i}"));
            }

            if (report.Recommendations.Count > 0)
            {
                lines.Add("");
                lines.Add("Recommendations:");
                lines.AddRange(report.Recommendations.Select(r => $"  - {r}"));
            }

            return ToolResult.Ok($"Diagnostics complete. {report.Issues.Count} issue(s) found.", string.Join("\n", lines));
        }

        private async Task<ToolResult> ExecuteLargeFilesAsync(ToolParameters p, CancellationToken ct)
        {
            var minSizeMB = p.GetInt("min_size_mb", 100);
            var minSizeBytes = minSizeMB * 1024L * 1024L;

            var files = await _diagnostics.FindLargeFilesAsync(minSizeBytes, 30, ct);

            if (files.Count == 0)
                return ToolResult.Ok($"No files larger than {minSizeMB} MB found.");

            var lines = files.Select(f => $"  {f.SizeBytes / (1024*1024):0} MB - {f.Path} ({f.Category}) - Last access: {f.LastAccessTime:yyyy-MM-dd}").ToList();

            return ToolResult.Ok($"Found {files.Count} large file(s) (> {minSizeMB} MB):", string.Join("\n", lines));
        }

        private async Task<ToolResult> ExecuteAnalyzeDriveAsync(ToolParameters p, CancellationToken ct)
        {
            var drive = p.GetString("drive", "C:");
            if (!drive.EndsWith(":")) drive += ":";

            var analysis = await _diagnostics.AnalyzeDriveAsync(drive, ct);

            if (analysis.TotalSize == 0)
                return ToolResult.Failure($"Drive {drive} not found or not ready.");

            var lines = new List<string>
            {
                $"Drive Analysis: {analysis.DriveLetter}",
                $"Total: {analysis.TotalSize / (1024*1024*1024):0.0} GB, Free: {analysis.FreeSpace / (1024*1024*1024):0.0} GB ({(double)analysis.FreeSpace / analysis.TotalSize * 100:0}% free)",
                "",
                "By Category:"
            };

            foreach (var kvp in analysis.CategorySizes.OrderByDescending(k => k.Value))
            {
                lines.Add($"  {kvp.Key}: {kvp.Value / (1024*1024*1024):0.00} GB");
            }

            if (analysis.TopFiles.Count > 0)
            {
                lines.Add("");
                lines.Add("Top Files:");
                lines.AddRange(analysis.TopFiles.Take(10).Select(f => $"  {f.SizeBytes / (1024*1024):0} MB - {f.Path}"));
            }

            if (analysis.CleanupCandidates.Count > 0)
            {
                lines.Add("");
                lines.Add("Cleanup Candidates:");
                lines.AddRange(analysis.CleanupCandidates.Select(c => $"  - {c}"));
            }

            return ToolResult.Ok($"Drive {drive} analyzed.", string.Join("\n", lines));
        }

        private async Task<ToolResult> ExecuteCleanupAsync(ToolParameters p, CancellationToken ct)
        {
            var includeDownloads = p.GetBool("include_downloads", false);

            var ok = await _diagnostics.CleanupTempFilesAsync(includeDownloads, ct);

            return ok
                ? ToolResult.Ok("Temp file cleanup completed.")
                : ToolResult.Ok("No temp files cleaned (already clean or access denied).");
        }
    }

    public sealed class DownloadManagerTool : AgentToolBase
    {
        private readonly IDownloadManager _downloadManager;

        public DownloadManagerTool(IDownloadManager downloadManager)
            : base("download_file", "Download a file from a URL to the configured download location. Parameters: url (string), destination (string, optional - directory), filename (string, optional), verify_hash (string, optional SHA256).", ToolCategory.SystemInfo, requiresConfirmation: true, timeoutMs: 300_000)
        {
            _downloadManager = downloadManager;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var url = p.GetString("url");
            if (string.IsNullOrWhiteSpace(url))
                return ToolResult.Failure("Missing 'url' parameter.");

            var destination = p.GetString("destination");
            var fileName = p.GetString("filename");
            var verifyHash = p.GetString("verify_hash");

            try
            {
                var progress = new Progress<double>(p =>
                {
                    if (p > 0.99 || p < 0.01) return;
                    if ((int)(p * 100) % 10 == 0)
                        Logger.LogInfo($"Download progress: {p * 100:0}%");
                });

                var path = await _downloadManager.DownloadAsync(url, destination, fileName, progress, ct);

                if (!string.IsNullOrWhiteSpace(verifyHash))
                {
                    var verified = await _downloadManager.VerifyDownloadAsync(path, verifyHash, ct);
                    if (!verified)
                    {
                        File.Delete(path);
                        return ToolResult.Failure($"Download completed but hash verification failed! File deleted.");
                    }
                }

                var info = new FileInfo(path);
                return ToolResult.Ok($"Downloaded to {path} ({info.Length / (1024*1024):0.0} MB)");
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "download_file tool");
                return ToolResult.Failure($"Download failed: {ex.Message}");
            }
        }
    }

    public sealed class StorageTool : AgentToolBase
    {
        private readonly ISystemDiagnostics _diagnostics;

        public StorageTool(ISystemDiagnostics diagnostics)
            : base("storage_info", "Get detailed storage information for all drives. Parameters: drive (string, optional - specific drive letter).", ToolCategory.SystemInfo, timeoutMs: 30_000)
        {
            _diagnostics = diagnostics;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var drive = p.GetString("drive");

            if (!string.IsNullOrWhiteSpace(drive))
            {
                var analysis = await _diagnostics.AnalyzeDriveAsync(drive, ct);
                if (analysis.TotalSize == 0)
                    return ToolResult.Failure($"Drive {drive} not found or not ready.");

                var lines = new List<string>
                {
                    $"Drive: {analysis.DriveLetter}",
                    $"Total: {analysis.TotalSize / (1024*1024*1024):0.0} GB",
                    $"Free: {analysis.FreeSpace / (1024*1024*1024):0.0} GB ({(double)analysis.FreeSpace / analysis.TotalSize * 100:0}% free)"
                };

                return ToolResult.Ok($"Storage info for {drive}", string.Join("\n", lines));
            }

            var report = await _diagnostics.GenerateReportAsync(ct);
            var summaryLines = new List<string> { "All Drives:" };

            foreach (var d in report.Drives)
            {
                summaryLines.Add($"  {d.DriveLetter} ({d.Label}): {d.FreeBytes / (1024*1024*1024):0.0} GB free of {d.TotalBytes / (1024*1024*1024):0.0} GB ({d.UsedPercent:0}%) {(d.IsSystemDrive ? "[SYSTEM]" : "")}");
            }

            return ToolResult.Ok($"{report.Drives.Count} drive(s) found.", string.Join("\n", summaryLines));
        }
    }
}