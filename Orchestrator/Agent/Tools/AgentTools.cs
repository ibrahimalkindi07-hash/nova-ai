using System.Threading;
using System.Threading.Tasks;
using Nova.Core.Agent;

namespace Nova.Orchestrator.Agent.Tools
{
    /// <summary>
    /// Common base for Nova's agent tools — captures the name /
    /// description / category / confirmation / timeout in one
    /// place so each concrete tool only has to implement
    /// <see cref="ExecuteCoreAsync"/>.
    /// </summary>
    public abstract class AgentToolBase : IAgentTool
    {
        protected AgentToolBase(string name, string description, ToolCategory category, bool requiresConfirmation = false, int timeoutMs = 30_000, TaskResourceRequirements? resourceRequirements = null)
        {
            Name = name;
            Description = description;
            Category = category;
            RequiresConfirmation = requiresConfirmation;
            TimeoutMs = timeoutMs;
            ResourceRequirements = resourceRequirements ?? new TaskResourceRequirements();
        }

        public string Name { get; }
        public string Description { get; }
        public ToolCategory Category { get; }
        public bool RequiresConfirmation { get; }
        public int TimeoutMs { get; }
        public TaskResourceRequirements ResourceRequirements { get; }

        public Task<ToolResult> ExecuteAsync(ToolParameters parameters, CancellationToken cancellationToken)
        {
            // Sub-classes implement ExecuteCoreAsync; the base just
            // forwards. Returning a Task here (rather than async
            // virtual) keeps the call sites a single line.
            return ExecuteCoreAsync(parameters, cancellationToken);
        }

        protected abstract Task<ToolResult> ExecuteCoreAsync(ToolParameters parameters, CancellationToken cancellationToken);
    }
}
