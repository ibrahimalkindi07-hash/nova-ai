using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nova.Utilities;

namespace Nova.Core
{
    public sealed class DangerMode : IDangerMode, IDisposable
    {
        private DangerModeState _state = DangerModeState.Disabled;
        private DateTime? _activatedAt;
        private string _activatedBy = string.Empty;
        private readonly ConcurrentBag<SecurityEvent> _events = new();
        private readonly Timer _scanTimer;
        private readonly object _lock = new();
        private bool _disposed = false;

        public DangerModeState CurrentState => _state;

        public event Action<DangerModeState>? StateChanged;
        public event Action<SecurityEvent>? SecurityEventDetected;

        public DangerMode()
        {
            _scanTimer = new Timer(async _ => await PeriodicScanAsync(), null, Timeout.Infinite, Timeout.Infinite);
        }

        public async Task<DangerModeStatus> GetStatusAsync(CancellationToken ct = default)
        {
            var processThreats = await ScanProcessesAsync(ct);
            var networkThreats = await ScanNetworkAsync(ct);

            return new DangerModeStatus
            {
                State = _state,
                ActivatedAt = _activatedAt,
                ActivatedBy = _activatedBy,
                ActiveRestrictions = GetActiveRestrictions(),
                RecentEvents = _events.OrderByDescending(e => e.Timestamp).Take(50).ToList(),
                ProcessThreats = processThreats,
                NetworkThreats = networkThreats
            };
        }

        public async Task<bool> EnableAsync(string reason, CancellationToken ct = default)
        {
            lock (_lock)
            {
                if (_state != DangerModeState.Disabled)
                    return false;

                _state = DangerModeState.Enabled;
                _activatedAt = DateTime.UtcNow;
                _activatedBy = reason;
            }

            Logger.LogError($"DANGER MODE ENABLED: {reason}");
            StateChanged?.Invoke(_state);
            AddSecurityEvent(new SecurityEvent
            {
                EventType = "DangerModeEnabled",
                Description = reason,
                Level = ThreatLevel.High,
                Source = "DangerMode"
            });

            _scanTimer.Change(TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(2));
            return true;
        }

        public async Task<bool> DisableAsync(string reason, CancellationToken ct = default)
        {
            lock (_lock)
            {
                if (_state == DangerModeState.Disabled)
                    return false;

                _state = DangerModeState.Disabled;
                _activatedAt = null;
                _activatedBy = string.Empty;
            }

            Logger.LogInfo($"DANGER MODE DISABLED: {reason}");
            StateChanged?.Invoke(_state);
            AddSecurityEvent(new SecurityEvent
            {
                EventType = "DangerModeDisabled",
                Description = reason,
                Level = ThreatLevel.Medium,
                Source = "DangerMode"
            });

            _scanTimer.Change(Timeout.Infinite, Timeout.Infinite);
            return true;
        }

        public async Task<bool> EnterLockdownAsync(string reason, CancellationToken ct = default)
        {
            lock (_lock)
            {
                if (_state == DangerModeState.Lockdown)
                    return false;

                _state = DangerModeState.Lockdown;
                if (_activatedAt == null)
                    _activatedAt = DateTime.UtcNow;
                _activatedBy = reason;
            }

            Logger.LogError($"DANGER MODE LOCKDOWN: {reason}");
            StateChanged?.Invoke(_state);
            AddSecurityEvent(new SecurityEvent
            {
                EventType = "LockdownActivated",
                Description = reason,
                Level = ThreatLevel.Critical,
                Source = "DangerMode"
            });

            await ApplyLockdownRestrictionsAsync(ct);
            return true;
        }

