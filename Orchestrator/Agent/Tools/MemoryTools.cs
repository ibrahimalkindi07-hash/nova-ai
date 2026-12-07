using System;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Core.Agent;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent.Tools
{
    /// <summary>
    /// Records the agent's understanding of the user's currently
    /// active project. The agent uses this so the next "continue
    /// where I left off" doesn't have to rediscover it.
    /// </summary>
    public sealed class ProjectSetCurrentTool : AgentToolBase
    {
        private readonly IMemoryStore _store;
        public ProjectSetCurrentTool(IMemoryStore store)
            : base("project_set_current", "Tell Nova which project is currently active. Parameters: name (string), path (string, optional).", ToolCategory.Memory)
        {
            _store = store;
        }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var name = p.GetString("name");
            if (string.IsNullOrWhiteSpace(name)) return Task.FromResult(ToolResult.Failure("Missing required parameter 'name'."));
            var path = p.GetString("path");
            var tags = new System.Collections.Generic.List<string> { "current-project" };
            if (!string.IsNullOrWhiteSpace(path)) tags.Add("path:" + path);
            var content = string.IsNullOrWhiteSpace(path) ? name : $"{name} (at {path})";
            _store.Remember(MemoryCategory.Project, content, tags);
            return Task.FromResult(ToolResult.Ok($"Current project set to '{name}'."));
        }
    }

    /// <summary>
    /// Returns the agent's current project context — both the
    /// user-set "current project" memory and any recently-remembered
    /// project-related facts. Lets the agent resume work without
    /// re-asking the user.
    /// </summary>
    public sealed class ProjectGetCurrentTool : AgentToolBase
    {
        private readonly IRelevantMemoryRetriever _retriever;
        public ProjectGetCurrentTool(IRelevantMemoryRetriever retriever)
            : base("project_get_current", "Get the current project context — the most recent 'current-project' memory and recent project entries. No parameters required.", ToolCategory.Memory)
        {
            _retriever = retriever;
        }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var hits = _retriever.RetrieveRelevant("current project", limit: 8);
            if (hits.Count == 0)
            {
                return Task.FromResult(ToolResult.Ok("No current-project memory recorded yet."));
            }
            var summary = string.Join("\n", hits.Select(h => $"- [{h.Category}] {h.Content}"));
            return Task.FromResult(ToolResult.Ok($"Current project context ({hits.Count} memor{(hits.Count == 1 ? "y" : "ies")}).", summary));
        }
    }

    /// <summary>
    /// Captures a high-level "recent activity" memory — the agent
    /// uses this at the end of a multi-step task to leave a
    /// breadcrumb for next time.
    /// </summary>
    public sealed class RecordActivityTool : AgentToolBase
    {
        private readonly IMemoryStore _store;
        public RecordActivityTool(IMemoryStore store)
            : base("record_activity", "Record a recent-activity note for future sessions. Parameter: note (string).", ToolCategory.Memory)
        {
            _store = store;
        }

        protected override Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var note = p.GetString("note");
            if (string.IsNullOrWhiteSpace(note)) return Task.FromResult(ToolResult.Failure("Missing required parameter 'note'."));
            _store.Remember(MemoryCategory.ConversationContext, note, new System.Collections.Generic.List<string> { "activity" });
            return Task.FromResult(ToolResult.Ok("Activity recorded."));
        }
    }
}
