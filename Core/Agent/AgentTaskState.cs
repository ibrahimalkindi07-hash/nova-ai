using System;
using System.Collections.Generic;

namespace Nova.Core.Agent
{
    /// <summary>
    /// The live state of one in-flight (or most recent) agent task.
    /// Built up by the agent as it runs and exposed to the UI so
    /// the orbs, the chat-bar progress, and the architecture view
    /// all see the same picture.
    /// </summary>
    public class AgentTaskState
    {
        public string Objective { get; set; } = string.Empty;
        public AgentPhase Phase { get; set; } = AgentPhase.Idle;
        public AgentPlan? Plan { get; set; }

        /// <summary>The most recent progress line — a short user-facing status string.</summary>
        public string ProgressLine { get; set; } = string.Empty;

        /// <summary>The most recent failure / blocker, if any.</summary>
        public string? LastError { get; set; }

        /// <summary>Rolling buffer of user-facing progress lines (capped). Drives the chat-bar status.</summary>
        public List<string> ProgressHistory { get; } = new();

        public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime LastUpdatedUtc { get; set; } = DateTime.UtcNow;

        public void AddProgress(string line)
        {
            ProgressLine = line;
            ProgressHistory.Add(line);
            // Cap history so the UI doesn't grow unbounded.
            const int Max = 100;
            if (ProgressHistory.Count > Max)
            {
                ProgressHistory.RemoveRange(0, ProgressHistory.Count - Max);
            }
            LastUpdatedUtc = DateTime.UtcNow;
        }
    }
}
