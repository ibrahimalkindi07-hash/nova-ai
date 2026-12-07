using System.Threading;
using System.Threading.Tasks;

namespace Nova.Core.Agent
{
    /// <summary>
    /// The agent itself. Takes a natural-language objective, plans
    /// it, runs the plan, observes / verifies each step, recovers
    /// from failures, and returns a final user-facing reply.
    ///
    /// The chat bar and the voice pipeline both go through here —
    /// there's no separate "agent mode" vs "chat mode". Nova is
    /// always the agent; the planner just decides how many steps
    /// the answer takes.
    /// </summary>
    public interface IAgent
    {
        /// <summary>The most recent (or in-flight) task state. Updated live so the UI can observe.</summary>
        AgentTaskState CurrentState { get; }

        /// <summary>
        /// Run <paramref name="objective"/> end-to-end. Returns
        /// when the plan is complete (or the budget is exhausted, or
        /// the user cancels). The final string is a concise
        /// user-facing reply — never raw chain-of-thought.
        /// </summary>
        Task<string> RunAsync(string objective, CancellationToken cancellationToken);
    }
}
