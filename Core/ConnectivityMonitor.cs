using System;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using Nova.Utilities;

namespace Nova.Core
{
    public sealed class ConnectivityMonitor : IConnectivityMonitor, IDisposable
    {
        private const string PrimaryCheckUrl = "http://www.google.com/generate_204";
        private const string SecondaryCheckUrl = "http://www.microsoft.com";
        private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan DegradedTimeout = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan OfflineTimeout = TimeSpan.FromSeconds(5);

        private readonly HttpClient _httpClient;
        private readonly Timer _timer;
        private ConnectivityState _currentState = ConnectivityState.Unknown;
        private int _consecutiveFailures = 0;
        private int _consecutiveSuccesses = 0;

        public ConnectivityState CurrentState => _currentState;

        public event Action<ConnectivityState> StateChanged;

        public ConnectivityMonitor()
        {
            _httpClient = new HttpClient
            {
                Timeout = OfflineTimeout
            };

            _timer = new Timer(async _ => await CheckAsync(), null, Timeout.Infinite, Timeout.Infinite);
        }

        public async Task<ConnectivityState> CheckAsync(CancellationToken ct = default)
        {
            var newState = await DetermineConnectivityStateAsync(ct);

            if (newState != _currentState)
            {
                var oldState = _currentState;
                _currentState = newState;
                Logger.LogInfo($"Connectivity state changed: {oldState} -> {newState}");
                StateChanged?.Invoke(newState);
            }

            return _currentState;
        }

        private async Task<ConnectivityState> DetermineConnectivityStateAsync(CancellationToken ct)
        {
            if (!NetworkInterface.GetIsNetworkAvailable())
            {
                _consecutiveFailures++;
                _consecutiveSuccesses = 0;
                return ConnectivityState.Offline;
            }

            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(DegradedTimeout);

                var response = await _httpClient.GetAsync(PrimaryCheckUrl, cts.Token);
                if (response.IsSuccessStatusCode)
                {
                    _consecutiveSuccesses++;
                    _consecutiveFailures = 0;

                    if (_consecutiveSuccesses >= 2)
                    {
                        return ConnectivityState.Online;
                    }
                    return ConnectivityState.Recovering;
                }

                _consecutiveFailures++;
                _consecutiveSuccesses = 0;
            }
            catch (OperationCanceledException)
            {
                _consecutiveFailures++;
                _consecutiveSuccesses = 0;
            }
            catch (Exception ex)
            {
                _consecutiveFailures++;
                _consecutiveSuccesses = 0;
                Logger.LogWarning($"Connectivity check failed: {ex.Message}");
            }

            if (_consecutiveFailures >= 3)
            {
                return ConnectivityState.Offline;
            }
            if (_consecutiveFailures >= 1)
            {
                return ConnectivityState.Degraded;
            }

            return ConnectivityState.Recovering;
        }

        public void Start()
        {
            _timer.Change(TimeSpan.Zero, CheckInterval);
            _ = CheckAsync();
        }

        public void Stop()
        {
            _timer.Change(Timeout.Infinite, Timeout.Infinite);
        }

        public void Dispose()
        {
            _timer.Dispose();
            _httpClient.Dispose();
}
}
}