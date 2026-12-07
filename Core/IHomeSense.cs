using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nova.Core
{
    public enum HomeSenseDeviceType
    {
        WiFiCSISensor,
        UWBAnchor,
        BLEBeacon,
        MMWaveRadar,
        Camera,
        EnvironmentalSensor
    }

    public sealed class HomeSenseDevice
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Name { get; set; } = string.Empty;
        public HomeSenseDeviceType Type { get; set; }
        public string Location { get; set; } = string.Empty; // Room name
        public Dictionary<string, string> Configuration { get; set; } = new();
        public bool IsOnline { get; set; }
        public DateTime LastSeen { get; set; }
        public string FirmwareVersion { get; set; } = string.Empty;
    }

    public sealed class OccupancyData
    {
        public string RoomId { get; set; } = string.Empty;
        public string RoomName { get; set; } = string.Empty;
        public int OccupantCount { get; set; }
        public double Confidence { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
        public Dictionary<string, object> RawData { get; set; } = new();
    }

    public sealed class MovementEvent
    {
        public string FromRoom { get; set; } = string.Empty;
        public string ToRoom { get; set; } = string.Empty;
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
        public double Confidence { get; set; }
    }

    public sealed class EnvironmentalReading
    {
        public string RoomId { get; set; } = string.Empty;
        public double TemperatureC { get; set; }
        public double HumidityPercent { get; set; }
        public double PressureHPa { get; set; }
        public double CO2Ppm { get; set; }
        public double VOCIndex { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }

    public interface IHomeSenseProvider
    {
        string ProviderName { get; }
        HomeSenseDeviceType SupportedDeviceType { get; }
        Task<List<HomeSenseDevice>> DiscoverDevicesAsync(CancellationToken ct = default);
        Task<bool> ConnectDeviceAsync(string deviceId, CancellationToken ct = default);
        Task<bool> DisconnectDeviceAsync(string deviceId, CancellationToken ct = default);
        Task<OccupancyData?> GetOccupancyAsync(string roomId, CancellationToken ct = default);
        Task<EnvironmentalReading?> GetEnvironmentAsync(string roomId, CancellationToken ct = default);
        event Action<OccupancyData> OccupancyChanged;
        event Action<MovementEvent> MovementDetected;
        event Action<EnvironmentalReading> EnvironmentChanged;
        event Action<HomeSenseDevice> DeviceStatusChanged;
    }

    public interface IHomeSenseManager
    {
        IReadOnlyList<IHomeSenseProvider> Providers { get; }
        IReadOnlyList<HomeSenseDevice> AllDevices { get; }
        Task<IReadOnlyList<HomeSenseDevice>> DiscoverAllAsync(CancellationToken ct = default);
        void RegisterProvider(IHomeSenseProvider provider);
        Task UnregisterProviderAsync(string providerName);
        Task<bool> RegisterDeviceAsync(string providerName, HomeSenseDevice device, CancellationToken ct = default);
        Task<bool> UnregisterDeviceAsync(string deviceId, CancellationToken ct = default);
        Task<OccupancyData?> GetRoomOccupancyAsync(string roomId, CancellationToken ct = default);
        Task<EnvironmentalReading?> GetRoomEnvironmentAsync(string roomId, CancellationToken ct = default);
        Task<IReadOnlyList<OccupancyData>> GetAllOccupancyAsync(CancellationToken ct = default);
        event Action<OccupancyData> OccupancyUpdated;
        event Action<MovementEvent> MovementDetected;
        event Action<EnvironmentalReading> EnvironmentUpdated;
    }

    public sealed class HomeSenseConfig
    {
        public bool Enabled { get; set; } = false;
        public string DataFolder { get; set; } = string.Empty;
        public Dictionary<string, Dictionary<string, string>> ProviderConfigs { get; set; } = new();
        public Dictionary<string, string> RoomMapping { get; set; } = new(); // deviceId -> roomName
        public bool PrivacyMode { get; set; } = true; // When true, no raw data stored, only aggregated
        public int DataRetentionDays { get; set; } = 30;
    }
}