using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nova.Core.Agent
{
    /// <summary>
    /// Generates an <see cref="AgentPlan"/> from a natural-language
    /// objective plus the available tools and any relevant memory
    /// the user wants pulled in. Implemented by <c>AgentPlanner</c>,
    /// which calls the AI router to get a real model to do the
    /// planning — no hand-written plan templates, no fixed
    /// intents-to-plans mapping.
    /// </summary>
    public interface IPlanner
    {
        /// <summary>
        /// Build the initial plan for <paramref name="objective"/>.
        /// The planner uses the supplied <paramref name="availableTools"/>
        /// to constrain itself to tools the agent can actually call.
        /// <paramref name="relevantMemories"/> is plain text the
        /// planner should factor into the plan when relevant.
        /// </summary>
        Task<AgentPlan> CreatePlanAsync(
            string objective,
            IReadOnlyList<IAgentTool> availableTools,
            IReadOnlyList<string> relevantMemories,
            CancellationToken cancellationToken);
    }
}
