using System.Threading.Tasks;

namespace Nova.Core
{
    /// <summary>
    /// Contract for Nova's automation engine: running named, multi-step
    /// workflows built from Nova's existing local commands, and
    /// stopping whatever is currently running on request (Emergency
    /// Stop). Emergency Stop only ever cancels work in progress — it
    /// never deletes, resets, or kills Nova itself.
    /// </summary>
    public interface IAutomationEngine
    {
        bool IsRunning { get; }

        /// <summary>
        /// Parses and handles one automation-category request: starting
        /// a named workflow, or an emergency-stop phrase. Mirrors how
        /// every WindowsControl handler parses its own argumentText —
        /// the caller doesn't need to know the phrasing rules.
        /// </summary>
        Task<string> HandleAutomationRequestAsync(string userInput);

        /// <summary>Cancels whatever workflow is currently running, if any.</summary>
        string EmergencyStop();

        /// <summary>
        /// Completes once the current workflow (if any) finishes or is
        /// stopped. Used by session control so "go to sleep" can let an
        /// already-running workflow finish first instead of yanking it.
        /// </summary>
        Task WaitForCurrentWorkflowToFinishAsync();
    }
}
