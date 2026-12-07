using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nova.Utilities;

namespace Nova.Core.ScreenAwareness
{
    public sealed class ActiveWindowService : IActiveWindowService, IDisposable
    {
        private readonly List<ActiveWindowInfo> _windows = new List<ActiveWindowInfo>();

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

        public IReadOnlyList<ActiveWindowInfo> GetWindowsByProcess(string processName)
        {
            if (string.IsNullOrWhiteSpace(processName))
                return Array.Empty<ActiveWindowInfo>();

            var all = GetVisibleWindows();
            return all.Where(w => w.ProcessName.Equals(processName, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        public ActiveWindowInfo? GetWindowByHandle(IntPtr hwnd)
        {
            try
            {
                if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd))
                    return null;

                var length = GetWindowTextLength(hwnd);
                if (length == 0)
                    return null;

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

                return new ActiveWindowInfo
                {
                    Handle = hwnd,
                    Title = title,
                    ProcessName = processName,
                    ProcessId = (int)processId,
                    Bounds = new Rectangle(0, 0, 0, 0)
                };
            }
            catch
            {
                return null;
            }
        }

        public IReadOnlyList<ActiveWindowInfo> GetWindowsOnMonitor(MonitorInfo monitor)
        {
            if (monitor == null)
                return Array.Empty<ActiveWindowInfo>();

            var all = GetVisibleWindows();
            var monitorBounds = monitor.Bounds;

            return all.Where(w =>
                w.Bounds.IntersectsWith(monitorBounds) ||
                monitorBounds.Contains(w.Bounds))
                .ToList();
        }

        public async Task<bool> BringToFrontAsync(IntPtr hwnd, CancellationToken ct = default)
        {
            if (hwnd == IntPtr.Zero)
                return false;

            try
            {
                if (!IsWindowVisible(hwnd) || IsIconic(hwnd))
                {
                    ShowWindow(hwnd, SW_RESTORE);
                }

                SetForegroundWindow(hwnd);
                await Task.Delay(100, CancellationToken.None);
                return GetForegroundWindow() == hwnd;
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "ActiveWindowService.BringToFrontAsync");
                return false;
            }
        }

        public Rectangle GetWindowBoundsRelativeToMonitor(IntPtr hwnd, MonitorInfo monitor)
        {
            if (hwnd == IntPtr.Zero || monitor == null)
                return Rectangle.Empty;

            if (!GetWindowRect(hwnd, out var rect))
                return Rectangle.Empty;

            var windowRect = new Rectangle(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
            var monitorBounds = monitor.Bounds;

            return new Rectangle(
                windowRect.X - monitorBounds.X,
                windowRect.Y - monitorBounds.Y,
                windowRect.Width,
                windowRect.Height);
        }

        public void Dispose() { }

        #region P/Invoke

        private const int SW_RESTORE = 9;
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

        #endregion
    }
}