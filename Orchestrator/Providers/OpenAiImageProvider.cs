using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Nova.Configuration;
using Nova.Core;
using Nova.Utilities;

namespace Nova.Orchestrator.Providers
{
    /// <summary>
    /// Handles image generation requests via OpenAI's Images API.
    /// Same key-failover behavior as <see cref="OpenAiCodingProvider"/>:
    /// try each configured OpenAI key in order on a 401/403, fall back
    /// to the next; re-throw other errors so the AI router can mark
    /// the model unhealthy on repeated transient failures.
    /// </summary>
    public class OpenAiImageProvider : IAiProvider, IDisposable
    {
        private const string ApiUrl = "https://api.openai.com/v1/images/generations";

        private readonly HttpClient _httpClient = new HttpClient();
        private readonly ModelConfig _config;
        private readonly IApiKeysProvider _keys;
        private readonly IReadOnlyList<IAiModel> _models;

        public string Name => "OpenAI Image";
        public IntentCategory Category => IntentCategory.ImageGeneration;

        public OpenAiImageProvider(ModelConfig config, IApiKeysProvider keys)
        {
            _config = config;
            _keys = keys;

            _models = new IAiModel[]
            {
                new ProviderModel(
                    id: $"openai/{_config.OpenAiImageModel}",
                    displayName: $"OpenAI {_config.OpenAiImageModel}",
                    provider: this,
                    capabilities: ModelCapability.ImageGeneration,
                    quality: new ModelQualityProfile
                    {
                        SpeedScore = 0.4,
                        CostScore = 0.3,
                        ReliabilityScore = 0.85
                    },
                    priority: 50)
            };
        }

        public IReadOnlyList<IAiModel> GetAvailableModels() => _models;

        public async Task<string> GetResponseAsync(string userInput, IReadOnlyList<ConversationTurn> history)
        {
            var keys = _keys.GetKeys(ProviderKind.OpenAI);
            if (keys.Count == 0)
            {
                return "I don't have an OpenAI API key configured. Open the Settings panel and add one.";
            }

            Exception? lastException = null;
            foreach (var entry in keys)
            {
                try
                {
                    return await InvokeOnceAsync(entry.Key, userInput);
                }
                catch (Exception ex) when (IsKeySpecificFailure(ex))
                {
                    Logger.LogWarning($"OpenAI image key '{entry.Label}' failed ({ex.GetType().Name}); trying next key.");
                    lastException = ex;
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, "OpenAI image request");
                    throw;
                }
            }

            ErrorHandler.Handle(lastException!, "OpenAI image request (all keys failed)");
            return "None of my OpenAI API keys were accepted. Open Settings to check them.";
        }

        private async Task<string> InvokeOnceAsync(string apiKey, string userInput)
        {
            var requestBody = new
            {
                model = _config.OpenAiImageModel,
                prompt = userInput,
                n = 1,
                size = "1024x1024"
            };
            var json = JsonSerializer.Serialize(requestBody);

            using var request = new HttpRequestMessage(HttpMethod.Post, ApiUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");

            using var response = await _httpClient.SendAsync(request);
            var responseBody = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"OpenAI image returned {(int)response.StatusCode} {response.ReasonPhrase}");
            }

            using var doc = JsonDocument.Parse(responseBody);
            var url = doc.RootElement
                .GetProperty("data")[0]
                .GetProperty("url")
                .GetString();

            return string.IsNullOrEmpty(url)
                ? "I didn't get a usable image back."
                : $"I generated that image — here's the link: {url}";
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

        public void Dispose() => _httpClient.Dispose();
    }
}