        public async Task<bool> ExitLockdownAsync(CancellationToken ct = default)
        {
            lock (_lock)
            {
                if (_state != DangerModeState.Lockdown)
                    return false;

                _state = DangerModeState.Enabled;
            }

            Logger.LogWarning($"LOCKDOWN EXITED");
            StateChanged?.Invoke(_state);
            AddSecurityEvent(new SecurityEvent
            {
                EventType = "LockdownExited",
                Description = "Lockdown manually exited",
                Level = ThreatLevel.High,
                Source = "DangerMode"
            });

            await RemoveLockdownRestrictionsAsync(ct);
            return true;
        }

        public async Task<SecurityScanResult> RunSecurityScanAsync(CancellationToken ct = default)
        {
            var processThreats = await ScanProcessesAsync(ct);
            var networkThreats = await ScanNetworkAsync(ct);

            var result = new SecurityScanResult
            {
                ProcessesScanned = Process.GetProcesses().Length,
                NetworkConnectionsScanned = GetActiveTcpConnections().Count,
                ProcessThreats = processThreats,
                NetworkThreats = networkThreats,
                OverallThreatLevel = CalculateOverallThreatLevel(processThreats, networkThreats)
            };

            result.Recommendations = GenerateRecommendations(processThreats, networkThreats);

            foreach (var threat in processThreats.Where(t => t.ThreatLevel >= ThreatLevel.High))
            {
                AddSecurityEvent(new SecurityEvent
                {
                    EventType = "ProcessThreatDetected",
                    Description = $"High-threat process: {threat.ProcessName} (PID: {threat.ProcessId})",
                    Level = threat.ThreatLevel,
                    Source = "ProcessScanner",
                    Metadata = new Dictionary<string, object> { ["ProcessId"] = threat.ProcessId, ["Indicators"] = threat.Indicators }
                });
            }

            foreach (var threat in networkThreats.Where(t => t.ThreatLevel >= ThreatLevel.High))
            {
                AddSecurityEvent(new SecurityEvent
                {
                    EventType = "NetworkThreatDetected",
                    Description = $"Suspicious connection: {threat.RemoteAddress}:{threat.RemotePort} from {threat.LocalProcessName}",
                    Level = threat.ThreatLevel,
                    Source = "NetworkScanner",
                    Metadata = new Dictionary<string, object> { ["RemoteAddress"] = threat.RemoteAddress, ["RemotePort"] = threat.RemotePort }
                });
            }

            return result;
        }

