namespace Nova.Configuration
{
    /// <summary>
    /// Holds file and folder paths used across Nova.
    /// </summary>
    public class PathConfig
    {
        public string DataFolder { get; set; } = "Data";
        public string LogsFolder { get; set; } = "Logs";
        public string AssetsFolder { get; set; } = "Assets";
        public string PluginsFolder { get; set; } = "Plugins";
    }
}
