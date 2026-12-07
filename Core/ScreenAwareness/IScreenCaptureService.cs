using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

namespace Nova.Core.ScreenAwareness
{
    public sealed class MonitorInfo
    {
        public string DeviceName { get; set; } = string.Empty;
        public string DeviceId { get; set; } = string.Empty;
        public Rectangle Bounds { get; set; }
        public Rectangle WorkingArea { get; set; }
        public bool IsPrimary { get; set; }
        public float DpiScale { get; set; } = 1.0f;
        public int Width => Bounds.Width;
        public int Height => Bounds.Height;
    }

    public sealed class ScreenCaptureResult
    {
        public byte[] ImageBytes { get; set; } = Array.Empty<byte>();
        public string Base64Png { get; set; } = string.Empty;
        public int Width { get; set; }
        public int Height { get; set; }
        public MonitorInfo Monitor { get; set; } = new MonitorInfo();
        public ActiveWindowInfo ActiveWindow { get; set; } = new ActiveWindowInfo();
        public DateTime CapturedAtUtc { get; set; } = DateTime.UtcNow;
        public TimeSpan CaptureDuration { get; set; }
        public bool Success { get; set; }
        public string ErrorMessage { get; set; } = string.Empty;
    }

    public sealed class ActiveWindowInfo
    {
        public IntPtr Handle { get; set; }
        public string Title { get; set; } = string.Empty;
        public string ProcessName { get; set; } = string.Empty;
        public int ProcessId { get; set; }
        public Rectangle Bounds { get; set; }
        public bool IsMaximized { get; set; }
        public bool IsMinimized { get; set; }
    }

    public interface IScreenCaptureService : IDisposable
    {
        IReadOnlyList<MonitorInfo> GetMonitors();
        MonitorInfo GetPrimaryMonitor();
        MonitorInfo? GetMonitor(int index);
        Task<ScreenCaptureResult> CapturePrimaryAsync(CancellationToken ct = default);
        Task<ScreenCaptureResult> CaptureMonitorAsync(int monitorIndex, CancellationToken ct = default);
        Task<ScreenCaptureResult> CaptureMonitorAsync(MonitorInfo monitor, CancellationToken ct = default);
        Task<ScreenCaptureResult> CaptureRegionAsync(MonitorInfo monitor, Rectangle region, CancellationToken ct = default);
        Task<ScreenCaptureResult> CaptureActiveWindowAsync(CancellationToken ct = default);
        Task<ScreenCaptureResult> CaptureWindowAsync(IntPtr hwnd, CancellationToken ct = default);
        ActiveWindowInfo GetActiveWindow();
        IReadOnlyList<ActiveWindowInfo> GetVisibleWindows();
    }
}