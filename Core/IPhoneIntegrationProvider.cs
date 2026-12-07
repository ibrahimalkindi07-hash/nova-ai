using System.Threading.Tasks;

namespace Nova.Core
{
    /// <summary>
    /// Contract for a future phone/companion-device integration
    /// (notifications, files, calendar, device info). No real device
    /// integration exists yet — this only defines the shape so a real
    /// provider (e.g. an Android companion app) can be dropped in later
    /// without Nova's core changing, the same way IAiProvider lets a new
    /// AI backend plug in without touching the Orchestrator.
    ///
    /// Every capability is gated behind IsConnected, and a real
    /// implementation is expected to only report data the user has
    /// explicitly permitted it to access (see PhoneConfig) — nothing
    /// here assumes a phone is available or that every permission was
    /// granted.
    /// </summary>
    public interface IPhoneIntegrationProvider
    {
        bool IsConnected { get; }

        Task<string> GetNotificationsSummaryAsync();

        Task<string> GetRecentFilesSummaryAsync();

        Task<string> GetUpcomingCalendarSummaryAsync();

        Task<string> GetDeviceInfoAsync();
    }
}
