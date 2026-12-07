using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nova.Utilities;

namespace Nova.Core.ScreenAwareness
{
    public sealed class ScreenCaptureService : IScreenCaptureService, IDisposable
    {
        private readonly List<ActiveWindowInfo> _windows = new List<ActiveWindowInfo>();
        private bool _disposed = false;

        public ScreenCaptureService()
        {
        }

        public IReadOnlyList<MonitorInfo> GetMonitors()
        {
            return new List<MonitorInfo>
            {
                new MonitorInfo
                {
                    DeviceName = "DISPLAY",
                    DeviceId = "DISPLAY",
                    Bounds = new Rectangle(0, 0, GetSystemMetrics(0), GetSystemMetrics(1)),
                    WorkingArea = new Rectangle(0, 0, GetSystemMetrics(0), GetSystemMetrics(1)),
                    IsPrimary = true,
                    DpiScale = 1.0f
                }
            }.AsReadOnly();
        }

        public MonitorInfo GetPrimaryMonitor()
        {
            return new MonitorInfo
            {
                DeviceName = "DISPLAY",
                DeviceId = "DISPLAY",
                Bounds = new Rectangle(0, 0, GetSystemMetrics(0), GetSystemMetrics(1)),
                WorkingArea = new Rectangle(0, 0, GetSystemMetrics(0), GetSystemMetrics(1)),
                IsPrimary = true,
                DpiScale = 1.0f
            };
        }

        public MonitorInfo? GetMonitor(int index)
        {
            if (index == 0)
                return GetPrimaryMonitor();
            return null;
        }

        public async Task<ScreenCaptureResult> CapturePrimaryAsync(CancellationToken ct = default)
        {
            var primary = GetPrimaryMonitor();
            return await CaptureMonitorAsync(primary, ct);
        }

        public async Task<ScreenCaptureResult> CaptureMonitorAsync(int monitorIndex, CancellationToken ct = default)
        {
            if (monitorIndex != 0)
                return CreateFailureResult("Only primary monitor supported");
            return await CaptureMonitorAsync(GetPrimaryMonitor(), ct);
        }

        public async Task<ScreenCaptureResult> CaptureMonitorAsync(MonitorInfo monitor, CancellationToken ct = default)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                ct.ThrowIfCancellationRequested();

                if (monitor.Bounds.Width <= 0 || monitor.Bounds.Height <= 0)
                {
                    return CreateFailureResult($"Invalid monitor bounds: {monitor.Bounds}");
                }

                using var bitmap = new Bitmap(monitor.Bounds.Width, monitor.Bounds.Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bitmap))
                {
                    var hdcDest = g.GetHdc();
                    try
                    {
                        var hdcSrc = CreateDC("DISPLAY", null, null, IntPtr.Zero);
                        if (hdcSrc == IntPtr.Zero)
                        {
                            return CreateFailureResult($"Could not acquire device context for monitor {monitor.DeviceName}");
                        }
                        try
                        {
                            BitBlt(hdcDest, 0, 0, monitor.Bounds.Width, monitor.Bounds.Height, hdcSrc, 0, 0, SRCCOPY);
                        }
                        finally
                        {
                            DeleteDC(hdcSrc);
                        }
                    }
                    finally
                    {
                        g.ReleaseHdc(hdcDest);
                    }
                }

                var activeWindow = GetActiveWindow();

                using var ms = new MemoryStream();
                bitmap.Save(ms, ImageFormat.Png);
                var pngBytes = ms.ToArray();
                var base64 = Convert.ToBase64String(pngBytes);

                sw.Stop();

