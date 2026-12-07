namespace Eclipse.Configuration.Sections;

/// <summary>
/// General, top-level Eclipse settings.
/// </summary>
public class GeneralSettings
{
    public string AppName { get; set; } = "Eclipse";

    public string Environment { get; set; } = "Development";

    public string Version { get; set; } = "0.1.0";
}
