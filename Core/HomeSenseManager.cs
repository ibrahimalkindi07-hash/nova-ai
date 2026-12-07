using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nova.Utilities;

namespace Nova.Core
{
    public sealed class MockHomeSenseProvider : IHomeSenseProvider
    {
        public string ProviderName => "Mock HomeSense";
        public HomeSenseDeviceType SupportedDeviceType => HomeSenseDeviceType.WiFiCSISensor;

        public event Action<OccupancyData>? OccupancyChanged;
        public event Action<MovementEvent>? MovementDetected;
        public event Action<EnvironmentalReading>? EnvironmentChanged;
        public event Action<HomeSenseDevice>? DeviceStatusChanged;

        private readonly ConcurrentDictionary<string, HomeSenseDevice> _devices = new();
        private readonly Random _random = new();
        private readonly Timer? _simulationTimer;

        public MockHomeSenseProvider()
        {
            // Pre-populate with mock devices
            var rooms = new[] { "Living Room", "Bedroom", "Kitchen", "Office", "Bathroom" };
            for (int i = 0; i < rooms.Length; i++)
            {
                var device = new HomeSenseDevice
                {
                    Id = $"mock-csi-{i}",
                    Name = $"CSI Sensor - {rooms[i]}",
                    Type = HomeSenseDeviceType.WiFiCSISensor,
                    Location = rooms[i],
                    IsOnline = true,
                    LastSeen = DateTime.UtcNow,
                    FirmwareVersion = "1.0.0"
                };
                _devices[device.Id] = device;
            }

            _simulationTimer = new Timer(_ => SimulateData(), null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10));
        }

        public async Task<List<HomeSenseDevice>> DiscoverDevicesAsync(CancellationToken ct = default)
        {
            await Task.Delay(500, ct);
            return _devices.Values.ToList();
        }

        public async Task<bool> ConnectDeviceAsync(string deviceId, CancellationToken ct = default)
        {
            if (_devices.TryGetValue(deviceId, out var device))
            {
                device.IsOnline = true;
                device.LastSeen = DateTime.UtcNow;
                DeviceStatusChanged?.Invoke(device);
                return true;
            }
            return false;
        }

        public async Task<bool> DisconnectDeviceAsync(string deviceId, CancellationToken ct = default)
        {
            if (_devices.TryGetValue(deviceId, out var device))
            {
                device.IsOnline = false;
                DeviceStatusChanged?.Invoke(device);
                return true;
            }
            return false;
        }

        public async Task<OccupancyData?> GetOccupancyAsync(string roomId, CancellationToken ct = default)
        {
            var device = _devices.Values.FirstOrDefault(d => d.Location.Equals(roomId, StringComparison.OrdinalIgnoreCase));
            if (device == null) return null;

            return new OccupancyData
            {
                RoomId = roomId,
                RoomName = roomId,
                OccupantCount = _random.Next(0, 3),
                Confidence = 0.7 + _random.NextDouble() * 0.3,
                Timestamp = DateTime.UtcNow
            };
        }

        public async Task<EnvironmentalReading?> GetEnvironmentAsync(string roomId, CancellationToken ct = default)
        {
            return new EnvironmentalReading
            {
                RoomId = roomId,
                TemperatureC = 20 + _random.NextDouble() * 5,
                HumidityPercent = 40 + _random.NextDouble() * 20,
                PressureHPa = 1013 + _random.NextDouble() * 10,
                CO2Ppm = 400 + _random.NextDouble() * 600,
                VOCIndex = _random.NextDouble() * 100,
                Timestamp = DateTime.UtcNow
            };
        }

