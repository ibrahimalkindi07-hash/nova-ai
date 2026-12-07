using System;
using System.Threading.Tasks;

namespace Nova.Core
{
    /// <summary>
    /// Reusable "confirm before you act" gate for anything sensitive or
    /// destructive, so no individual handler — and no future Automation
    /// workflow — has to build its own confirmation flow. A handler just
    /// sets IWindowsCommandHandler.RequiresConfirmation = true; the
    /// caller (e.g. PcCommandHandler) asks this gate to hold the action
    /// instead of running it immediately, and NovaOrchestrator checks
    /// this gate first on every subsequent turn to see if that turn
    /// resolves it.
    ///
    /// Nova has one ongoing conversation (voice + Chat Bar combined), so
    /// at most one confirmation is ever pending at a time.
    /// </summary>
    public interface IConfirmationGate
    {
        /// <summary>
        /// Registers a pending action and returns the message to show
        /// the user asking them to confirm it. The action itself is not
        /// run yet — only TryResolveAsync can run it, and only on an
        /// explicit "yes".
        /// </summary>
        string RequestConfirmation(string actionSummary, Func<Task<WindowsActionResult>> pendingAction);

        /// <summary>
        /// Checks whether userInput resolves a pending confirmation
        /// (confirms it, cancels it, or lets it expire). Returns
        /// Handled = false when there is no pending confirmation, or
        /// when it just expired, so the caller should process userInput
        /// normally in that case.
        /// </summary>
        Task<(bool Handled, string? ResultMessage)> TryResolveAsync(string userInput);
    }
}
