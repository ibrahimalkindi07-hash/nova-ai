namespace Nova.Configuration
{
    /// <summary>
    /// Holds AI model configuration. API keys are placeholders only.
    /// </summary>
    public class ModelConfig
    {
        public string DefaultModel { get; set; } = "";
        public string OpenAiApiKey { get; set; } = "YOUR_OPENAI_API_KEY_HERE";
        public string GeminiApiKey { get; set; } = "YOUR_GEMINI_API_KEY_HERE";
        public string AnthropicApiKey { get; set; } = "YOUR_ANTHROPIC_API_KEY_HERE";

        // Model names live here (rather than hardcoded in each provider)
        // since provider lineups change independently of Nova itself —
        // update these as newer models become available.
        public string OpenAiCodingModel { get; set; } = "gpt-4o-mini";
        public string OpenAiImageModel { get; set; } = "dall-e-3";
        public string GeminiModel { get; set; } = "gemini-1.5-flash";
        public string AnthropicModel { get; set; } = "claude-3-5-sonnet-20241022";
    }
}
