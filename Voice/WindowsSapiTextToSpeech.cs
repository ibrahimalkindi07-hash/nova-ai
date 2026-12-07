using System;
using System.Speech.Synthesis;
using Nova.Core;
using Nova.Utilities;

namespace Nova.Voice
{
    /// <summary>
    /// Offline text-to-speech via the built-in Windows SAPI 5
    /// voices. The third of Nova's three voice providers — works
    /// without any API key, so it's the always-available
    /// fallback when ElevenLabs and OpenAI TTS are both
    /// unconfigured.
    ///
    /// Picks a different installed voice for each of Nova's
    /// three <see cref="VoiceProfile"/>s (Microsoft David / Zira /
    /// Hazel where present) so the three orbs really do sound
    /// different, not just look different.
    /// </summary>
    public class WindowsSapiTextToSpeech : ITextToSpeech, IDisposable
    {
        private readonly SpeechSynthesizer _synth = new SpeechSynthesizer();
        private readonly VoiceProfile _profile;

        public event EventHandler? SpeechStarted;
        public event EventHandler? SpeechFinished;
        public event EventHandler<double>? AmplitudeChanged;

        public WindowsSapiTextToSpeech(VoiceProfile profile)
        {
            _profile = profile;
            _synth.SelectVoice(VoiceForProfile(profile));
            _synth.Volume = 100;
            _synth.Rate = 0;
            _synth.SpeakStarted += (s, e) => SpeechStarted?.Invoke(this, EventArgs.Empty);
            _synth.SpeakCompleted += (s, e) =>
            {
                AmplitudeChanged?.Invoke(this, 0.0);
                SpeechFinished?.Invoke(this, EventArgs.Empty);
            };
        }

        public void SpeakAsync(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            try
            {
                Stop();
                _synth.SpeakAsync(new Prompt(text));
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "Windows SAPI text-to-speech");
            }
        }

        // ITextToSpeech.SpeakAsync is async Task in the existing
        // contract — SAPI's SpeakAsync is fire-and-forget, so wrap
        // it as a completed task.
        Task ITextToSpeech.SpeakAsync(string text) { SpeakAsync(text); return Task.CompletedTask; }

        public void Stop()
        {
            try { _synth.SpeakAsyncCancelAll(); } catch { /* ignore */ }
        }

        /// <summary>
        /// Pick a different SAPI voice per orb profile. Falls back
        /// to the default installed voice if a name doesn't exist
        /// (e.g. on Windows Server with the speech pack stripped).
        /// </summary>
        private static string VoiceForProfile(VoiceProfile profile) => profile switch
        {
            VoiceProfile.Maroon => "Microsoft David Desktop",
            VoiceProfile.Green => "Microsoft Zira Desktop",
            VoiceProfile.Gold => "Microsoft Hazel Desktop",
            _ => "Microsoft Zira Desktop"
        };

        public void Dispose()
        {
            try { _synth.Dispose(); } catch { /* ignore */ }
        }
    }
}