                return new ScreenCaptureResult
                {
                    ImageBytes = pngBytes,
                    Base64Png = base64,
                    Width = monitor.Bounds.Width,
                    Height = monitor.Bounds.Height,
                    Monitor = monitor,
                    ActiveWindow = activeWindow,
                    CapturedAtUtc = DateTime.UtcNow,
                    CaptureDuration = sw.Elapsed,
                    Success = true
                };
            }
            catch (Exception ex)
            {
                sw.Stop();
                ErrorHandler.Handle(ex, "ScreenCaptureService.CaptureMonitorAsync");
                return CreateFailureResult(ex.Message, sw.Elapsed);
            }
        }

        public async Task<ScreenCaptureResult> CaptureRegionAsync(MonitorInfo monitor, Rectangle region, CancellationToken ct = default)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                ct.ThrowIfCancellationRequested();

                if (region.Width <= 0 || region.Height <= 0)
                {
                    return CreateFailureResult("Invalid capture region");
                }

                using var bitmap = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bitmap))
                {
                    var hdcDest = g.GetHdc();
                    try
                    {
                        var hdcSrc = CreateDC("DISPLAY", null, null, IntPtr.Zero);
                        if (hdcSrc == IntPtr.Zero)
                        {
                            return CreateFailureResult($"Could not acquire device context for monitor {monitor.DeviceName}");
                        }
                        try
                        {
                            BitBlt(hdcDest, 0, 0, region.Width, region.Height, hdcSrc, region.X, region.Y, SRCCOPY);
                        }
                        finally
                        {
                            DeleteDC(hdcSrc);
                        }
                    }
                    finally
                    {
                        g.ReleaseHdc(hdcDest);
                    }
                }

                var activeWindow = GetActiveWindow();

                using var ms = new MemoryStream();
                bitmap.Save(ms, ImageFormat.Png);
                var pngBytes = ms.ToArray();
                var base64 = Convert.ToBase64String(pngBytes);

                sw.Stop();

                return new ScreenCaptureResult
                {
                    ImageBytes = pngBytes,
                    Base64Png = base64,
                    Width = region.Width,
                    Height = region.Height,
                    Monitor = monitor,
                    ActiveWindow = activeWindow,
                    CapturedAtUtc = DateTime.UtcNow,
                    CaptureDuration = sw.Elapsed,
                    Success = true
                };
            }
            catch (Exception ex)
            {
                sw.Stop();
                ErrorHandler.Handle(ex, "ScreenCaptureService.CaptureRegionAsync");
                return CreateFailureResult(ex.Message, sw.Elapsed);
            }
        }

        public async Task<ScreenCaptureResult> CaptureActiveWindowAsync(CancellationToken ct = default)
        {
            var activeWindow = GetActiveWindow();
            if (activeWindow.Handle == IntPtr.Zero)
            {
                return CreateFailureResult("No active window found");
            }
            return await CaptureWindowAsync(activeWindow.Handle, ct);
        }

        public async Task<ScreenCaptureResult> CaptureWindowAsync(IntPtr hwnd, CancellationToken ct = default)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                ct.ThrowIfCancellationRequested();

                if (!GetWindowRect(hwnd, out var rect))
                {
                    return CreateFailureResult("Could not get window rectangle");
                }

                var width = rect.Right - rect.Left;
                var height = rect.Bottom - rect.Top;

                if (width <= 0 || height <= 0)
                {
                    return CreateFailureResult("Invalid window dimensions");
                }

                using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bitmap))
                {
                    var hdcDest = g.GetHdc();
                    try
                    {
                        var hdcSrc = GetWindowDC(hwnd);
                        if (hdcSrc == IntPtr.Zero)
                        {
                            return CreateFailureResult("Could not acquire window device context");
                        }
                        try
                        {
                            PrintWindow(hwnd, hdcDest, 0x00000002);
                        }
                        finally
                        {
                            ReleaseDC(hwnd, hdcSrc);
                        }
                    }
                    finally
                    {
                        g.ReleaseHdc(hdcDest);
                    }
                }

                var activeWindow = GetActiveWindow();

                using var ms = new MemoryStream();
                bitmap.Save(ms, ImageFormat.Png);
                var pngBytes = ms.ToArray();
                var base64 = Convert.ToBase64String(pngBytes);

                sw.Stop();

                return new ScreenCaptureResult
                {
                    ImageBytes = pngBytes,
                    Base64Png = base64,
                    Width = width,
                    Height = height,
                    Monitor = GetPrimaryMonitor(),
                    ActiveWindow = activeWindow,
                    CapturedAtUtc = DateTime.UtcNow,
                    CaptureDuration = sw.Elapsed,
                    Success = true
                };
            }
            catch (Exception ex)
            {
                sw.Stop();
                ErrorHandler.Handle(ex, "ScreenCaptureService.CaptureWindowAsync");
                return CreateFailureResult(ex.Message, sw.Elapsed);
            }
        }

        public ActiveWindowInfo GetActiveWindow()
        {
            try
            {
                var hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero)
                    return new ActiveWindowInfo();

                var length = GetWindowTextLength(hwnd);
                var title = string.Empty;
                if (length > 0)
                {
                    var sb = new StringBuilder(length + 1);
                    GetWindowText(hwnd, sb, sb.Capacity);
                    title = sb.ToString();
                }

                GetWindowRect(hwnd, out var rect);
                GetWindowThreadProcessId(hwnd, out var processId);

                var processName = string.Empty;
                try
                {
                    var process = Process.GetProcessById((int)processId);
                    processName = process.ProcessName;
                }
                catch { }

                var placement = new WINDOWPLACEMENT();
                GetWindowPlacement(hwnd, ref placement);

                return new ActiveWindowInfo
                {
                    Handle = hwnd,
                    Title = title,
                    ProcessName = processName,
                    ProcessId = (int)processId,
                    Bounds = new Rectangle(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top),
                    IsMaximized = placement.showCmd == SW_SHOWMAXIMIZED,
                    IsMinimized = placement.showCmd == SW_SHOWMINIMIZED
                };
            }
            catch
            {
                return new ActiveWindowInfo();
            }
        }

        private bool EnumWindowsCallback(IntPtr hwnd, IntPtr lParam)
        {
            if (IsWindowVisible(hwnd))
            {
                var length = GetWindowTextLength(hwnd);
                if (length > 0)
                {
                    var sb = new StringBuilder(length + 1);
                    GetWindowText(hwnd, sb, sb.Capacity);
                    var title = sb.ToString();

                    GetWindowRect(hwnd, out var rect);
                    GetWindowThreadProcessId(hwnd, out var processId);

                    var processName = string.Empty;
                    try
                    {
                        var process = Process.GetProcessById((int)processId);
                        processName = process.ProcessName;
                    }
                    catch { }

                    _windows.Add(new ActiveWindowInfo
                    {
                        Handle = hwnd,
                        Title = title,
                        ProcessName = processName,
                        ProcessId = (int)processId,
                        Bounds = new Rectangle(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top)
                    });
                }
                return true;
            }
            return false;
        }

        public IReadOnlyList<ActiveWindowInfo> GetVisibleWindows()
        {
            _windows.Clear();
            EnumWindowsProc callback = EnumWindowsCallback;
            EnumWindows(callback, IntPtr.Zero);
            return _windows.AsReadOnly();
        }

        private ScreenCaptureResult CreateFailureResult(string errorMessage, TimeSpan? duration = null)
        {
            return new ScreenCaptureResult
            {
                Success = false,
                ErrorMessage = errorMessage,
                CaptureDuration = duration ?? TimeSpan.Zero,
                CapturedAtUtc = DateTime.UtcNow
            };
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
        }

        #region P/Invoke

        private const int SRCCOPY = 0x00CC0020;
        private const int SW_SHOWMAXIMIZED = 3;
        private const int SW_SHOWMINIMIZED = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWPLACEMENT
        {
            public int length;
            public int flags;
            public int showCmd;
            public System.Drawing.Point ptMinPosition;
            public System.Drawing.Point ptMaxPosition;
            public RECT rcNormalPosition;
        }

        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDC(string lpszDriver, string lpszDevice, string lpszOutput, IntPtr lpInitData);

        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight, IntPtr hdcSrc, int nXSrc, int nYSrc, int dwRop);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindowDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, int nFlags);

        #endregion
    }
}