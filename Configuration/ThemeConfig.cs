namespace Nova.Configuration
{
    /// <summary>
    /// Holds UI theme settings.
    /// </summary>
    public class ThemeConfig
    {
        public string ThemeName { get; set; } = "Default";
        public string PrimaryColor { get; set; } = "";
        public string AccentColor { get; set; } = "";
        public string FontFamily { get; set; } = "";
    }
}
