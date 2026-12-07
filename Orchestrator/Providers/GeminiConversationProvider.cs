using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Nova.Configuration;
using Nova.Core;
using Nova.Utilities;

namespace Nova.Orchestrator.Providers
{
    /// <summary>
    /// Handles general conversation via Google's Gemini API. Same
    /// key-failover pattern as the other providers: try each
    /// configured Gemini key in order on a 401/403/429, fall
    /// through to the next; let the AI router's normal failure
    /// path take over for transient errors.
    /// </summary>
    public class GeminiConversationProvider : IAiProvider, IDisposable
    {
        private const string ApiUrlTemplate =
            "https://generativelanguage.googleapis.com/v1beta/models/{0}:generateContent?key={1}";

        private const string SystemPrompt =
            "You are Nova, a friendly personal AI orchestrator having a natural, " +
            "conversational back-and-forth. Keep replies concise and easy to speak aloud.";

        private readonly HttpClient _httpClient = new HttpClient();
        private readonly ModelConfig _config;
        private readonly IApiKeysProvider _keys;
        private readonly IReadOnlyList<IAiModel> _models;

        public string Name => "Gemini Conversation";
        public IntentCategory Category => IntentCategory.Conversation;

        public GeminiConversationProvider(ModelConfig config, IApiKeysProvider keys)
        {
            _config = config;
            _keys = keys;

            var conversationModel = _config.GeminiModel;
            var visionModel = "gemini-1.5-pro"; // Supports vision

            _models = new IAiModel[]
            {
                new ProviderModel(
                    id: $"google/{conversationModel}",
                    displayName: $"Google {conversationModel}",
                    provider: this,
                    capabilities: ModelCapability.Conversation
                                | ModelCapability.GeneralKnowledge
                                | ModelCapability.Summarization
                                | ModelCapability.Planning,
                    quality: new ModelQualityProfile
                    {
                        ConversationScore = 0.9,
                        SummarizationScore = 0.8,
                        PlanningScore = 0.7,
                        SpeedScore = 0.9,
                        CostScore = 0.9,
                        ReliabilityScore = 0.8,
                        MaxContextTokens = 1_000_000
                    },
                    priority: 5),
                // Vision-capable model for screen awareness
                new ProviderModel(
                    id: $"google/{visionModel}",
                    displayName: $"Google {visionModel} (Vision)",
                    provider: this,
                    capabilities: ModelCapability.Vision
                                | ModelCapability.Reasoning
                                | ModelCapability.Conversation
                                | ModelCapability.GeneralKnowledge,
                    quality: new ModelQualityProfile
                    {
                        VisionScore = 0.9,
                        ReasoningScore = 0.85,
                        ConversationScore = 0.9,
                        SpeedScore = 0.8,
                        CostScore = 0.7,
                        ReliabilityScore = 0.85,
                        MaxContextTokens = 2_000_000
                    },
                    priority: 10)
            };
        }

        public IReadOnlyList<IAiModel> GetAvailableModels() => _models;

        public async Task<string> GetResponseAsync(string userInput, IReadOnlyList<ConversationTurn> history)
        {
            var keys = _keys.GetKeys(ProviderKind.Gemini);
            if (keys.Count == 0)
            {
                return "I don't have a Gemini API key configured. Open the Settings panel and add one.";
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
                    Logger.LogWarning($"Gemini key '{entry.Label}' failed ({ex.GetType().Name}); trying next key.");
                    lastException = ex;
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, "Gemini conversation request");
                    throw;
                }
            }

            ErrorHandler.Handle(lastException!, "Gemini conversation request (all keys failed)");
            return "None of my Gemini API keys were accepted. Open Settings to check them.";
        }

        private async Task<string> InvokeOnceAsync(
            string apiKey,
            string userInput,
            IReadOnlyList<ConversationTurn> history)
        {
            var contents = new List<object>();
            foreach (var turn in history)
            {
                contents.Add(new
                {
                    role = turn.Role == "user" ? "user" : "model",
                    parts = new[] { new { text = turn.Text } }
                });
            }
            contents.Add(new { role = "user", parts = new[] { new { text = userInput } } });

            var requestBody = new
            {
                contents,
                systemInstruction = new { parts = new[] { new { text = SystemPrompt } } }
            };
            var json = JsonSerializer.Serialize(requestBody);

            var url = string.Format(ApiUrlTemplate, _config.GeminiModel, apiKey);

            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");

            using var response = await _httpClient.SendAsync(request);
            var responseBody = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"Gemini returned {(int)response.StatusCode} {response.ReasonPhrase}");
            }

            using var doc = JsonDocument.Parse(responseBody);
            var text = doc.RootElement
                .GetProperty("candidates")[0]
                .GetProperty("content")
                .GetProperty("parts")[0]
                .GetProperty("text")
                .GetString();

            return text ?? "I didn't get a usable response from my conversational AI.";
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
