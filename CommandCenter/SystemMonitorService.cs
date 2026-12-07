using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Nova.Utilities;

namespace Nova.CommandCenter
{
    /// <summary>
    /// Real-time system telemetry for the SystemMonitor panel.
    /// Reads live values from the actual machine via Win32 PDH
    /// counters + WMI (CPU), <c>GlobalMemoryStatusEx</c> (RAM),
    /// <c>DriveInfo</c> (storage), and <c>NetworkInterface</c>
    /// (network). GPU utilization and temperature use
    /// <c>Win32_VideoController</c> WMI queries (static info
    /// only — direct GPU utilization requires vendor SDKs
    /// and isn't worth the dependency for a status panel).
    ///
    /// Designed to be cheap: one background sampler at 2s
    /// (CPU/RAM/network) + one on-demand WMI read for GPU.
    /// The panel reads <see cref="Snapshot"/> synchronously
    /// from the UI thread — no locks needed because
    /// <see cref="Sample"/> runs in a background task and
    /// only replaces the immutable <see cref="SystemMetrics"/>
    /// reference atomically.
    /// </summary>
    public sealed class SystemMonitorService : IDisposable
    {
        private readonly object _lock = new();
        private SystemMetrics _current = SystemMetrics.Empty;
        private CancellationTokenSource? _cts;
        private Task? _sampler;
        private readonly PerformanceCounter? _cpuCounter;
        private readonly List<NetworkInterface> _interfaces = new();
        private long _lastTotalBytesReceived;
        private long _lastTotalBytesSent;
        private DateTime _lastSampleTime = DateTime.UtcNow;
        private readonly List<double> _cpuHistory = new(60);
        private readonly List<double> _ramHistory = new(60);
        private readonly List<double> _netDownHistory = new(60);
        private readonly List<double> _netUpHistory = new(60);
        private readonly List<double> _gpuHistory = new(60);
        private GpuInfo? _gpuInfo;

