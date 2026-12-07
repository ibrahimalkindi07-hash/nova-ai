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
    /// Handles reasoning and educational/school-work requests via
    /// Anthropic's Messages API. Same key-failover pattern as the
    /// OpenAI providers: try each configured Anthropic key in order
    /// on a 401/403, fall through to the next; let the AI router
    /// decide when to mark the model unhealthy on transient failures.
    /// </summary>
    public class AnthropicReasoningProvider : IAiProvider, IDisposable
    {
        private const string ApiUrl = "https://api.anthropic.com/v1/messages";
        private const string AnthropicVersion = "2023-06-01";
        private const int MaxTokens = 1024;
        private const string SystemPrompt =
            "You are Nova's reasoning and education specialist. Explain " +
            "things step by step, help with schoolwork, and reason carefully " +
            "through problems.";

        private readonly HttpClient _httpClient = new HttpClient();
        private readonly ModelConfig _config;
        private readonly IApiKeysProvider _keys;
        private readonly IReadOnlyList<IAiModel> _models;

        public string Name => "Anthropic Reasoning";
        public IntentCategory Category => IntentCategory.Reasoning;

        public AnthropicReasoningProvider(ModelConfig config, IApiKeysProvider keys)
        {
            _config = config;
            _keys = keys;

            var reasoningModel = _config.AnthropicModel;
            var visionModel = "claude-3-5-sonnet-20241022"; // Supports vision

            _models = new IAiModel[]
            {
                new ProviderModel(
                    id: $"anthropic/{reasoningModel}",
                    displayName: $"Anthropic {reasoningModel}",
                    provider: this,
                    capabilities: ModelCapability.Reasoning
                                | ModelCapability.Math
                                | ModelCapability.Writing
                                | ModelCapability.Summarization
                                | ModelCapability.Planning
                                | ModelCapability.Conversation
                                | ModelCapability.GeneralKnowledge
                                | ModelCapability.Coding
                                | ModelCapability.Debugging,
                    quality: new ModelQualityProfile
                    {
                        CodingScore = 0.8,
                        DebuggingScore = 0.8,
                        ReasoningScore = 0.95,
                        MathScore = 0.9,
                        WritingScore = 0.9,
                        SummarizationScore = 0.9,
                        PlanningScore = 0.9,
                        ConversationScore = 0.85,
                        SpeedScore = 0.7,
                        CostScore = 0.5,
                        ReliabilityScore = 0.9,
                        MaxContextTokens = 200_000
                    },
                    priority: 30),
                // Vision-capable model for screen awareness
                new ProviderModel(
                    id: $"anthropic/{visionModel}",
                    displayName: $"Anthropic {visionModel} (Vision)",
                    provider: this,
                    capabilities: ModelCapability.Vision
                                | ModelCapability.Reasoning
                                | ModelCapability.Coding
                                | ModelCapability.Conversation
                                | ModelCapability.GeneralKnowledge,
                    quality: new ModelQualityProfile
                    {
                        VisionScore = 0.95,
                        ReasoningScore = 0.95,
                        CodingScore = 0.85,
                        ConversationScore = 0.9,
                        SpeedScore = 0.65,
                        CostScore = 0.4,
                        ReliabilityScore = 0.9,
                        MaxContextTokens = 200_000
                    },
                    priority: 35)
            };
        }

        public IReadOnlyList<IAiModel> GetAvailableModels() => _models;

        public async Task<string> GetResponseAsync(string userInput, IReadOnlyList<ConversationTurn> history)
        {
            var keys = _keys.GetKeys(ProviderKind.Anthropic);
            if (keys.Count == 0)
            {
                return "I don't have an Anthropic API key configured. Open the Settings panel and add one.";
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
                    Logger.LogWarning($"Anthropic key '{entry.Label}' failed ({ex.GetType().Name}); trying next key.");
                    lastException = ex;
                }
                catch (Exception ex)
                {
                    ErrorHandler.Handle(ex, "Anthropic reasoning request");
                    throw;
                }
            }

            ErrorHandler.Handle(lastException!, "Anthropic reasoning request (all keys failed)");
            return "None of my Anthropic API keys were accepted. Open Settings to check them.";
        }

        private async Task<string> InvokeOnceAsync(
            string apiKey,
            string userInput,
            IReadOnlyList<ConversationTurn> history)
        {
            var messages = new List<object>();
            foreach (var turn in history)
            {
                messages.Add(new { role = turn.Role == "user" ? "user" : "assistant", content = turn.Text });
            }
            messages.Add(new { role = "user", content = userInput });

            var requestBody = new
            {
                model = _config.AnthropicModel,
                max_tokens = MaxTokens,
                system = SystemPrompt,
                messages
            };
            var json = JsonSerializer.Serialize(requestBody);

            using var request = new HttpRequestMessage(HttpMethod.Post, ApiUrl);
            request.Headers.Add("x-api-key", apiKey);
            request.Headers.Add("anthropic-version", AnthropicVersion);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");

            using var response = await _httpClient.SendAsync(request);
            var responseBody = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"Anthropic returned {(int)response.StatusCode} {response.ReasonPhrase}");
            }

            using var doc = JsonDocument.Parse(responseBody);
            var text = doc.RootElement
                .GetProperty("content")[0]
                .GetProperty("text")
                .GetString();

            return text ?? "I didn't get a usable response from my reasoning AI.";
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
