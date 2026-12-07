namespace Nova.Core
{
    public enum ConnectivityState
    {
        Unknown,
        Online,
        Degraded,
        Offline,
        Recovering
    }

    public interface IConnectivityMonitor
    {
        ConnectivityState CurrentState { get; }
        event Action<ConnectivityState> StateChanged;
        Task<ConnectivityState> CheckAsync(CancellationToken ct = default);
        void Start();
        void Stop();
    }

    public interface IOfflineCore
    {
        bool IsOfflineMode { get; }
        Task<string> HandleOfflineRequestAsync(string userInput, CancellationToken ct = default);
        IEnumerable<string> GetAvailableOfflineCapabilities();
    }
}