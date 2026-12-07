using System;
using System.Collections.Generic;
using System.Linq;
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
    /// Handles coding requests via the OpenAI Chat Completions API.
    /// Auth via <see cref="IApiKeysProvider"/>: tries the first usable
    /// OpenAI key, falls back to the next on a 401/403, and updates the
    /// health tracker only after every key has been exhausted — so a
    /// single bad key doesn't take the model out of rotation.
    /// </summary>
    public class OpenAiCodingProvider : IAiProvider, IDisposable
    {
        private const string ApiUrl = "https://api.openai.com/v1/chat/completions";
        private const string SystemPrompt =
            "You are Nova's coding specialist. Give clear, correct, " +
            "well-explained help with writing, debugging, and understanding code.";

        private readonly HttpClient _httpClient = new HttpClient();
        private readonly ModelConfig _config;
        private readonly IApiKeysProvider _keys;
        private readonly IReadOnlyList<IAiModel> _models;

        public string Name => "OpenAI Coding";
        public IntentCategory Category => IntentCategory.Coding;

        public OpenAiCodingProvider(ModelConfig config, IApiKeysProvider keys)
        {
            _config = config;
            _keys = keys;

            var codingModel = _config.OpenAiCodingModel;
            var visionModel = "gpt-4o"; // GPT-4o supports vision

            _models = new IAiModel[]
            {
                new ProviderModel(
                    id: $"openai/{codingModel}",
                    displayName: $"OpenAI {codingModel}",
                    provider: this,
                    capabilities: ModelCapability.Coding
                                | ModelCapability.Debugging
                                | ModelCapability.Conversation
                                | ModelCapability.GeneralKnowledge
                                | ModelCapability.Reasoning,
                    quality: new ModelQualityProfile
                    {
                        CodingScore = 0.85,
                        DebuggingScore = 0.85,
                        ReasoningScore = 0.75,
                        ConversationScore = 0.8,
                        SpeedScore = 0.8,
                        CostScore = 0.8,
                        ReliabilityScore = 0.85,
                        MaxContextTokens = 128_000
                    },
                    priority: 20),
                // Vision-capable model for screen awareness
                new ProviderModel(
                    id: $"openai/{visionModel}",
                    displayName: $"OpenAI {visionModel} (Vision)",
                    provider: this,
                    capabilities: ModelCapability.Vision
                                | ModelCapability.Reasoning
                                | ModelCapability.Coding
                                | ModelCapability.Conversation
                                | ModelCapability.GeneralKnowledge,
                    quality: new ModelQualityProfile
                    {
                        VisionScore = 0.95,
                        ReasoningScore = 0.9,
                        CodingScore = 0.85,
                        ConversationScore = 0.9,
                        SpeedScore = 0.7,
                        CostScore = 0.5,
                        ReliabilityScore = 0.9,
                        MaxContextTokens = 128_000
                    },
                    priority: 25)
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
                    return await InvokeOnceAsync(entry.Key, userInput, history);
                }
                catch (Exception ex) when (IsKeySpecificFailure(ex))
                {
                    // 401/403/etc on this key — try the next one, but
                    // don't mark the model unhealthy (the next key
                    // might be fine).
                    Logger.LogWarning($"OpenAI key '{entry.Label}' failed ({ex.GetType().Name}); trying next key.");
                    lastException = ex;
                }
                catch (Exception ex)
                {
                    // Network / timeout / etc — rethrow so the AI
                    // router's normal failure path takes over (which
                    // includes marking the model unhealthy on the 3rd
                    // consecutive failure).
                    ErrorHandler.Handle(ex, "OpenAI coding request");
                    throw;
                }
            }

            // Every key failed with a key-specific error (401/403/etc).
            ErrorHandler.Handle(lastException!, "OpenAI coding request (all keys failed)");
            return "None of my OpenAI API keys were accepted. Open Settings to check them.";
        }

        private async Task<string> InvokeOnceAsync(
            string apiKey,
            string userInput,
            IReadOnlyList<ConversationTurn> history)
        {
            var messages = new List<object> { new { role = "system", content = SystemPrompt } };
            foreach (var turn in history)
            {
                messages.Add(new { role = turn.Role == "user" ? "user" : "assistant", content = turn.Text });
            }
            messages.Add(new { role = "user", content = userInput });

            var requestBody = new { model = _config.OpenAiCodingModel, messages };
            var json = JsonSerializer.Serialize(requestBody);

            using var request = new HttpRequestMessage(HttpMethod.Post, ApiUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");

            using var response = await _httpClient.SendAsync(request);
            var responseBody = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"OpenAI returned {(int)response.StatusCode} {response.ReasonPhrase}");
            }

            using var doc = JsonDocument.Parse(responseBody);
            var content = doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString();

            return content ?? "I didn't get a usable response from my coding AI.";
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
