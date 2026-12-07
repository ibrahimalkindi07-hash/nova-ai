using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Utilities;

namespace Nova.Orchestrator
{
    /// <summary>
    /// Concrete <see cref="IAiRouter"/>. Picks the best
    /// <see cref="IAiModel"/> for a request by combining capability
    /// match, quality scores, conversation context, speed, cost,
    /// reliability, and the per-model priority the user (or
    /// configuration) set. Applies a fallback chain when the selected
    /// model fails so a single outage doesn't break the conversation.
    ///
    /// Selection rules, in order:
    /// <list type="number">
    /// <item>Hard-filter to models that declare every capability the
    /// request requires.</item>
    /// <item>Drop unhealthy models (per <see cref="ProviderHealthTracker"/>).</item>
    /// <item>Score the survivors; the highest score wins.</item>
    /// <item>If the winner fails, try the next-best surviving model,
    /// marking the failed one unhealthy after
    /// <see cref="ProviderHealthTracker"/>'s threshold.</item>
    /// </list>
    /// </summary>
    public class AiRouter : IAiRouter
    {
        // One attempt per candidate model before the router gives up
        // and returns a graceful "I couldn't reach my AI" message.
        // High enough that a momentary network blip doesn't immediately
        // fail the user; low enough that a totally-down model doesn't
        // hold up the reply for minutes.
        private const int MaxFallbackAttempts = 4;

        // Conversation context: if the recent history is dominated by
        // coding, the router tilts its coding-score weighting up for
        // the next turn, so e.g. "now refactor it" picks the same
        // coding model the previous turn did. Implemented as a small
        // bias applied to capability scores based on the last
        // user/nova turns — not stored, not persisted, not visible
        // anywhere outside this class.
        private const int RecentContextTurns = 4;
        private const double ContextBiasStrength = 0.15;

        private readonly ModelRegistry _registry;
        private readonly ProviderHealthTracker _health;

        public AiRouter(ModelRegistry registry, ProviderHealthTracker health)
        {
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _health = health ?? throw new ArgumentNullException(nameof(health));
        }

