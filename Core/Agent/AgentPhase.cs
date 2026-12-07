namespace Nova.Core.Agent
{
    /// <summary>
    /// The high-level phase the agent is in. The orb system reads
    /// this through <see cref="AgentTaskState.Phase"/> to know how
    /// to react visually (idle vs planning vs working vs error).
    /// </summary>
    public enum AgentPhase
    {
        /// <summary>No active task. Nova is idle.</summary>
        Idle,

        /// <summary>Understanding the objective, pulling memories, building a plan.</summary>
        Planning,

        /// <summary>Executing a tool step.</summary>
        Working,

        /// <summary>Awaiting a confirmation reply (destructive tool).</summary>
        AwaitingConfirmation,

        /// <summary>Awaiting an external event (file change, network, timer).</summary>
        Waiting,

        /// <summary>All steps done, objective verified.</summary>
        Completed,

        /// <summary>Objective abandoned or failed irrecoverably.</summary>
        Error
    }
}
