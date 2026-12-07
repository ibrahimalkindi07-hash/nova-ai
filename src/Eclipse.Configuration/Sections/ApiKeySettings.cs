namespace Eclipse.Configuration.Sections;

/// <summary>
/// API key placeholders for future AI providers.
///
/// IMPORTANT: These are placeholders only. Never commit real API keys here —
/// this class (and the checked-in appsettings.json) is source-controlled.
/// Real keys should be supplied at runtime via environment variables, a
/// secrets manager, or a local, git-ignored override file.
/// </summary>
public class ApiKeySettings
{
    public string OpenAI { get; set; } = "PLACEHOLDER_API_KEY";

    public string Anthropic { get; set; } = "PLACEHOLDER_API_KEY";

    public string Google { get; set; } = "PLACEHOLDER_API_KEY";

    public string ElevenLabs { get; set; } = "PLACEHOLDER_API_KEY";

    /// <summary>
    /// Open-ended slot for any future provider that isn't a named property yet.
    /// </summary>
    public Dictionary<string, string> Other { get; set; } = new();
}
