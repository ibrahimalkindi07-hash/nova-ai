using System.Threading.Tasks;
using Nova.Core;

namespace Nova.Phone
{
    /// <summary>
    /// Default IPhoneIntegrationProvider until a real one (e.g. an
    /// Android companion app) is connected and paired. Always reports
    /// "not connected" rather than fabricating or guessing at data —
    /// this is the safe default, not a demo data source, and it's what
    /// keeps phone integration truthfully unimplemented rather than
    /// silently fake.
    /// </summary>
    public class UnavailablePhoneIntegrationProvider : IPhoneIntegrationProvider
    {
        private const string NotConnectedMessage = "No phone is connected yet.";

        public bool IsConnected => false;

        public Task<string> GetNotificationsSummaryAsync() => Task.FromResult(NotConnectedMessage);

        public Task<string> GetRecentFilesSummaryAsync() => Task.FromResult(NotConnectedMessage);

        public Task<string> GetUpcomingCalendarSummaryAsync() => Task.FromResult(NotConnectedMessage);

        public Task<string> GetDeviceInfoAsync() => Task.FromResult(NotConnectedMessage);
    }
}
