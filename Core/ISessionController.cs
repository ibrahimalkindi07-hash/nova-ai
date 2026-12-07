using System.Threading.Tasks;

namespace Nova.Core
{
    /// <summary>
    /// Contract for Nova's operating-mode transitions: Active is the
    /// default (NovaStateManager.CurrentState starts there already);
    /// this covers the rest — Sleep, Wake, and Shutdown. Emergency Stop
    /// lives on IAutomationEngine instead, since it stops workflows
    /// specifically rather than changing Nova's overall mode.
    /// </summary>
    public interface ISessionController
    {
        Task<string> SleepAsync();

        Task<string> WakeAsync();

        Task<string> ShutdownAsync();
    }
}