        public async Task<AiRouterResult> RouteAsync(
            IntentAnalysis analysis,
            string userInput,
            IReadOnlyList<ConversationTurn> history,
            CancellationToken cancellationToken = default)
        {
            if (analysis == null)
            {
                analysis = IntentAnalysis.Default(IntentCategory.Conversation, "no analysis supplied");
            }

            // Local / automation requests don't go to an AI model at
            // all — return a clear "this isn't an AI question" so a
            // misclassification somewhere upstream doesn't silently
            // burn an AI call.
            if (!analysis.RequiresAiModel)
            {
                return AiRouterResult.Unconfigured("That request doesn't need an AI model.");
            }

            var candidates = _registry.FindMatching(analysis.RequiredCapabilities);
            candidates = candidates.Where(_health.IsHealthy).ToList();

            if (candidates.Count == 0)
            {
                Logger.LogWarning(
                    $"[router] no healthy model matches required capabilities " +
                    $"{analysis.RequiredCapabilities} for category {analysis.Category}.");
                return AiRouterResult.Unconfigured(
                    "I don't have an AI model configured that can handle that kind of request yet.");
            }

            var contextBias = ComputeContextBias(history);
            var ranked = candidates
                .Select(m => new { Model = m, Score = ScoreModel(m, analysis, contextBias) })
                .OrderByDescending(x => x.Score)
                .ToList();

            var topScore = ranked[0].Score;
            Logger.LogInfo(
                $"[router] {analysis.Category} (caps={analysis.RequiredCapabilities}, " +
                $"conf={analysis.Confidence:0.00}): picked '{ranked[0].Model.Id}' " +
                $"(score {topScore:0.000}); {ranked.Count - 1} fallback(s) available.");

            string? lastError = null;
            for (int i = 0; i < ranked.Count && i < MaxFallbackAttempts; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var pick = ranked[i];

                try
                {
                    var reply = await pick.Model.InvokeAsync(userInput, history, cancellationToken);
                    if (!string.IsNullOrWhiteSpace(reply))
                    {
                        _health.RecordSuccess(pick.Model);

                        return new AiRouterResult(
                            reply: reply,
                            modelId: pick.Model.Id,
                            providerName: pick.Model.ProviderName,
                            usedFallback: i > 0,
                            fallbackReason: i > 0
                                ? $"primary '{ranked[0].Model.Id}' was skipped (rank {i + 1})"
                                : null);
                    }

                    // Empty reply is treated as a soft failure so the
                    // router can try the next model rather than
                    // returning a silent empty string to the user.
                    lastError = "empty reply";
                    Logger.LogWarning($"[router] model '{pick.Model.Id}' returned empty reply.");
                    _health.RecordFailure(pick.Model, new InvalidOperationException("empty reply"));
                }
                catch (OperationCanceledException)
                {
                    // Don't swallow a caller-initiated cancellation —
                    // let it bubble so the orchestrator can react to
                    // a stopped workflow.
                    throw;
                }
                catch (Exception ex)
                {
                    lastError = ex.GetType().Name;
                    var trippedUnhealthy = _health.RecordFailure(pick.Model, ex);
                    ErrorHandler.Handle(ex, $"AI router invoking '{pick.Model.Id}'");
                    if (trippedUnhealthy)
                    {
                        Logger.LogWarning(
                            $"[router] model '{pick.Model.Id}' just flipped to unhealthy; " +
                            $"continuing with fallback.");
                    }
                }
            }

            // Every fallback also failed.
            return AiRouterResult.Unconfigured(
                lastError == null
                    ? "I couldn't reach any of my AI models just now."
                    : $"I couldn't reach any of my AI models just now ({lastError}).");
        }

        /// <summary>
        /// Composite score for one model against the current request.
        /// Higher is better. Capability match is already a hard filter,
        /// so this score is about choosing the best of the matches.
        /// </summary>
        private static double ScoreModel(
            IAiModel model,
            IntentAnalysis analysis,
            ContextBias contextBias)
        {
            var quality = model.Quality ?? new ModelQualityProfile();

            // Average the model's per-axis scores across the
            // capabilities the request actually requires, then add a
            // small overall reliability/speed/cost term. A model that's
            // great at coding but bad at math shouldn't get a 1.0 on a
            // math request just because it does well on its own
            // preferred axis.
            double axisSum = 0;
            int axisCount = 0;
            foreach (var cap in EnumerateRequiredCapabilities(analysis.RequiredCapabilities))
            {
                var score = GetAxisScore(quality, cap);
                axisSum += score;
                axisCount++;
            }
            var axisScore = axisCount == 0 ? 0.5 : (axisSum / axisCount);

            // Context bias nudges the score up if the model matches
            // what the conversation has been doing lately — not a
            // huge factor, just a tie-breaker.
            var contextBonus = model.Capabilities.HasFlag(contextBias.PreferredCapability)
                ? ContextBiasStrength
                : 0.0;

            // Priority is the user's explicit "I want this one first"
            // dial — 0 = default, higher = preferred. Normalize into a
            // [0, 1] range assuming priorities typically sit in
            // 0..50 (the existing providers use 5/20/30/50), then
            // give it a small final weight.
            var priorityNormalized = Math.Clamp(model.Priority / 50.0, 0.0, 1.0);
            var priorityTerm = priorityNormalized * 0.10;

            // Reliability is always at least a small part of the score
            // — a flaky model shouldn't beat a steady one just because
            // the steady one is slightly slower.
            var reliabilityTerm = quality.ReliabilityScore * 0.10;

            return axisScore + contextBonus + priorityTerm + reliabilityTerm;
        }

