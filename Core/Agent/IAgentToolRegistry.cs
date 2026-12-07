using System.Collections.Generic;

namespace Nova.Core.Agent
{
    /// <summary>
    /// The single source of truth for "what tools can the agent
    /// call right now?" Built once at startup from the live
    /// configuration (what providers / handlers are wired in, what
    /// features are enabled), and consulted by the planner when
    /// generating a plan.
    ///
    /// A new tool is one <see cref="Register"/> call; the agent
    /// loop, the planner, and every other tool stay untouched.
    /// </summary>
    public interface IAgentToolRegistry
    {
        IReadOnlyList<IAgentTool> All { get; }
        IReadOnlyList<IAgentTool> Available { get; }

        void Register(IAgentTool tool);
        void Unregister(string name);

        IAgentTool? Find(string name);

        /// <summary>
        /// Returns a list of tools formatted for inclusion in the
        /// planner's prompt — just name + category + description,
        /// not the implementations, so the prompt is compact and
        /// doesn't leak code.
        /// </summary>
        string DescribeForPlanner();
    }
}