        public SystemMonitorService()
        {
            try
            {
                _cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total", readOnly: true);
                // Prime: first NextValue() always returns 0.
                _ = _cpuCounter.NextValue();
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"SystemMonitor: CPU counter unavailable — {ex.Message}");
            }
            try
            {
                _interfaces.AddRange(NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up
                                && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
                                && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel));
                long totalRx = 0, totalTx = 0;
                foreach (var ni in _interfaces)
                {
                    var stats = ni.GetIPStatistics();
                    totalRx += stats.BytesReceived;
                    totalTx += stats.BytesSent;
                }
                _lastTotalBytesReceived = totalRx;
                _lastTotalBytesSent = totalTx;
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"SystemMonitor: network init — {ex.Message}");
            }
        }

        /// <summary>Immutable snapshot of current values. Updated atomically by <see cref="Sample"/>.</summary>
        public SystemMetrics Snapshot
        {
            get { lock (_lock) return _current; }
        }

        public GpuInfo? Gpu => _gpuInfo;

        public IReadOnlyList<double> CpuHistory
        {
            get { lock (_lock) return _cpuHistory.ToArray(); }
        }
        public IReadOnlyList<double> RamHistory
        {
            get { lock (_lock) return _ramHistory.ToArray(); }
        }
        public IReadOnlyList<double> NetDownHistory
        {
            get { lock (_lock) return _netDownHistory.ToArray(); }
        }
        public IReadOnlyList<double> NetUpHistory
        {
            get { lock (_lock) return _netUpHistory.ToArray(); }
        }
        public IReadOnlyList<double> GpuHistory
        {
            get { lock (_lock) return _gpuHistory.ToArray(); }
        }

        public void Start()
        {
            if (_sampler != null) return;
            _cts = new CancellationTokenSource();
            // Initial WMI read for GPU info (synchronous, on first
            // call — only happens once).
            if (_gpuInfo == null)
            {
                _gpuInfo = TryReadGpuInfo();
            }
            _sampler = Task.Run(() => SampleLoopAsync(_cts.Token));
        }

        public void Stop()
        {
            try { _cts?.Cancel(); } catch { }
            _cts = null;
            _sampler = null;
        }

        private async Task SampleLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try { Sample(); }
                catch (Exception ex) { Logger.LogWarning($"SystemMonitor: sample — {ex.Message}"); }
                try { await Task.Delay(TimeSpan.FromSeconds(2), ct); }
                catch (OperationCanceledException) { return; }
            }
        }

        private void Sample()
        {
            // ---- CPU ----
            double cpuPct = 0;
            try
            {
                if (_cpuCounter != null) cpuPct = Math.Clamp(_cpuCounter.NextValue(), 0, 100);
            }
            catch { }
            var cpuFreq = ReadCpuMaxFrequencyGHz();
            int coreCount = Environment.ProcessorCount;
            int threadCount = coreCount;

            // ---- RAM ----
            var memStatus = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (!GlobalMemoryStatusEx(ref memStatus))
            {
                memStatus.ullTotalPhys = 1; memStatus.ullAvailPhys = 1;
            }
            ulong totalRam = memStatus.ullTotalPhys;
            ulong availRam = memStatus.ullAvailPhys;
            ulong usedRam = totalRam > availRam ? totalRam - availRam : 0;
            double ramPct = totalRam > 0 ? (usedRam * 100.0 / totalRam) : 0;

            // ---- Storage ----
            DriveInfo? systemDrive = null;
            try
            {
                var sysDrive = DriveInfo.GetDrives()
                    .FirstOrDefault(d => d.IsReady && d.DriveType == DriveType.Fixed && d.Name.StartsWith(Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\')));
                if (sysDrive != null) systemDrive = sysDrive;
                else
                {
                    systemDrive = DriveInfo.GetDrives().FirstOrDefault(d => d.IsReady && d.DriveType == DriveType.Fixed);
                }
            }
            catch { }
            long totalStorage = 0, usedStorage = 0, freeStorage = 0;
            if (systemDrive != null)
            {
                try
                {
                    totalStorage = systemDrive.TotalSize;
                    freeStorage = systemDrive.AvailableFreeSpace;
                    usedStorage = totalStorage > freeStorage ? totalStorage - freeStorage : 0;
                }
                catch { }
            }
            double storagePct = totalStorage > 0 ? (usedStorage * 100.0 / totalStorage) : 0;

            // ---- Network ----
            long nowRx = 0, nowTx = 0;
            try
            {
                foreach (var ni in _interfaces)
                {
                    var stats = ni.GetIPStatistics();
                    nowRx += stats.BytesReceived;
                    nowTx += stats.BytesSent;
                }
            }
            catch { }
            var nowTime = DateTime.UtcNow;
            double dtSec = (nowTime - _lastSampleTime).TotalSeconds;
            if (dtSec < 0.001) dtSec = 0.001;
            double downBps = (nowRx - _lastTotalBytesReceived) / dtSec;
            double upBps = (nowTx - _lastTotalBytesSent) / dtSec;
            if (downBps < 0) downBps = 0;
            if (upBps < 0) upBps = 0;
            _lastTotalBytesReceived = nowRx;
            _lastTotalBytesSent = nowTx;
            _lastSampleTime = nowTime;

            // ---- Ping (best-effort) ----
            long pingMs = -1;
            try
            {
                using var ping = new Ping();
                var reply = ping.Send("1.1.1.1", 1000);
                if (reply.Status == IPStatus.Success) pingMs = reply.RoundtripTime;
            }
            catch { }

            // ---- System info ----
            double? cpuTemp = TryReadCpuTemperature();
            int procCount = 0;
            try { procCount = Process.GetProcesses().Length; } catch { }
            var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);

            // ---- GPU utilization (read each tick; falls back to last-known) ----
            double gpuPct = _gpuInfo?.StaticUsagePercent ?? 0;
            try
            {
                if (_cpuCounter != null)
                {
                    // For non-NVIDIA systems we can use the GPU engine
                    // PDH counter when present. Best-effort: read
                    // "GPU Engine" / "_Total" / "Utilization Percentage"
                    // via PerformanceCounter.
                    using var gpuCounter = new PerformanceCounter("GPU Engine", "Utilization Percentage", "_Total", readOnly: true);
                    _ = gpuCounter.NextValue(); // prime
                    gpuPct = Math.Clamp(gpuCounter.NextValue(), 0, 100);
                }
            }
            catch
            {
                // GPU engine counter not available — leave the
                // previously-read static value (or 0).
            }

            // ---- Push to history ----
            lock (_lock)
            {
                _cpuHistory.Add(cpuPct); if (_cpuHistory.Count > 40) _cpuHistory.RemoveAt(0);
                _ramHistory.Add(ramPct); if (_ramHistory.Count > 40) _ramHistory.RemoveAt(0);
                _netDownHistory.Add(downBps / 1024.0 / 1024.0); if (_netDownHistory.Count > 40) _netDownHistory.RemoveAt(0);
                _netUpHistory.Add(upBps / 1024.0 / 1024.0); if (_netUpHistory.Count > 40) _netUpHistory.RemoveAt(0);
                _gpuHistory.Add(gpuPct); if (_gpuHistory.Count > 40) _gpuHistory.RemoveAt(0);

                _current = new SystemMetrics(
                    cpuPercent: cpuPct,
                    cpuFrequencyGHz: cpuFreq,
                    coreCount: coreCount,
                    threadCount: threadCount,
                    ramPercent: ramPct,
                    ramUsedBytes: (long)usedRam,
                    ramTotalBytes: (long)totalRam,
                    storagePercent: storagePct,
                    storageUsedBytes: usedStorage,
                    storageTotalBytes: totalStorage,
                    networkDownBytesPerSec: downBps,
                    networkUpBytesPerSec: upBps,
                    pingMs: pingMs,
                    gpuPercent: gpuPct,
                    gpuVramUsedBytes: _gpuInfo?.VramUsedBytes ?? 0,
                    gpuVramTotalBytes: _gpuInfo?.VramTotalBytes ?? 0,
                    cpuTempC: cpuTemp,
                    processCount: procCount,
                    uptime: uptime,
                    sampledAtUtc: DateTime.UtcNow
                );
            }
        }

        private static double ReadCpuMaxFrequencyGHz()
        {
            try
            {
                using var searcher = new System.Management.ManagementObjectSearcher("SELECT MaxClockSpeed FROM Win32_Processor");
                foreach (var obj in searcher.Get())
                {
                    var mhz = Convert.ToDouble(obj["MaxClockSpeed"]);
                    return Math.Round(mhz / 1000.0, 2);
                }
            }
            catch { }
            return 0;
        }

        private static double? TryReadCpuTemperature()
        {
            try
            {
                using var searcher = new System.Management.ManagementObjectSearcher(@"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
                foreach (var obj in searcher.Get())
                {
                    var raw = Convert.ToDouble(obj["CurrentTemperature"]);
                    // WMI returns tenths of Kelvin; convert to °C.
                    return Math.Round((raw / 10.0) - 273.15, 1);
                }
            }
            catch { }
            return null;
        }

        private static GpuInfo? TryReadGpuInfo()
        {
            try
            {
                using var searcher = new System.Management.ManagementObjectSearcher("SELECT Name, AdapterRAM FROM Win32_VideoController");
                foreach (var obj in searcher.Get())
                {
                    var name = obj["Name"]?.ToString() ?? "GPU";
                    long vram = 0;
                    try { vram = Convert.ToInt64(obj["AdapterRAM"]); } catch { }
                    return new GpuInfo(name, vram, 0);
                }
            }
            catch { }
            return null;
        }

        public void Dispose()
        {
            Stop();
            _cpuCounter?.Dispose();
        }

        // ---- P/Invoke ----

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
    }

    public sealed class GpuInfo
    {
        public string Name { get; }
        public long VramTotalBytes { get; }
        public double StaticUsagePercent { get; }
        public long VramUsedBytes { get; set; }
        public GpuInfo(string name, long vramTotal, double staticUsagePercent)
        {
            Name = name; VramTotalBytes = vramTotal; StaticUsagePercent = staticUsagePercent;
        }
    }

    /// <summary>
    /// Immutable system metrics snapshot. All percentages are
    /// 0–100; all byte counts are raw bytes; <see cref="CpuTempC"/>
    /// is null when WMI didn't return a value.
    /// </summary>
    public sealed class SystemMetrics
    {
        public static readonly SystemMetrics Empty = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, -1, 0, 0, 0, null, 0, TimeSpan.Zero, DateTime.MinValue);
        public double CpuPercent { get; }
        public double CpuFrequencyGHz { get; }
        public int CoreCount { get; }
        public int ThreadCount { get; }
        public double RamPercent { get; }
        public long RamUsedBytes { get; }
        public long RamTotalBytes { get; }
        public double StoragePercent { get; }
        public long StorageUsedBytes { get; }
        public long StorageTotalBytes { get; }
        public double NetworkDownBytesPerSec { get; }
        public double NetworkUpBytesPerSec { get; }
        public long PingMs { get; }
        public double GpuPercent { get; }
        public long GpuVramUsedBytes { get; }
        public long GpuVramTotalBytes { get; }
        public double? CpuTempC { get; }
        public int ProcessCount { get; }
        public TimeSpan Uptime { get; }
        public DateTime SampledAtUtc { get; }

        public SystemMetrics(double cpuPercent, double cpuFrequencyGHz, int coreCount, int threadCount,
            double ramPercent, long ramUsedBytes, long ramTotalBytes,
            double storagePercent, long storageUsedBytes, long storageTotalBytes,
            double networkDownBytesPerSec, double networkUpBytesPerSec, long pingMs,
            double gpuPercent, long gpuVramUsedBytes, long gpuVramTotalBytes,
            double? cpuTempC, int processCount, TimeSpan uptime, DateTime sampledAtUtc)
        {
            CpuPercent = cpuPercent; CpuFrequencyGHz = cpuFrequencyGHz; CoreCount = coreCount; ThreadCount = threadCount;
            RamPercent = ramPercent; RamUsedBytes = ramUsedBytes; RamTotalBytes = ramTotalBytes;
            StoragePercent = storagePercent; StorageUsedBytes = storageUsedBytes; StorageTotalBytes = storageTotalBytes;
            NetworkDownBytesPerSec = networkDownBytesPerSec; NetworkUpBytesPerSec = networkUpBytesPerSec; PingMs = pingMs;
            GpuPercent = gpuPercent; GpuVramUsedBytes = gpuVramUsedBytes; GpuVramTotalBytes = gpuVramTotalBytes;
            CpuTempC = cpuTempC; ProcessCount = processCount; Uptime = uptime; SampledAtUtc = sampledAtUtc;
        }
    }
}
