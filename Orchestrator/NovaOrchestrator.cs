using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Core.Agent;
using Nova.CommandCenter;
using Nova.Utilities;

namespace Nova.Orchestrator
{
    /// <summary>
    /// Nova's central brain. Routes every request to the right
    /// subsystem:
    /// <list type="bullet">
    /// <item>Pending confirmations (yes/no resolving a previous
    ///   sensitive action) — handled first by
    ///   <see cref="IConfirmationGate"/>.</item>
    /// <item>PC commands (open/close/search/etc.) — handled by
    ///   <see cref="ILocalCommandHandler"/> directly, no AI in the
    ///   loop. These are deterministic and well-known.</item>
    /// <item>Automation requests (start a workflow, emergency
    ///   stop) — handled by <see cref="IAutomationEngine"/>
    ///   directly.</item>
    /// <item>Everything else (conversation, reasoning, research,
    ///   vision, image, complex objectives, multi-step tasks) —
    ///   routed to the <see cref="IAgent"/>, which plans, picks
    ///   tools, executes, observes, verifies, and replies.</item>
    /// </list>
    /// The legacy AI-router path is still wired in as a fallback
    /// for the case where no agent was provided (legacy / test
    /// composition).
    /// </summary>
    public class NovaOrchestrator
    {
        private const int MaxHistoryTurns = 12;

        private readonly IIntentClassifier _classifier;
        private readonly AiProviderRegistry _providers;
        private readonly ILocalCommandHandler _pcCommandHandler;
        private readonly ILanguageDetector _languageDetector;
        private readonly IConfirmationGate _confirmationGate;
        private readonly IAutomationEngine _automationEngine;
        private readonly IAiRouter? _aiRouter;
        private readonly IAgent? _agent;
        private readonly List<ConversationTurn> _history = new List<ConversationTurn>();

        public NovaOrchestrator(
            IIntentClassifier classifier,
            AiProviderRegistry providers,
            ILocalCommandHandler pcCommandHandler,
            ILanguageDetector languageDetector,
            IConfirmationGate confirmationGate,
            IAutomationEngine automationEngine,
            IAiRouter? aiRouter = null,
            IAgent? agent = null)
        {
            _classifier = classifier;
            _providers = providers;
            _pcCommandHandler = pcCommandHandler;
            _languageDetector = languageDetector;
            _confirmationGate = confirmationGate;
            _automationEngine = automationEngine;
            _aiRouter = aiRouter;
            _agent = agent;
        }

        public async Task<string> HandleUserInputAsync(string userInput)
        {
            if (string.IsNullOrWhiteSpace(userInput))
            {
                return string.Empty;
            }

            // A pending confirmation always wins.
            var (confirmationHandled, confirmationResult) = await _confirmationGate.TryResolveAsync(userInput);
            if (confirmationHandled)
            {
                var reply = confirmationResult ?? string.Empty;
                RecordTurn("user", userInput);
                RecordTurn("nova", reply);
                return reply;
            }

            return await HandleCoreAsync(userInput);
        }

        /// <summary>Live view of the conversation history (rolling, capped). Used by the agent's AI chat tool to give the AI real context.</summary>
        public IReadOnlyList<ConversationTurn> GetHistory() => _history.AsReadOnly();

        private async Task<string> HandleCoreAsync(string userInput)
        {
            NovaStateManager.SetState(NovaState.Thinking);
            NovaActivityBus.Publish("NOVA CORE", $"Processing: {userInput}");

            var analysis = _classifier.Classify(userInput);
            NovaActivityBus.Publish("ROUTER", $"Intent: {analysis.Category} (conf: {analysis.Confidence:P0})");

            string response;
            try
            {
                if (analysis.Category == IntentCategory.PcCommand)
                {
                    NovaActivityBus.Publish("SYSTEM", "Executing PC command");
                    response = await _pcCommandHandler.HandleAsync(userInput);
                }
                else if (analysis.Category == IntentCategory.Automation)
                {
                    NovaActivityBus.Publish("AUTOMATION", "Starting workflow");
                    response = await _automationEngine.HandleAutomationRequestAsync(userInput);
                }
                else if (_agent != null)
                {
                    NovaActivityBus.Publish("AGENT", "Delegating to agent");
                    response = await _agent.RunAsync(userInput, CancellationToken.None);
                }
                else
                {
                    NovaActivityBus.Publish("AI NETWORK", "Using legacy AI router");
                    response = await GetAiResponseAsync(analysis, userInput);
                }
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, $"Orchestrator handling ({analysis.Category})");
                NovaActivityBus.Publish("ERROR", $"Error: {ex.Message}");
                response = "Something went wrong while I was working on that.";
            }

            NovaActivityBus.Publish("NOVA CORE", "Response ready");
            RecordTurn("user", userInput);
            RecordTurn("nova", response);

            return response;
        }

        private async Task<string> GetAiResponseAsync(IntentAnalysis analysis, string userInput)
        {
            // Legacy path — used only when no IAgent was provided.
            var provider = _providers.GetProvider(analysis.Category);
            if (provider == null)
            {
                Logger.LogWarning($"No AI provider registered for {analysis.Category}; falling back to Conversation.");
                provider = _providers.GetProvider(IntentCategory.Conversation);
            }
            if (provider == null) return "I don't have an AI provider configured for that yet.";

            var providerInput = analysis.Category == IntentCategory.ImageGeneration
                ? userInput
                : WithLanguageInstruction(userInput);
            return await provider.GetResponseAsync(providerInput, _history);
        }

        private string WithLanguageInstruction(string userInput)
        {
            var language = _languageDetector.Detect(userInput);
            var instruction = language == SupportedLanguage.English
                ? "(Respond in English.)"
                : "(Respond in Urdu.)";
            return $"{instruction}\n\n{userInput}";
        }

        private void RecordTurn(string role, string text)
        {
            _history.Add(new ConversationTurn(role, text));
            while (_history.Count > MaxHistoryTurns)
            {
                _history.RemoveAt(0);
            }
        }
    }
}
