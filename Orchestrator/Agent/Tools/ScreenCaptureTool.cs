using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core.Agent;
using Nova.Core.ScreenAwareness;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent.Tools
{
    /// <summary>
    /// Captures screenshots with support for multi-monitor, region, and active window capture.
    /// Returns the image as base64 PNG along with metadata for vision analysis.
    /// </summary>
    public sealed class ScreenCaptureTool : AgentToolBase
    {
        private readonly IScreenCaptureService _captureService;

        public ScreenCaptureTool(IScreenCaptureService captureService)
            : base(
                "screen_capture",
                "Capture a screenshot. Parameters: monitor (int, optional - monitor index), region (string, optional - 'x,y,width,height'), window (bool, optional - capture active window). Returns base64 PNG with metadata.",
                ToolCategory.SystemInfo,
                timeoutMs: 15_000)
        {
            _captureService = captureService ?? throw new ArgumentNullException(nameof(captureService));
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            try
            {
                var monitorIndex = p.GetInt("monitor", -1);
                var regionStr = p.GetString("region");
                var captureWindow = p.GetBool("window", false);

                ScreenCaptureResult result;

                if (captureWindow)
                {
                    result = await _captureService.CaptureActiveWindowAsync(ct);
                }
                else if (!string.IsNullOrWhiteSpace(regionStr))
                {
                    var parts = regionStr.Split(',', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length != 4 || !parts.All(p => int.TryParse(p.Trim(), out _)))
                    {
                        return ToolResult.Failure("Invalid region format. Use 'x,y,width,height'.");
                    }
                    var x = int.Parse(parts[0].Trim());
                    var y = int.Parse(parts[1].Trim());
                    var w = int.Parse(parts[2].Trim());
                    var h = int.Parse(parts[3].Trim());
                    var monitor = _captureService.GetMonitor(p.GetInt("monitor", 0)) ?? _captureService.GetPrimaryMonitor();
                    var region = new Rectangle(x, y, w, h);
                    result = await _captureService.CaptureRegionAsync(monitor, region, ct);
                }
                else if (monitorIndex >= 0)
                {
                    result = await _captureService.CaptureMonitorAsync(monitorIndex, ct);
                }
                else
                {
                    result = await _captureService.CapturePrimaryAsync(ct);
                }

                if (!result.Success)
                {
                    return ToolResult.Failure($"Screen capture failed: {result.ErrorMessage}");
                }

                var summary = $"Captured {result.Width}x{result.Height} from {result.Monitor.DeviceName}." +
                    (string.IsNullOrWhiteSpace(result.ActiveWindow.Title) ? string.Empty : $" Active window: \"{result.ActiveWindow.Title}\".") +
                    $" PNG {result.ImageBytes.Length} bytes.";

                var details = $"base64_png={result.Base64Png}; width={result.Width}; height={result.Height}; monitor={result.Monitor.DeviceName}; foreground={result.ActiveWindow.Title}";

                return ToolResult.Ok(summary, details);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "screen_capture tool");
                return ToolResult.Failure($"Screen capture failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Returns the primary screen's (width, height) in pixels.
        /// Uses <c>GetSystemMetrics</c> for SM_CXSCREEN / SM_CYSCREEN
        /// — these are the most reliable way to get the actual
        /// monitor dimensions on Windows without depending on a
        /// WPF/WinForms <c>Screen</c> abstraction.
        /// </summary>
        private static (int Width, int Height) GetPrimaryScreenSize()
        {
            return (GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN));
        }

        private static string GetForegroundWindowTitle()
        {
            try
            {
                var hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return string.Empty;
                var length = GetWindowTextLength(hwnd);
                if (length == 0) return string.Empty;
                var sb = new StringBuilder(length + 1);
                GetWindowText(hwnd, sb, sb.Capacity);
                return sb.ToString();
            }
            catch
            {
                return string.Empty;
            }
        }

        private const int SM_CXSCREEN = 0;
        private const int SM_CYSCREEN = 1;
        private const int SRCCOPY = 0x00CC0020;

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateDC(string lpszDriver, string? lpszDevice, string? lpszOutput, IntPtr lpInitData);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(IntPtr hdcDest, int xDest, int yDest, int width, int height, IntPtr hdcSrc, int xSrc, int ySrc, int rop);
    }
}
