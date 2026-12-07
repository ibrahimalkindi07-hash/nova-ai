namespace Nova.Core
{
    /// <summary>
    /// The supported provider categories the settings UI knows about.
    /// Distinct from <see cref="IntentCategory"/> (which describes
    /// user intent) — this describes the AI/voice services Nova can
    /// authenticate against, and which API keys are valid for which.
    /// </summary>
    public enum ProviderKind
    {
        OpenAI,
        Anthropic,
        Gemini,
        ElevenLabs
    }
}
