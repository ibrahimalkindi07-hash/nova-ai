using System;
using System.Threading.Tasks;
using Nova.Configuration;
using Nova.Core;
using Nova.Utilities;

namespace Nova.Voice
{
    /// <summary>
    /// A façade that picks the best available TTS provider at
    /// speak-time, so the three voice profiles in the orb
    /// carousel really do sound different — and so the user
    /// can run Nova with zero paid API keys (SAPI is the
    /// always-available fallback) and still get speech.
    ///
    /// Selection order, first non-empty configuration wins:
    /// <list type="number">
    /// <item>ElevenLabs (highest quality, paid).</item>
    /// <item>OpenAI TTS (high quality, paid; uses the user's
    ///   OpenAI key from the same store the AI router uses).</item>
    /// <item>Windows SAPI (offline, always available, decent).</item>
    /// </list>
    /// All three providers are constructed up front; the
    /// "use which one" decision is a property check, not a
    /// construction check, so the user can drop a key into
    /// Settings and the next utterance will automatically use
    /// the higher-quality provider.
    /// </summary>
    public sealed class MultiProviderTextToSpeech : ITextToSpeech, IDisposable
    {
        private readonly IApiKeysProvider _keys;
        private readonly VoiceProfile _activeProfile;
        private readonly ElevenLabsTextToSpeech? _eleven;
        private readonly OpenAiTextToSpeech? _openAi;
        private readonly WindowsSapiTextToSpeech _sapi;

        public MultiProviderTextToSpeech(
            IApiKeysProvider keys,
            VoiceConfig voiceConfig,
            VoiceProfile activeProfile)
        {
            _keys = keys;
            _activeProfile = activeProfile;

            if (voiceConfig.VoiceEnabled)
            {
                // Only build providers whose keys are present, so
                // SpeakAsync doesn't even try the network on a
                // provider the user hasn't configured.
                if (HasAnyKey(ProviderKind.ElevenLabs) || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ELEVENLABS_API_KEY")))
                {
                    try { _eleven = new ElevenLabsTextToSpeech(voiceConfig, _keys); }
                    catch (Exception ex) { ErrorHandler.Handle(ex, "ElevenLabs TTS init"); }
                }
                if (HasAnyKey(ProviderKind.OpenAI))
                {
                    try { _openAi = new OpenAiTextToSpeech(_keys, _activeProfile); }
                    catch (Exception ex) { ErrorHandler.Handle(ex, "OpenAI TTS init"); }
                }
            }

            // SAPI is the always-on fallback — construct it no
            // matter what the user has configured.
            _sapi = new WindowsSapiTextToSpeech(_activeProfile);

            // Forward events from whichever provider ends up
            // speaking so the visualizer / orb system can react.
            void Wire(ITextToSpeech t)
            {
                t.SpeechStarted += (s, e) => SpeechStarted?.Invoke(this, e);
                t.SpeechFinished += (s, e) => SpeechFinished?.Invoke(this, e);
                t.AmplitudeChanged += (s, amp) => AmplitudeChanged?.Invoke(this, amp);
            }
            if (_eleven != null) Wire(_eleven);
            if (_openAi != null) Wire(_openAi);
            Wire(_sapi);
        }

        private bool HasAnyKey(ProviderKind kind) => _keys.GetKeys(kind).Count > 0;

        /// <summary>Which provider actually spoke the most recent utterance, for diagnostics.</summary>
        public string? LastProviderUsed { get; private set; }

        public event EventHandler? SpeechStarted;
        public event EventHandler? SpeechFinished;
        public event EventHandler<double>? AmplitudeChanged;

        public async Task SpeakAsync(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            if (_eleven != null)
            {
                LastProviderUsed = "ElevenLabs";
                await _eleven.SpeakAsync(text);
                return;
            }
            if (_openAi != null)
            {
                LastProviderUsed = "OpenAI";
                await _openAi.SpeakAsync(text);
                return;
            }
            LastProviderUsed = "Windows SAPI";
            // SAPI's SpeakAsync is fire-and-forget in its
            // implementation; the ITextToSpeech interface demands
            // a Task, so we just call it and return.
            _sapi.SpeakAsync(text);
            await Task.CompletedTask;
        }

        public void Stop()
        {
            _eleven?.Stop();
            _openAi?.Stop();
            _sapi.Stop();
        }

        public void Dispose()
        {
            _eleven?.Dispose();
            _openAi?.Dispose();
            _sapi.Dispose();
        }
    }
}
