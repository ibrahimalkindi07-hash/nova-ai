namespace Eclipse.Configuration.Sections;

/// <summary>
/// Filesystem locations used across Eclipse. Stored as relative or absolute
/// paths so every module resolves the same folders the same way.
/// </summary>
public class PathSettings
{
    public string ConfigFolder { get; set; } = "config";

    public string DataFolder { get; set; } = "data";

    public string LogsFolder { get; set; } = "logs";

    public string AssetsFolder { get; set; } = "assets";

    public string PluginsFolder { get; set; } = "plugins";
}
