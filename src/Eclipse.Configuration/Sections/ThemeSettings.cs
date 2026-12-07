namespace Eclipse.Configuration.Sections;

/// <summary>
/// Visual theme configuration for the UI module.
/// </summary>
public class ThemeSettings
{
    /// <summary>
    /// "Dark", "Light", or "System".
    /// </summary>
    public string Mode { get; set; } = "Dark";

    public string AccentColor { get; set; } = "#00B0FF";

    public string FontFamily { get; set; } = "Segoe UI";
}