        private static double GetAxisScore(ModelQualityProfile quality, ModelCapability cap)
        {
            return cap switch
            {
                ModelCapability.Coding => quality.CodingScore,
                ModelCapability.Debugging => quality.DebuggingScore,
                ModelCapability.Reasoning => quality.ReasoningScore,
                ModelCapability.Math => quality.MathScore,
                ModelCapability.Writing => quality.WritingScore,
                ModelCapability.Summarization => quality.SummarizationScore,
                ModelCapability.Vision => quality.VisionScore,
                ModelCapability.Research => quality.ResearchScore,
                ModelCapability.Planning => quality.PlanningScore,
                ModelCapability.Conversation => quality.ConversationScore,
                ModelCapability.ImageGeneration => 0.8, // any model that declares image gen is presumed competent at it
                ModelCapability.GeneralKnowledge => (quality.ConversationScore + quality.ReasoningScore) / 2.0,
                ModelCapability.LongContext => Math.Min(1.0, quality.MaxContextTokens / 100_000.0),
                _ => 0.4
            };
        }

        private static IEnumerable<ModelCapability> EnumerateRequiredCapabilities(ModelCapability required)
        {
            // LongContext isn't a skill, it's a context-window hint,
            // so don't include it in the per-axis scoring — it'd
            // penalize every model that doesn't happen to declare it
            // even though they could still hold the user's actual
            // request.
            foreach (var cap in (ModelCapability[])Enum.GetValues(typeof(ModelCapability)))
            {
                if (cap == ModelCapability.None || cap == ModelCapability.LongContext)
                {
                    continue;
                }
                if (required.HasFlag(cap))
                {
                    yield return cap;
                }
            }
        }

        /// <summary>
        /// Looks at the last few turns of conversation to decide which
        /// capability the conversation has been about lately, so a
        /// follow-up ("now refactor it") naturally lands on the same
        /// kind of model the previous turn did.
        /// </summary>
        private static ContextBias ComputeContextBias(IReadOnlyList<ConversationTurn> history)
        {
            if (history == null || history.Count == 0)
            {
                return ContextBias.None;
            }

            // Look at the most recent N turns, in order; if any of them
            // was a coding/reasoning/etc. turn, that's the bias. This
            // is intentionally simple — the bias only nudges the score
            // by a small amount, so a wrong guess just means the router
            // considers the next best model almost as strongly.
            var recent = history.Skip(Math.Max(0, history.Count - RecentContextTurns)).ToList();
            foreach (var turn in recent.Reverse<ConversationTurn>())
            {
                var text = (turn.Text ?? string.Empty).ToLowerInvariant();
                if (text.Length == 0)
                {
                    continue;
                }

                if (ContainsAny(text, "code", "function", "bug", "compile", "refactor", "class ", "method"))
                {
                    return new ContextBias(ModelCapability.Coding);
                }
                if (ContainsAny(text, "math", "calculate", "derivative", "integral", "prove", "theorem"))
                {
                    return new ContextBias(ModelCapability.Math);
                }
                if (ContainsAny(text, "explain", "why does", "why is", "reasoning"))
                {
                    return new ContextBias(ModelCapability.Reasoning);
                }
                if (ContainsAny(text, "image", "screenshot", "picture", "photo"))
                {
                    return new ContextBias(ModelCapability.Vision);
                }
                if (ContainsAny(text, "write", "draft", "compose", "essay"))
                {
                    return new ContextBias(ModelCapability.Writing);
                }
            }
            return ContextBias.None;
        }

        private static bool ContainsAny(string text, params string[] needles)
        {
            foreach (var n in needles)
            {
                if (text.Contains(n, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private readonly struct ContextBias
        {
            public ModelCapability PreferredCapability { get; }
            public static ContextBias None => new ContextBias(ModelCapability.None);
            public ContextBias(ModelCapability cap) { PreferredCapability = cap; }
        }
    }
}
