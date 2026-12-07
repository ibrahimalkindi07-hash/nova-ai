using System;
using Nova.Core;

namespace Nova.Configuration
{
    /// <summary>
    /// Holds voice input/output settings.
    ///
    /// ElevenLabsApiKey is a secret and is never stored here, in
    /// appsettings.json, or anywhere else in source: it's read once, at
    /// startup, from the ELEVENLABS_API_KEY environment variable. If
    /// that variable isn't set, ElevenLabsApiKey is simply empty and
    /// ElevenLabsTextToSpeech reports a clear error instead of sending a
    /// request or crashing. To use voice output, set the environment
    /// variable locally (e.g. in Windows: setx ELEVENLABS_API_KEY "your-key")
    /// and restart Nova.
    /// </summary>
    public class VoiceConfig
    {
        public bool VoiceEnabled { get; set; } = true;
        public string WakeWord { get; set; } = "Wake up Nova";

        public string ElevenLabsApiKey { get; set; } =
            Environment.GetEnvironmentVariable("ELEVENLABS_API_KEY") ?? string.Empty;

        public string ElevenLabsVoiceId { get; set; } = "HBvfxzvZo7pcz0ZCaes6";

        // Monolingual models only understand English. Multilingual v2
        // understands (and auto-detects) many languages from the text
        // itself, including Urdu, without needing any other change to
        // the TTS request — this is what makes bilingual voice output
        // possible at all.
        public string ElevenLabsModelId { get; set; } = "eleven_multilingual_v2";

        // Speech-to-text recognizer culture (Windows System.Speech). Left
        // as English by default deliberately: switching this to an Urdu
        // culture code is only safe if an Urdu speech recognizer is
        // actually installed on this Windows machine, which can't be
        // verified from here. Change it once that's confirmed.
        public string Language { get; set; } = "en-US";

        // Which language Nova prefers when it can't otherwise tell —
        // ambiguous text, or text with no clear English/Urdu signal.
        public SupportedLanguage PreferredLanguage { get; set; } = SupportedLanguage.Urdu;

        // Which of Nova's three voice/accent identities is active. The
        // geometric shape of the central visual stays the same either
        // way — only its color family changes (Nova.UI.Visual.ColorPalette).
        // Not yet mapped to a distinct ElevenLabsVoiceId per profile —
        // that's a natural next step, but out of scope for this visual pass.
        public VoiceProfile SelectedProfile { get; set; } = VoiceProfile.Maroon;
    }
}

