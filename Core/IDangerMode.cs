using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nova.Core
{
    public enum DangerModeState
    {
        Disabled,
        Enabled,
        Lockdown,
        Investigating
    }

    public enum ThreatLevel
    {
        None,
        Low,
        Medium,
        High,
        Critical
    }

    public sealed class SecurityEvent
    {
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
        public string EventType { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public ThreatLevel Level { get; set; }
        public Dictionary<string, object> Metadata { get; set; } = new();
        public string Source { get; set; } = string.Empty;
    }

    public sealed class ProcessThreat
    {
        public int ProcessId { get; set; }
        public string ProcessName { get; set; } = string.Empty;
        public string CommandLine { get; set; } = string.Empty;
        public ThreatLevel ThreatLevel { get; set; }
        public List<string> Indicators { get; set; } = new();
        public DateTime DetectedAt { get; set; } = DateTime.UtcNow;
    }

    public sealed class NetworkThreat
    {
        public string RemoteAddress { get; set; } = string.Empty;
        public int RemotePort { get; set; }
        public string Protocol { get; set; } = string.Empty;
        public int LocalProcessId { get; set; }
        public string LocalProcessName { get; set; } = string.Empty;
        public ThreatLevel ThreatLevel { get; set; }
        public List<string> Indicators { get; set; } = new();
        public DateTime DetectedAt { get; set; } = DateTime.UtcNow;
    }

    public sealed class DangerModeStatus
    {
        public DangerModeState State { get; set; }
        public DateTime? ActivatedAt { get; set; }
        public string ActivatedBy { get; set; } = string.Empty;
        public List<string> ActiveRestrictions { get; set; } = new();
        public List<SecurityEvent> RecentEvents { get; set; } = new();
        public List<ProcessThreat> ProcessThreats { get; set; } = new();
        public List<NetworkThreat> NetworkThreats { get; set; } = new();
    }

    public interface IDangerMode : IDisposable
    {
        DangerModeState CurrentState { get; }
        event Action<DangerModeState>? StateChanged;
        event Action<SecurityEvent>? SecurityEventDetected;

        Task<DangerModeStatus> GetStatusAsync(CancellationToken ct = default);
        Task<bool> EnableAsync(string reason, CancellationToken ct = default);
        Task<bool> DisableAsync(string reason, CancellationToken ct = default);
        Task<bool> EnterLockdownAsync(string reason, CancellationToken ct = default);
        Task<bool> ExitLockdownAsync(CancellationToken ct = default);
        Task<SecurityScanResult> RunSecurityScanAsync(CancellationToken ct = default);
        Task<List<ProcessThreat>> ScanProcessesAsync(CancellationToken ct = default);
        Task<List<NetworkThreat>> ScanNetworkAsync(CancellationToken ct = default);
        void AddSecurityEvent(SecurityEvent evt);
    }

    public sealed class SecurityScanResult
    {
        public DateTime ScannedAt { get; set; } = DateTime.UtcNow;
        public int ProcessesScanned { get; set; }
        public int NetworkConnectionsScanned { get; set; }
        public List<ProcessThreat> ProcessThreats { get; set; } = new();
        public List<NetworkThreat> NetworkThreats { get; set; } = new();
        public List<string> Recommendations { get; set; } = new();
        public ThreatLevel OverallThreatLevel { get; set; }
    }

    public interface ICredentialVault : IDisposable
    {
        Task<bool> StoreAsync(string key, string value, CancellationToken ct = default);
        Task<string?> RetrieveAsync(string key, CancellationToken ct = default);
        Task<bool> DeleteAsync(string key, CancellationToken ct = default);
        Task<List<string>> ListKeysAsync(CancellationToken ct = default);
        Task<bool> LockAsync(CancellationToken ct = default);
        Task<bool> UnlockAsync(string masterPassword, CancellationToken ct = default);
        bool IsLocked { get; }
    }
}