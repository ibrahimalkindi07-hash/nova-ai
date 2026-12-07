using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Nova.Configuration;
using Nova.Core;
using Nova.Utilities;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Nova.Voice
{
    /// <summary>
    /// Text-to-speech using the ElevenLabs API. Same key-failover
    /// pattern as the AI providers: try each configured ElevenLabs
    /// key in order on a 401/403/429. Backwards-compatible: if the
    /// <c>ELEVENLABS_API_KEY</c> env var is set and no key is in the
    /// store, it's picked up as a single-entry key list, so existing
    /// installations keep working.
    /// </summary>
    public class ElevenLabsTextToSpeech : ITextToSpeech, IDisposable
    {
        private const string ApiBaseUrl = "https://api.elevenlabs.io/v1/text-to-speech";

        private const double AmplitudeGain = 1.6;

        private readonly HttpClient _httpClient = new HttpClient();
        private readonly VoiceConfig _config;
        private readonly IApiKeysProvider _keys;

        private WaveOutEvent? _outputDevice;
        private Mp3FileReader? _mp3Reader;
        private MeteringSampleProvider? _meteringSampleProvider;

        public event EventHandler? SpeechStarted;
        public event EventHandler? SpeechFinished;
        public event EventHandler<double>? AmplitudeChanged;

        public ElevenLabsTextToSpeech(VoiceConfig config, IApiKeysProvider keys)
        {
            _config = config;
            _keys = keys;
        }

        public async Task SpeakAsync(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            var keys = ResolveKeys();
            if (keys.Count == 0)
            {
                Logger.LogError(
                    "ElevenLabs API key is not set. Add one in Settings, or set the " +
                    "ELEVENLABS_API_KEY environment variable and restart Nova.");
                return;
            }

            Stop();

            Stream? audioStream = null;
            Exception? lastError = null;
            foreach (var entry in keys)
            {
                try
                {
                    audioStream = await RequestSpeechAudioAsync(text, entry.Key);
                    if (audioStream != null)
                    {
                        break;
                    }
                }
                catch (Exception ex) when (IsKeySpecificFailure(ex))
                {
                    Logger.LogWarning($"ElevenLabs key '{entry.Label}' failed ({ex.GetType().Name}); trying next.");
                    lastError = ex;
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, "ElevenLabs text-to-speech request");
                    return;
                }
            }

            if (audioStream == null)
            {
                if (lastError != null)
                {
                    ErrorHandler.Handle(lastError, "ElevenLabs (all keys failed)");
                }
                return;
            }

            PlayAudio(audioStream);
        }

        private IReadOnlyList<ApiKeyEntry> ResolveKeys()
        {
            // Prefer the store; fall back to the env var if the store
            // is empty (so a user who set the env var but hasn't
            // opened Settings yet still gets voice).
            var fromStore = _keys.GetKeys(ProviderKind.ElevenLabs);
            if (fromStore.Count > 0)
            {
                return fromStore;
            }
            var env = Environment.GetEnvironmentVariable("ELEVENLABS_API_KEY");
            if (!string.IsNullOrWhiteSpace(env))
            {
                return new[] { new ApiKeyEntry("env", env) };
            }
            return Array.Empty<ApiKeyEntry>();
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

        private async Task<Stream?> RequestSpeechAudioAsync(string text, string apiKey)
        {
            var url = $"{ApiBaseUrl}/{_config.ElevenLabsVoiceId}";
            var requestBody = new
            {
                text,
                model_id = _config.ElevenLabsModelId
            };
            var json = JsonSerializer.Serialize(requestBody);

            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Add("xi-api-key", apiKey);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");

            using var response = await _httpClient.SendAsync(request);

            if (!response.IsSuccessStatusCode)
            {
                var likelyKeyIssue = response.StatusCode == System.Net.HttpStatusCode.Unauthorized
                    || response.StatusCode == System.Net.HttpStatusCode.Forbidden;
                Logger.LogWarning(likelyKeyIssue
                    ? $"ElevenLabs rejected the request ({(int)response.StatusCode} {response.ReasonPhrase}) — the key is likely missing or invalid."
                    : $"ElevenLabs text-to-speech request failed: {(int)response.StatusCode} {response.ReasonPhrase}");
                throw new HttpRequestException($"ElevenLabs returned {(int)response.StatusCode}");
            }

            var bytes = await response.Content.ReadAsByteArrayAsync();
            return new MemoryStream(bytes);
        }

        private void PlayAudio(Stream audioStream)
        {
            try
            {
                _mp3Reader = new Mp3FileReader(audioStream);

                var sampleRate = _mp3Reader.WaveFormat.SampleRate;
                var samplesPerNotification = Math.Max(1, sampleRate / 30);
                _meteringSampleProvider = new MeteringSampleProvider(_mp3Reader.ToSampleProvider(), samplesPerNotification);
                _meteringSampleProvider.StreamVolume += OnStreamVolume;

                _outputDevice = new WaveOutEvent();
                _outputDevice.Init(_meteringSampleProvider.ToWaveProvider());

                _outputDevice.PlaybackStopped += (sender, e) =>
                {
                    AmplitudeChanged?.Invoke(this, 0.0);
                    SpeechFinished?.Invoke(this, EventArgs.Empty);
                };

                _outputDevice.Play();
                SpeechStarted?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "ElevenLabs audio playback");
            }
        }

        private void OnStreamVolume(object? sender, StreamVolumeEventArgs e)
        {
            var peak = e.MaxSampleValues.Length > 0 ? e.MaxSampleValues[0] : 0f;
            AmplitudeChanged?.Invoke(this, Math.Clamp(peak * AmplitudeGain, 0.0, 1.0));
        }

        private static bool IsKeySpecificFailure(Exception ex)
        {
            if (ex is HttpRequestException http)
            {
                var msg = http.Message ?? string.Empty;
                return msg.Contains("401") || msg.Contains("403") || msg.Contains("429");
            }
            return false;
        }

        public void Dispose()
        {
            Stop();
            _httpClient.Dispose();
        }
    }
}
