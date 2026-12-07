namespace Eclipse.Configuration.Sections;

/// <summary>
/// Placeholder configuration for future AI model integrations, consumed
/// later by Eclipse.AIRouter. Kept generic/open-ended so new providers or
/// models can be added without changing this class's shape.
/// </summary>
public class ModelSettings
{
    public string DefaultProvider { get; set; } = "None";

    public string DefaultModel { get; set; } = "None";

    /// <summary>
    /// Free-form map of model name -> provider, for future models as they're added.
    /// </summary>
    public Dictionary<string, string> Models { get; set; } = new();
}
