namespace Nova.Core
{
    /// <summary>
    /// The categories the Orchestrator classifies every request into.
    /// Each category maps to exactly one registered IAiProvider (or, for
    /// PcCommand, to Nova's own local command handler) at a time.
    /// </summary>
    public enum IntentCategory
    {
        Conversation,
        Coding,
        Reasoning,
        ImageGeneration,
        PcCommand,
        Automation,
        ScreenAwareness
    }
}
