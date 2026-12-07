using Eclipse.Configuration.Sections;

namespace Eclipse.Configuration;

/// <summary>
/// Root configuration object for Eclipse. Composed of independent sections
/// so new categories of settings can be added later without breaking
/// existing ones.
/// </summary>
public class EclipseConfig
{
    public GeneralSettings General { get; set; } = new();

    public PathSettings Paths { get; set; } = new();

    public ApiKeySettings ApiKeys { get; set; } = new();

    public VoiceSettings Voice { get; set; } = new();

    public ThemeSettings Theme { get; set; } = new();

    public ModelSettings Models { get; set; } = new();
}
