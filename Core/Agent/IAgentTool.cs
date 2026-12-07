using System.Threading;
using System.Threading.Tasks;

namespace Nova.Core.Agent
{
    /// <summary>
    /// The unit of action an agent can take. Every existing Nova
    /// capability that should be reachable from the agent loop is
    /// wrapped in one of these (see <c>ToolRegistry</c> for the
    /// concrete list). A tool is identified by a stable
    /// snake_case name (e.g. <c>windows_open_app</c>), categorized
    /// (Windows / FileSystem / etc.), and described in plain
    /// English — the planner reads the name + description to decide
    /// which tool fits a given step.
    ///
    /// Tools must be safe-by-default. A tool that performs a
    /// destructive action should expose
    /// <see cref="RequiresConfirmation"/> = true and the agent loop
    /// will route the call through <c>IConfirmationGate</c> before
    /// executing.
    /// </summary>
    public interface IAgentTool
    {
        /// <summary>Stable, snake_case name used in plans (e.g. "windows_open_app").</summary>
        string Name { get; }

        /// <summary>One-line description used in the planner's prompt.</summary>
        string Description { get; }

        /// <summary>Used to bias the planner and for the UI's "current category" indicator.</summary>
        ToolCategory Category { get; }

        /// <summary>Whether this tool's effects are reversible.</summary>
        bool RequiresConfirmation { get; }

        /// <summary>
        /// Per-tool timeout in milliseconds. The agent loop enforces
        /// this — the tool itself doesn't need to handle it (though
        /// it can). Default 30s.
        /// </summary>
        int TimeoutMs => 30_000;

        /// <summary>
        /// Resources this tool requires for conflict detection in parallel execution.
        /// </summary>
        TaskResourceRequirements ResourceRequirements { get; }

        /// <summary>
        /// Runs the tool. <paramref name="ct"/> comes from the
        /// agent's overall task budget; tools should respect it.
        /// </summary>
        Task<ToolResult> ExecuteAsync(ToolParameters parameters, CancellationToken cancellationToken);
    }
}
