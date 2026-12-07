namespace Nova.Configuration
{
    /// <summary>
    /// Centralized configuration for Nova.
    /// Aggregates paths, model, voice, and theme settings.
    /// </summary>
    public class AppConfig
    {
        public PathConfig Paths { get; set; } = new PathConfig();
        public ModelConfig Model { get; set; } = new ModelConfig();
        public VoiceConfig Voice { get; set; } = new VoiceConfig();
        public ThemeConfig Theme { get; set; } = new ThemeConfig();
        public PhoneConfig Phone { get; set; } = new PhoneConfig();
    }
}
