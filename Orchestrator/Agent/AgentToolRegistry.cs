using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Nova.Core.Agent;

namespace Nova.Orchestrator.Agent
{
    /// <summary>
    /// Concrete <see cref="IAgentToolRegistry"/>. Built up at startup
    /// from the live configuration: which AI providers are wired in,
    /// which subsystems are enabled, etc. The planner reads
    /// <see cref="DescribeForPlanner"/> to know what tools it can
    /// pick from.
    /// </summary>
    public class AgentToolRegistry : IAgentToolRegistry
    {
        private readonly Dictionary<string, IAgentTool> _tools = new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<IAgentTool> All => _tools.Values.ToList();

        public IReadOnlyList<IAgentTool> Available =>
            _tools.Values.Where(t => IsToolReady(t)).ToList();

        public void Register(IAgentTool tool)
        {
            if (tool == null) throw new ArgumentNullException(nameof(tool));
            if (string.IsNullOrWhiteSpace(tool.Name)) throw new ArgumentException("Tool name cannot be empty.", nameof(tool));
            _tools[tool.Name] = tool;
        }

        public void Unregister(string name) => _tools.Remove(name);

        public IAgentTool? Find(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            _tools.TryGetValue(name, out var t);
            return t;
        }

        public string DescribeForPlanner()
        {
            var sb = new StringBuilder();
            var available = Available;
            if (available.Count == 0)
            {
                sb.AppendLine("(no tools available right now)");
                return sb.ToString();
            }

            foreach (var tool in available.OrderBy(t => t.Category).ThenBy(t => t.Name))
            {
                sb.Append("- ");
                sb.Append(tool.Name);
                sb.Append("  [");
                sb.Append(tool.Category.ToString().ToLowerInvariant());
                sb.Append(']');
                if (tool.RequiresConfirmation) sb.Append(" [confirmation required]");
                sb.Append(": ");
                sb.AppendLine(tool.Description);
            }
            return sb.ToString();
        }

        /// <summary>
        /// A tool is "ready" if its own runtime dependencies are
        /// configured. Default: just always ready. Subclasses /
        /// specific tool implementations can override
        /// <see cref="IAgentTool"/>'s contract via duck-typing later
        /// if needed; for now this is the simple list-everything
        /// path because the planner prompt is more useful when it
        /// knows about every available capability, even ones the
        /// runtime might temporarily skip.
        /// </summary>
        private static bool IsToolReady(IAgentTool tool) => true;
    }
}
