using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Nova.Core;
using Nova.Utilities;

namespace Nova.Voice
{
    /// <summary>
    /// Text-to-speech using OpenAI's /v1/audio/speech endpoint.
    /// Reuses the same multi-key failover pattern as the AI
    /// providers: tries each configured OpenAI key in order on
    /// a 401/403/429, falls through to the next; non-key errors
    /// surface to the AI router / health tracker.
    ///
    /// The selected <see cref="Core.VoiceProfile"/> picks a
    /// distinct OpenAI voice: alloy / onyx / shimmer, so the
    /// three "voices" in the orb carousel really do sound
    /// different — not just look different.
    /// </summary>
    public class OpenAiTextToSpeech : ITextToSpeech, IDisposable
    {
        private const string ApiUrl = "https://api.openai.com/v1/audio/speech";
        private const string Model = "tts-1";
        private const double AmplitudeGain = 1.6;

        private readonly HttpClient _http = new HttpClient();
        private readonly IApiKeysProvider _keys;
        private readonly VoiceProfile _profile;

        private WaveOutEvent? _outputDevice;
        private Mp3FileReader? _mp3Reader;
        private MeteringSampleProvider? _meteringSampleProvider;

        public event EventHandler? SpeechStarted;
        public event EventHandler? SpeechFinished;
        public event EventHandler<double>? AmplitudeChanged;

        public OpenAiTextToSpeech(IApiKeysProvider keys, VoiceProfile profile)
        {
            _keys = keys;
            _profile = profile;
        }

        public async Task SpeakAsync(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var keys = _keys.GetKeys(ProviderKind.OpenAI);
            if (keys.Count == 0)
            {
                Logger.LogError("OpenAI TTS: no OpenAI API keys configured. Add one in Settings.");
                return;
            }

            Stop();

            Stream? audio = null;
            Exception? lastError = null;
            var voice = VoiceForProfile(_profile);
            foreach (var entry in keys)
            {
                try
                {
                    audio = await RequestSpeechAsync(text, voice, entry.Key);
                    if (audio != null) break;
                }
                catch (Exception ex) when (IsKeySpecificFailure(ex))
                {
                    Logger.LogWarning($"OpenAI TTS key '{entry.Label}' failed; trying next.");
                    lastError = ex;
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, "OpenAI text-to-speech");
                    return;
                }
            }
            if (audio == null)
            {
                if (lastError != null) ErrorHandler.Handle(lastError, "OpenAI TTS (all keys failed)");
                return;
            }
            Play(audio);
        }

        private static string VoiceForProfile(VoiceProfile profile) => profile switch
        {
            VoiceProfile.Maroon => "onyx",     // deep, low — red orb
            VoiceProfile.Green => "alloy",     // neutral — green orb
            VoiceProfile.Gold => "shimmer",    // bright — gold/orange orb
            _ => "alloy"
        };

        private async Task<Stream> RequestSpeechAsync(string text, string voice, string apiKey)
        {
            var body = new { model = Model, input = text, voice, response_format = "mp3" };
            using var req = new HttpRequestMessage(HttpMethod.Post, ApiUrl);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

            using var resp = await _http.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
            {
                var body2 = await resp.Content.ReadAsStringAsync();
                throw new HttpRequestException($"OpenAI TTS returned {(int)resp.StatusCode} {body2}");
            }
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            return new MemoryStream(bytes);
        }

        public void Stop()
        {
            if (_meteringSampleProvider != null)
            {
                _meteringSampleProvider.StreamVolume -= OnStreamVolume;
                _meteringSampleProvider = null;
            }
            _outputDevice?.Stop();
            _outputDevice?.Dispose();
            _outputDevice = null;
            _mp3Reader?.Dispose();
            _mp3Reader = null;
            AmplitudeChanged?.Invoke(this, 0.0);
        }

        private void Play(Stream audio)
        {
            try
            {
                _mp3Reader = new Mp3FileReader(audio);
                var sampleRate = _mp3Reader.WaveFormat.SampleRate;
                var samplesPerNotification = Math.Max(1, sampleRate / 30);
                _meteringSampleProvider = new MeteringSampleProvider(_mp3Reader.ToSampleProvider(), samplesPerNotification);
                _meteringSampleProvider.StreamVolume += OnStreamVolume;

                _outputDevice = new WaveOutEvent();
                _outputDevice.Init(_meteringSampleProvider.ToWaveProvider());
                _outputDevice.PlaybackStopped += (s, e) =>
                {
                    AmplitudeChanged?.Invoke(this, 0.0);
                    SpeechFinished?.Invoke(this, EventArgs.Empty);
                };
                _outputDevice.Play();
                SpeechStarted?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "OpenAI TTS playback");
            }
        }

        private void OnStreamVolume(object? sender, StreamVolumeEventArgs e)
        {
            var peak = e.MaxSampleValues.Length > 0 ? e.MaxSampleValues[0] : 0f;
            AmplitudeChanged?.Invoke(this, Math.Clamp(peak * AmplitudeGain, 0.0, 1.0));
        }

        private static bool IsKeySpecificFailure(Exception ex)
        {
            if (ex is HttpRequestException h)
            {
                var msg = h.Message ?? string.Empty;
                return msg.Contains("401") || msg.Contains("403") || msg.Contains("429");
            }
            return false;
        }

        public void Dispose()
        {
            Stop();
            _http.Dispose();
        }
    }
}