        private void SimulateData()
        {
            foreach (var device in _devices.Values.Where(d => d.IsOnline))
            {
                var occupancy = new OccupancyData
                {
                    RoomId = device.Location,
                    RoomName = device.Location,
                    OccupantCount = _random.Next(0, 3),
                    Confidence = 0.7 + _random.NextDouble() * 0.3,
                    Timestamp = DateTime.UtcNow
                };
                OccupancyChanged?.Invoke(occupancy);

                var env = new EnvironmentalReading
                {
                    RoomId = device.Location,
                    TemperatureC = 20 + _random.NextDouble() * 5,
                    HumidityPercent = 40 + _random.NextDouble() * 20,
                    PressureHPa = 1013 + _random.NextDouble() * 10,
                    CO2Ppm = 400 + _random.NextDouble() * 600,
                    VOCIndex = _random.NextDouble() * 100,
                    Timestamp = DateTime.UtcNow
                };
                EnvironmentChanged?.Invoke(env);
            }
        }
    }

    public sealed class HomeSenseManager : IHomeSenseManager, IDisposable
    {
        private readonly ConcurrentDictionary<string, IHomeSenseProvider> _providers = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, HomeSenseDevice> _devices = new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<IHomeSenseProvider> Providers => _providers.Values.ToList();
        public IReadOnlyList<HomeSenseDevice> AllDevices => _devices.Values.ToList();

        public event Action<OccupancyData>? OccupancyUpdated;
        public event Action<MovementEvent>? MovementDetected;
        public event Action<EnvironmentalReading>? EnvironmentUpdated;

        public void RegisterProvider(IHomeSenseProvider provider)
        {
            if (provider == null) throw new ArgumentNullException(nameof(provider));
            _providers[provider.ProviderName] = provider;

            provider.OccupancyChanged += OnOccupancyChanged;
            provider.MovementDetected += OnMovementDetected;
            provider.EnvironmentChanged += OnEnvironmentChanged;
            provider.DeviceStatusChanged += OnDeviceStatusChanged;
        }

        public async Task UnregisterProviderAsync(string providerName)
        {
            if (_providers.TryRemove(providerName, out var provider))
            {
                provider.OccupancyChanged -= OnOccupancyChanged;
                provider.MovementDetected -= OnMovementDetected;
                provider.EnvironmentChanged -= OnEnvironmentChanged;
                provider.DeviceStatusChanged -= OnDeviceStatusChanged;

                try
                {
                    var devices = await provider.DiscoverDevicesAsync(CancellationToken.None);
                    foreach (var device in devices)
                    {
                        _devices.TryRemove(device.Id, out _);
                    }
                }
                catch { }
            }
        }

        public async Task<IReadOnlyList<HomeSenseDevice>> DiscoverAllAsync(CancellationToken ct = default)
        {
            var allDevices = new List<HomeSenseDevice>();

            foreach (var provider in _providers.Values)
            {
                try
                {
                    var devices = await provider.DiscoverDevicesAsync(ct);
                    foreach (var device in devices)
                    {
                        _devices[device.Id] = device;
                        allDevices.Add(device);
                    }
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, $"HomeSenseManager.DiscoverAllAsync({provider.ProviderName})");
                }
            }

            return allDevices;
        }

        public async Task<bool> RegisterDeviceAsync(string providerName, HomeSenseDevice device, CancellationToken ct = default)
        {
            if (!_providers.TryGetValue(providerName, out var provider))
                return false;

            var connected = await provider.ConnectDeviceAsync(device.Id, ct);
            if (connected)
            {
                _devices[device.Id] = device;
            }
            return connected;
        }

        public async Task<bool> UnregisterDeviceAsync(string deviceId, CancellationToken ct = default)
        {
            if (_devices.TryGetValue(deviceId, out var device))
            {
                foreach (var provider in _providers.Values)
                {
                    try
                    {
                        await provider.DisconnectDeviceAsync(deviceId, ct);
                    }
                    catch { }
                }
                _devices.TryRemove(deviceId, out _);
                return true;
            }
            return false;
        }

        public async Task<OccupancyData?> GetRoomOccupancyAsync(string roomId, CancellationToken ct = default)
        {
            var provider = _providers.Values.FirstOrDefault();
            if (provider == null) return null;

            return await provider.GetOccupancyAsync(roomId, ct);
        }

        public async Task<EnvironmentalReading?> GetRoomEnvironmentAsync(string roomId, CancellationToken ct = default)
        {
            var provider = _providers.Values.FirstOrDefault();
            if (provider == null) return null;

            return await provider.GetEnvironmentAsync(roomId, ct);
        }

        public async Task<IReadOnlyList<OccupancyData>> GetAllOccupancyAsync(CancellationToken ct = default)
        {
            var results = new List<OccupancyData>();
            var provider = _providers.Values.FirstOrDefault();
            if (provider == null) return results;

            foreach (var device in _devices.Values.Where(d => d.IsOnline))
            {
                try
                {
                    var occ = await provider.GetOccupancyAsync(device.Location, ct);
                    if (occ != null) results.Add(occ);
                }
                catch { }
            }

            return results;
        }

        private void OnOccupancyChanged(OccupancyData data)
        {
            OccupancyUpdated?.Invoke(data);
        }

        private void OnMovementDetected(MovementEvent evt)
        {
            MovementDetected?.Invoke(evt);
        }

        private void OnEnvironmentChanged(EnvironmentalReading reading)
        {
            EnvironmentUpdated?.Invoke(reading);
        }

        private void OnDeviceStatusChanged(HomeSenseDevice device)
        {
            _devices[device.Id] = device;
        }

        public void Dispose()
        {
            foreach (var provider in _providers.Values)
            {
                provider.OccupancyChanged -= OnOccupancyChanged;
                provider.MovementDetected -= OnMovementDetected;
                provider.EnvironmentChanged -= OnEnvironmentChanged;
                provider.DeviceStatusChanged -= OnDeviceStatusChanged;
            }
            _providers.Clear();
            _devices.Clear();
        }
    }
}