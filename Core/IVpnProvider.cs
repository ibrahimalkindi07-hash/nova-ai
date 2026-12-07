using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nova.Core
{
    public enum VpnConnectionState
    {
        Disconnected,
        Connecting,
        Connected,
        Disconnecting,
        Error
    }

    public sealed class VpnProfile
    {
        public string Name { get; set; } = string.Empty;
        public string ProviderType { get; set; } = string.Empty;
        public Dictionary<string, string> Configuration { get; set; } = new();
        public bool IsDefault { get; set; }
    }

    public sealed class VpnStatus
    {
        public VpnConnectionState State { get; set; }
        public string ProfileName { get; set; } = string.Empty;
        public string ServerName { get; set; } = string.Empty;
        public string PublicIp { get; set; } = string.Empty;
        public DateTime? ConnectedAt { get; set; }
        public string ErrorMessage { get; set; } = string.Empty;
    }

    public interface IVpnProvider : IDisposable
    {
        string ProviderName { get; }
        string ProviderType { get; }
        IReadOnlyList<VpnProfile> GetProfiles();
        Task<VpnStatus> GetStatusAsync(CancellationToken ct = default);
        Task<VpnStatus> ConnectAsync(string profileName, CancellationToken ct = default);
        Task<VpnStatus> DisconnectAsync(CancellationToken ct = default);
        Task<VpnStatus> ReconnectAsync(CancellationToken ct = default);
        event Action<VpnStatus>? StatusChanged;
    }

    public interface IVpnManager
    {
        IReadOnlyList<IVpnProvider> Providers { get; }
        IVpnProvider? GetProvider(string providerType);
        Task<VpnStatus> GetOverallStatusAsync(CancellationToken ct = default);
        Task<VpnStatus> ConnectAsync(string providerType, string profileName, CancellationToken ct = default);
        Task<VpnStatus> DisconnectAsync(CancellationToken ct = default);
        void RegisterProvider(IVpnProvider provider);
        void UnregisterProvider(string providerType);
    }
}