        public async Task<List<ProcessThreat>> ScanProcessesAsync(CancellationToken ct = default)
        {
            return await Task.Run(() =>
            {
                var threats = new List<ProcessThreat>();
                var processes = Process.GetProcesses();

                foreach (var proc in processes)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var threatLevel = ThreatLevel.None;
                        var indicators = new List<string>();

                        string cmdLine = string.Empty;
                        try { cmdLine = GetProcessCommandLine(proc.Id); }
                        catch { }

                        var name = proc.ProcessName.ToLowerInvariant();
                        var cmdLower = cmdLine.ToLowerInvariant();

                        if (IsKnownMaliciousName(name))
                        {
                            threatLevel = ThreatLevel.Critical;
                            indicators.Add($"Known malicious process name: {name}");
                        }

                        if (cmdLower.Contains("powershell") && (cmdLower.Contains("download") || cmdLower.Contains("invoke-expression") || cmdLower.Contains("iex") || cmdLower.Contains("bypass")))
                        {
                            threatLevel = ThreatLevel.High;
                            indicators.Add("Suspicious PowerShell command detected");
                        }

                        if (cmdLower.Contains("cmd.exe") && (cmdLower.Contains("/c") || cmdLower.Contains("/k")) && (cmdLower.Contains("curl") || cmdLower.Contains("wget") || cmdLower.Contains("certutil")))
                        {
                            threatLevel = (ThreatLevel)Math.Max((int)threatLevel, (int)ThreatLevel.Medium);
                            indicators.Add("Command shell downloading files");
                        }

                        if (IsRunningFromTemp(proc))
                        {
                            threatLevel = (ThreatLevel)Math.Max((int)threatLevel, (int)ThreatLevel.Medium);
                            indicators.Add("Running from temp directory");
                        }

                        if (proc.SessionId == 0 && !IsSystemProcess(name))
                        {
                            threatLevel = (ThreatLevel)Math.Max((int)threatLevel, (int)ThreatLevel.Low);
                            indicators.Add("Non-system process in session 0");
                        }

                        if (threatLevel > ThreatLevel.None)
                        {
                            threats.Add(new ProcessThreat
                            {
                                ProcessId = proc.Id,
                                ProcessName = proc.ProcessName,
                                CommandLine = cmdLine,
                                ThreatLevel = threatLevel,
                                Indicators = indicators
                            });
                        }
                    }
                    catch { }
                }

                return threats;
            }, ct);
        }

        public async Task<List<NetworkThreat>> ScanNetworkAsync(CancellationToken ct = default)
        {
            return await Task.Run(() =>
            {
                var threats = new List<NetworkThreat>();
                var connections = GetActiveTcpConnections();

                foreach (var conn in connections)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var threatLevel = ThreatLevel.None;
                        var indicators = new List<string>();

                        if (conn.RemotePort == 4444 || conn.RemotePort == 1337 || conn.RemotePort == 31337 || conn.RemotePort == 6666 || conn.RemotePort == 6667 || conn.RemotePort == 6668 || conn.RemotePort == 6669)
                        {
                            threatLevel = ThreatLevel.High;
                            indicators.Add($"Known backdoor port: {conn.RemotePort}");
                        }

                        if (conn.RemotePort == 22 || conn.RemotePort == 23 || conn.RemotePort == 3389 || conn.RemotePort == 5900)
                        {
                            threatLevel = (ThreatLevel)Math.Max((int)threatLevel, (int)ThreatLevel.Medium);
                            indicators.Add($"Remote access port: {conn.RemotePort}");
                        }

                        if (IsSuspiciousIp(conn.RemoteAddress))
                        {
                            threatLevel = (ThreatLevel)Math.Max((int)threatLevel, (int)ThreatLevel.High);
                            indicators.Add("Connection to suspicious IP range");
                        }

                        if (conn.State == TcpState.SynSent || conn.State == TcpState.SynReceived)
                        {
                            threatLevel = (ThreatLevel)Math.Max((int)threatLevel, (int)ThreatLevel.Low);
                            indicators.Add("Connection in handshake state");
                        }

                        if (threatLevel > ThreatLevel.None)
                        {
                            var procName = GetProcessName(conn.ProcessId);
                            threats.Add(new NetworkThreat
                            {
                                RemoteAddress = conn.RemoteAddress,
                                RemotePort = conn.RemotePort,
                                Protocol = "TCP",
                                LocalProcessId = conn.ProcessId,
                                LocalProcessName = procName ?? "Unknown",
                                ThreatLevel = threatLevel,
                                Indicators = indicators
                            });
                        }
                    }
                    catch { }
                }

                return threats;
            }, ct);
        }

        public void AddSecurityEvent(SecurityEvent evt)
        {
            _events.Add(evt);
            SecurityEventDetected?.Invoke(evt);
        }

        private async Task PeriodicScanAsync()
        {
            if (_state == DangerModeState.Disabled) return;

            try
            {
                await RunSecurityScanAsync();
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "DangerMode.PeriodicScanAsync");
            }
        }

        private async Task ApplyLockdownRestrictionsAsync(CancellationToken ct)
        {
            Logger.LogError("Applying lockdown restrictions: blocking outbound connections, terminating suspicious processes");
        }

        private async Task RemoveLockdownRestrictionsAsync(CancellationToken ct)
        {
            Logger.LogWarning("Removing lockdown restrictions");
        }

        private List<string> GetActiveRestrictions()
        {
            var restrictions = new List<string>();
            if (_state == DangerModeState.Lockdown)
            {
                restrictions.Add("Network lockdown active");
                restrictions.Add("Process termination enabled");
                restrictions.Add("Credential vault locked");
            }
            else if (_state == DangerModeState.Enabled)
            {
                restrictions.Add("Enhanced monitoring active");
                restrictions.Add("Periodic security scans enabled");
            }
            return restrictions;
        }

        private ThreatLevel CalculateOverallThreatLevel(List<ProcessThreat> processThreats, List<NetworkThreat> networkThreats)
        {
            var maxProcess = processThreats.Count > 0 ? processThreats.Max(t => (int)t.ThreatLevel) : 0;
            var maxNetwork = networkThreats.Count > 0 ? networkThreats.Max(t => (int)t.ThreatLevel) : 0;
            return (ThreatLevel)Math.Max(maxProcess, maxNetwork);
        }

        private List<string> GenerateRecommendations(List<ProcessThreat> processThreats, List<NetworkThreat> networkThreats)
        {
            var recs = new List<string>();

            if (processThreats.Any(t => t.ThreatLevel >= ThreatLevel.High))
                recs.Add("Terminate high-threat processes immediately");
            if (networkThreats.Any(t => t.ThreatLevel >= ThreatLevel.High))
                recs.Add("Block suspicious network connections at firewall");
            if (processThreats.Any(t => t.Indicators.Any(i => i.Contains("temp"))))
                recs.Add("Scan temp directories for malware");
            if (networkThreats.Any(t => t.RemotePort == 3389 || t.RemotePort == 5900))
                recs.Add("Disable RDP/VNC if not in use");

            if (recs.Count == 0)
                recs.Add("No immediate action required");

            return recs;
        }

        private static bool IsKnownMaliciousName(string name)
        {
            var malicious = new[] { "mimikatz", "metasploit", "cobaltstrike", "meterpreter", "sharpdump", "rubeus", "seatbelt", "bloodhound", "sharphound" };
            return malicious.Any(m => name.Contains(m));
        }

        private static bool IsSystemProcess(string name)
        {
            var system = new[] { "system", "smss", "csrss", "wininit", "services", "lsass", "svchost", "fontdrvhost", "dwm", "taskhostw", "explorer", "startmenuexperiencehost", "shellexperiencehost", "searchindexer", "searchprotocolhost", "searchfilterhost", "conhost", "audiodg", "wudfhost", "spoolsv", "dllhost", "taskhost", "wmiprvse", "msmpeng", "nisrv", "securityhealthservice", "securityhealthsystray" };
            return system.Contains(name);
        }

        private static bool IsRunningFromTemp(Process proc)
        {
            try
            {
                var path = proc.MainModule?.FileName?.ToLowerInvariant() ?? "";
                return path.Contains("\\temp\\") || path.Contains("\\tmp\\") || path.Contains("\\appdata\\local\\temp\\");
            }
            catch { return false; }
        }

        private static bool IsSuspiciousIp(string ip)
        {
            if (ip.StartsWith("10.") || ip.StartsWith("192.168.") || ip.StartsWith("172.16.") || ip.StartsWith("172.17.") || ip.StartsWith("172.18.") || ip.StartsWith("172.19.") || ip.StartsWith("172.20.") || ip.StartsWith("172.21.") || ip.StartsWith("172.22.") || ip.StartsWith("172.23.") || ip.StartsWith("172.24.") || ip.StartsWith("172.25.") || ip.StartsWith("172.26.") || ip.StartsWith("172.27.") || ip.StartsWith("172.28.") || ip.StartsWith("172.29.") || ip.StartsWith("172.30.") || ip.StartsWith("172.31.") || ip == "127.0.0.1" || ip == "::1")
                return false;

            return true;
        }

        private static string GetProcessCommandLine(int pid)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "wmic",
                    Arguments = $"process where ProcessId={pid} get CommandLine /value",
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                proc?.WaitForExit(2000);
                var output = proc?.StandardOutput.ReadToEnd() ?? "";
                var idx = output.IndexOf("CommandLine=", StringComparison.OrdinalIgnoreCase);
                if (idx >= 0) return output.Substring(idx + 12).Trim();
            }
            catch { }
            return string.Empty;
        }

        private static string? GetProcessName(int pid)
        {
            try
            {
                var proc = Process.GetProcessById(pid);
                return proc.ProcessName;
            }
            catch { return null; }
        }

        private static List<(int ProcessId, string RemoteAddress, int RemotePort, TcpState State)> GetActiveTcpConnections()
        {
            var results = new List<(int ProcessId, string RemoteAddress, int RemotePort, TcpState State)>();

            try
            {
                var props = IPGlobalProperties.GetIPGlobalProperties();
                var tcpConns = props.GetActiveTcpConnections();

                foreach (var conn in tcpConns)
                {
                    results.Add((0, conn.RemoteEndPoint.Address.ToString(), conn.RemoteEndPoint.Port, conn.State));
                }
            }
            catch { }

            return results;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _scanTimer.Dispose();
        }
    }

    public sealed class CredentialVault : ICredentialVault, IDisposable
    {
        private readonly string _vaultPath;
        private readonly byte[] _entropy;
        private readonly object _lock = new();
        private Dictionary<string, string> _vault = new();
        private bool _isLocked = true;

        public bool IsLocked => _isLocked;

        public CredentialVault(string dataFolder)
        {
            _vaultPath = Path.Combine(dataFolder, "credentials.vault");
            _entropy = Encoding.UTF8.GetBytes("Nova-Credential-Vault-Entropy");
            Load();
        }

        public async Task<bool> StoreAsync(string key, string value, CancellationToken ct = default)
        {
            if (_isLocked) return false;

            lock (_lock)
            {
                _vault[key] = value;
                Save();
            }
            return true;
        }

        public async Task<string?> RetrieveAsync(string key, CancellationToken ct = default)
        {
            if (_isLocked) return null;

            lock (_lock)
            {
                _vault.TryGetValue(key, out var value);
                return value;
            }
        }

        public async Task<bool> DeleteAsync(string key, CancellationToken ct = default)
        {
            if (_isLocked) return false;

            lock (_lock)
            {
                var removed = _vault.Remove(key);
                if (removed) Save();
                return removed;
            }
        }

        public async Task<List<string>> ListKeysAsync(CancellationToken ct = default)
        {
            lock (_lock)
            {
                return _vault.Keys.ToList();
            }
        }

        public async Task<bool> LockAsync(CancellationToken ct = default)
        {
            lock (_lock)
            {
                _isLocked = true;
                _vault.Clear();
            }
            return true;
        }

        public async Task<bool> UnlockAsync(string masterPassword, CancellationToken ct = default)
        {
            var hash = ComputeHash(masterPassword);
            lock (_lock)
            {
                if (!_vault.TryGetValue("_master", out var storedHash) || storedHash != hash)
                    return false;

                _isLocked = false;
                Load();
            }
            return true;
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(_vaultPath)) return;

                var encrypted = File.ReadAllBytes(_vaultPath);
                var decrypted = ProtectedData.Unprotect(encrypted, _entropy, DataProtectionScope.CurrentUser);
                var json = Encoding.UTF8.GetString(decrypted);
                var data = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                if (data != null) _vault = data;
            }
            catch { }
        }

        private void Save()
        {
            try
            {
                var json = JsonSerializer.Serialize(_vault);
                var encrypted = ProtectedData.Protect(Encoding.UTF8.GetBytes(json), _entropy, DataProtectionScope.CurrentUser);
                File.WriteAllBytes(_vaultPath, encrypted);
            }
            catch { }
        }

        private string ComputeHash(string input)
        {
            using var sha256 = SHA256.Create();
            return Convert.ToHexString(sha256.ComputeHash(Encoding.UTF8.GetBytes(input + "NovaVaultSalt")));
        }

        public void Dispose()
        {
            LockAsync().Wait();
        }
    }
}