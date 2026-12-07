namespace Eclipse.Configuration.Sections;

/// <summary>
/// Configuration for the Voice module (speech recognition and synthesis).
/// </summary>
public class VoiceSettings
{
    public bool Enabled { get; set; } = false;

    /// <summary>
    /// Name of the voice engine/provider to use (e.g. "ElevenLabs", "Windows", "None").
    /// </summary>
    public string Engine { get; set; } = "None";

    public string Language { get; set; } = "en-US";

    public string VoiceName { get; set; } = "Default";

    public double SpeechRate { get; set; } = 1.0;

    public double Volume { get; set; } = 1.0;
}
