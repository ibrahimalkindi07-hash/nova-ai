using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Nova.Utilities;

namespace Nova.Core
{
    public sealed class WindowsVpnProvider : IVpnProvider, IDisposable
    {
        public string ProviderName => "Windows Built-in VPN";
        public string ProviderType => "Windows";

        public event Action<VpnStatus>? StatusChanged;

        private readonly Timer _pollTimer;
        private VpnStatus _lastStatus = new VpnStatus { State = VpnConnectionState.Disconnected };
        private readonly object _lock = new object();

        public WindowsVpnProvider()
        {
            _pollTimer = new Timer(async _ => await PollStatusAsync(), null, Timeout.Infinite, Timeout.Infinite);
        }

        public IReadOnlyList<VpnProfile> GetProfiles()
        {
            var profiles = new List<VpnProfile>();

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-Command \"Get-VpnConnection | Select-Object Name, ServerAddress, AuthenticationMethod, EncryptionLevel, TunnelType | ConvertTo-Json\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var proc = Process.Start(psi);
                if (proc == null) return profiles;

                var output = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit();

                if (!string.IsNullOrWhiteSpace(output))
                {
                    var json = System.Text.Json.JsonSerializer.Deserialize<List<Dictionary<string, object>>>(output);
                    if (json != null)
                    {
                        foreach (var item in json)
                        {
                            profiles.Add(new VpnProfile
                            {
                                Name = item.GetValueOrDefault("Name")?.ToString() ?? string.Empty,
                                ProviderType = "Windows",
                                Configuration = new Dictionary<string, string>
                                {
                                    ["ServerAddress"] = item.GetValueOrDefault("ServerAddress")?.ToString() ?? string.Empty,
                                    ["AuthenticationMethod"] = item.GetValueOrDefault("AuthenticationMethod")?.ToString() ?? string.Empty,
                                    ["EncryptionLevel"] = item.GetValueOrDefault("EncryptionLevel")?.ToString() ?? string.Empty,
                                    ["TunnelType"] = item.GetValueOrDefault("TunnelType")?.ToString() ?? string.Empty
                                }
                            });
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "WindowsVpnProvider GetProfiles");
            }

            return profiles;
        }

        public async Task<VpnStatus> GetStatusAsync(CancellationToken ct = default)
        {
            return await Task.Run(() => PollStatusInternal(), ct);
        }

        public async Task<VpnStatus> ConnectAsync(string profileName, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(profileName))
                return new VpnStatus { State = VpnConnectionState.Error, ErrorMessage = "Profile name required." };

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "rasdial.exe",
                    Arguments = $"\"{profileName}\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var proc = Process.Start(psi);
                if (proc == null)
                    return new VpnStatus { State = VpnConnectionState.Error, ErrorMessage = "Failed to start rasdial." };

                await proc.WaitForExitAsync(ct);
                var output = proc.StandardOutput.ReadToEnd();
                var error = proc.StandardError.ReadToEnd();

                if (proc.ExitCode == 0)
                {
                    await Task.Delay(1000, ct);
                    var status = await GetStatusAsync(ct);
                    status.ProfileName = profileName;
                    return status;
                }

                return new VpnStatus
                {
                    State = VpnConnectionState.Error,
                    ProfileName = profileName,
                    ErrorMessage = string.IsNullOrWhiteSpace(error) ? output : error
                };
            }
            catch (OperationCanceledException)
            {
                return new VpnStatus { State = VpnConnectionState.Error, ErrorMessage = "Connection cancelled." };
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, $"WindowsVpnProvider ConnectAsync({profileName})");
                return new VpnStatus { State = VpnConnectionState.Error, ErrorMessage = ex.Message };
            }
        }

        public async Task<VpnStatus> DisconnectAsync(CancellationToken ct = default)
        {
            try
            {
                var currentStatus = await GetStatusAsync(ct);
                if (currentStatus.State == VpnConnectionState.Disconnected)
                    return currentStatus;

                var psi = new ProcessStartInfo
                {
                    FileName = "rasdial.exe",
                    Arguments = $"\"{currentStatus.ProfileName}\" /disconnect",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var proc = Process.Start(psi);
                if (proc == null)
                    return new VpnStatus { State = VpnConnectionState.Error, ErrorMessage = "Failed to start rasdial." };

                await proc.WaitForExitAsync(ct);

                await Task.Delay(1000, ct);
                return await GetStatusAsync(ct);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "WindowsVpnProvider DisconnectAsync");
                return new VpnStatus { State = VpnConnectionState.Error, ErrorMessage = ex.Message };
            }
        }

        public async Task<VpnStatus> ReconnectAsync(CancellationToken ct = default)
        {
            var current = await GetStatusAsync(ct);
            if (current.State == VpnConnectionState.Connected && !string.IsNullOrWhiteSpace(current.ProfileName))
            {
                await DisconnectAsync(ct);
                await Task.Delay(2000, ct);
                return await ConnectAsync(current.ProfileName, ct);
            }
            return new VpnStatus { State = VpnConnectionState.Error, ErrorMessage = "No active VPN to reconnect." };
        }

        public void StartPolling(TimeSpan? interval = null)
        {
            _pollTimer.Change(TimeSpan.Zero, interval ?? TimeSpan.FromSeconds(15));
        }

        public void StopPolling()
        {
            _pollTimer.Change(Timeout.Infinite, Timeout.Infinite);
        }

        private async Task<VpnStatus> PollStatusAsync()
        {
            var status = PollStatusInternal();
            lock (_lock)
            {
                if (status.State != _lastStatus.State ||
                    status.ServerName != _lastStatus.ServerName ||
                    status.PublicIp != _lastStatus.PublicIp)
                {
                    _lastStatus = status;
                    StatusChanged?.Invoke(status);
                }
            }
            return status;
        }

        private VpnStatus PollStatusInternal()
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-Command \"Get-VpnConnection | Where-Object {$_.ConnectionStatus -eq 'Connected'} | Select-Object Name, ServerAddress | ConvertTo-Json\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var proc = Process.Start(psi);
                if (proc == null)
                    return new VpnStatus { State = VpnConnectionState.Disconnected };

                var output = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit();

                if (!string.IsNullOrWhiteSpace(output) && output.Trim() != "null")
                {
                    var json = System.Text.Json.JsonSerializer.Deserialize<List<Dictionary<string, object>>>(output);
                    if (json != null && json.Count > 0)
                    {
                        var vpn = json[0];
                        return new VpnStatus
                        {
                            State = VpnConnectionState.Connected,
                            ProfileName = vpn.GetValueOrDefault("Name")?.ToString() ?? string.Empty,
                            ServerName = vpn.GetValueOrDefault("ServerAddress")?.ToString() ?? string.Empty,
                            ConnectedAt = DateTime.Now
                        };
                    }
                }

                return new VpnStatus { State = VpnConnectionState.Disconnected };
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "WindowsVpnProvider PollStatusInternal");
                return new VpnStatus { State = VpnConnectionState.Error, ErrorMessage = ex.Message };
            }
        }

        public void Dispose()
        {
            _pollTimer.Dispose();
        }
    }

    public sealed class VpnManager : IVpnManager
    {
        private readonly Dictionary<string, IVpnProvider> _providers = new(StringComparer.OrdinalIgnoreCase);
        private readonly object _lock = new object();

        public IReadOnlyList<IVpnProvider> Providers
        {
            get { lock (_lock) return _providers.Values.ToList(); }
        }

        public IVpnProvider? GetProvider(string providerType)
        {
            lock (_lock)
            {
                _providers.TryGetValue(providerType, out var provider);
                return provider;
            }
        }

        public void RegisterProvider(IVpnProvider provider)
        {
            if (provider == null) throw new ArgumentNullException(nameof(provider));
            lock (_lock)
            {
                _providers[provider.ProviderType] = provider;
            }
        }

        public void UnregisterProvider(string providerType)
        {
            lock (_lock)
            {
                if (_providers.TryGetValue(providerType, out var provider))
                {
                    provider.StatusChanged -= OnProviderStatusChanged;
                    _providers.Remove(providerType);
                }
            }
        }

        public async Task<VpnStatus> GetOverallStatusAsync(CancellationToken ct = default)
        {
            var providers = Providers;
            foreach (var provider in providers)
            {
                var status = await provider.GetStatusAsync(ct);
                if (status.State == VpnConnectionState.Connected)
                    return status;
            }
            return new VpnStatus { State = VpnConnectionState.Disconnected };
        }

        public async Task<VpnStatus> ConnectAsync(string providerType, string profileName, CancellationToken ct = default)
        {
            var provider = GetProvider(providerType);
            if (provider == null)
                return new VpnStatus { State = VpnConnectionState.Error, ErrorMessage = $"Provider '{providerType}' not found." };

            return await provider.ConnectAsync(profileName, ct);
        }

        public async Task<VpnStatus> DisconnectAsync(CancellationToken ct = default)
        {
            var providers = Providers;
            foreach (var provider in providers)
            {
                var status = await provider.GetStatusAsync(ct);
                if (status.State == VpnConnectionState.Connected)
                {
                    return await provider.DisconnectAsync(ct);
                }
            }
            return new VpnStatus { State = VpnConnectionState.Disconnected };
        }

        private void OnProviderStatusChanged(VpnStatus status)
        {
        }
    }
}