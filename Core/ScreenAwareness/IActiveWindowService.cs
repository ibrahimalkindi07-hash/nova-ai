using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

namespace Nova.Core.ScreenAwareness
{
    public interface IActiveWindowService : IDisposable
    {
        ActiveWindowInfo GetActiveWindow();
        IReadOnlyList<ActiveWindowInfo> GetVisibleWindows();
        IReadOnlyList<ActiveWindowInfo> GetWindowsByProcess(string processName);
        ActiveWindowInfo? GetWindowByHandle(IntPtr hwnd);
        IReadOnlyList<ActiveWindowInfo> GetWindowsOnMonitor(MonitorInfo monitor);
        Task<bool> BringToFrontAsync(IntPtr hwnd, CancellationToken ct = default);
        Rectangle GetWindowBoundsRelativeToMonitor(IntPtr hwnd, MonitorInfo monitor);
    }
}