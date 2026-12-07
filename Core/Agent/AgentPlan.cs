using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Nova.Core.Agent
{
    /// <summary>
    /// The lifecycle of a single plan step.
    /// </summary>
    public enum StepStatus
    {
        /// <summary>Not yet attempted.</summary>
        Pending,

        /// <summary>Currently executing (or awaiting a confirmation reply).</summary>
        Running,

        /// <summary>Tool returned success and the agent is satisfied with the result.</summary>
        Completed,

        /// <summary>Tool returned success but the verifier isn't confident — the agent may re-try or move on.</summary>
        CompletedWithDoubt,

        /// <summary>Tool returned failure / threw an exception. Will be retried up to MaxAttempts before being marked Failed.</summary>
        Retry,

        /// <summary>Tool returned failure MaxAttempts times; the agent will replan around it.</summary>
        Failed,

        /// <summary>Explicitly skipped by the agent (e.g. the verifier decided a later step subsumed this one).</summary>
        Skipped
    }

    /// <summary>
    /// One step in an <see cref="AgentPlan"/>. A step says "use tool
    /// X with parameters Y; expect observation Z." The agent
    /// doesn't trust AI-generated plans blindly — it verifies each
    /// step's result against the step's expected observation and
    /// adapts if reality didn't match.
    /// </summary>
    public class AgentStep
    {
        /// <summary>1-based index, stable across re-plans.</summary>
        public int Index { get; set; }

        /// <summary>One-sentence human description of what this step should accomplish.</summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>Tool name (snake_case, e.g. "windows_open_app").</summary>
        public string ToolName { get; set; } = string.Empty;

        /// <summary>Parameters to pass to the tool.</summary>
        public ToolParameters Parameters { get; set; } = new ToolParameters();

        /// <summary>What the planner expects the tool to return / produce (free-text). Used by the verifier.</summary>
        public string ExpectedObservation { get; set; } = string.Empty;

        public StepStatus Status { get; set; } = StepStatus.Pending;

        /// <summary>Number of times the agent has tried to execute this step.</summary>
        public int Attempts { get; set; }

        /// <summary>The most recent result (success/failure + observation).</summary>
        public ToolResult? Result { get; set; }

        /// <summary>Captures the error message if the step threw or returned a hard failure.</summary>
        public string? LastError { get; set; }

        public DateTime StartedAtUtc { get; set; }
        public DateTime CompletedAtUtc { get; set; }

        [JsonIgnore]
        public TimeSpan Duration => CompletedAtUtc - StartedAtUtc;

        [JsonIgnore]
        public bool IsTerminal =>
            Status == StepStatus.Completed ||
            Status == StepStatus.CompletedWithDoubt ||
            Status == StepStatus.Failed ||
            Status == StepStatus.Skipped;
    }

    /// <summary>
    /// A full plan: a sequence of <see cref="AgentStep"/>s aimed at
    /// one user objective. Plans are JSON-serializable so they can
    /// be saved to disk (agent task state) and re-loaded across
    /// sessions — letting "continue where we left off" work.
    /// </summary>
    public class AgentPlan
    {
        /// <summary>Stable id for this plan (guid).</summary>
        public Guid Id { get; set; } = Guid.NewGuid();

        /// <summary>The user's original objective in their own words.</summary>
        public string Objective { get; set; } = string.Empty;

        public List<AgentStep> Steps { get; set; } = new();

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime LastUpdatedUtc { get; set; } = DateTime.UtcNow;

        [JsonIgnore]
        public int CompletedCount => Steps.FindAll(s => s.Status == StepStatus.Completed || s.Status == StepStatus.CompletedWithDoubt).Count;

        [JsonIgnore]
        public int FailedCount => Steps.FindAll(s => s.Status == StepStatus.Failed).Count;

        [JsonIgnore]
        public bool IsComplete
        {
            get
            {
                if (Steps.Count == 0) return false;
                return Steps.All(s => s.IsTerminal);
            }
        }

        [JsonIgnore]
        public bool IsSuccessful => IsComplete && FailedCount == 0;
    }
}
