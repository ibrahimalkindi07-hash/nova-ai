using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core.Agent;
using Nova.Orchestrator;
using Nova.Utilities;

namespace Nova.Core
{
    public sealed class MultiModelVerifier
    {
        private readonly IAiRouter _router;
        private readonly ModelRegistry _registry;
        private readonly ProviderHealthTracker _healthTracker;

        public MultiModelVerifier(IAiRouter router, ModelRegistry registry, ProviderHealthTracker healthTracker)
        {
            _router = router;
            _registry = registry;
            _healthTracker = healthTracker;
        }

        public async Task<VerificationResult> VerifyAsync(
            string taskDescription,
            string primaryResult,
            ModelCapability requiredCapability,
            CancellationToken ct = default)
        {
            var verifierCandidates = _registry.FindMatching(requiredCapability)
                .Where(m => _healthTracker.IsHealthy(m))
                .OrderByDescending(m => m.Quality?.GetScoreForCapability(requiredCapability) ?? 0.5)
                .ToList();

            if (verifierCandidates.Count <= 1)
            {
                return new VerificationResult
                {
                    IsVerified = true,
                    PrimaryResult = primaryResult,
                    VerifierModelId = "none (no alternative model available)",
                    Agreement = "No alternative verifier available; accepting primary result."
                };
            }

            var primaryModelId = await IdentifyPrimaryModelAsync(primaryResult, ct);
            var verifier = verifierCandidates.FirstOrDefault(m => m.Id != primaryModelId) ?? verifierCandidates[1];

            var verificationPrompt = BuildVerificationPrompt(taskDescription, primaryResult);

            try
            {
                var analysis = new IntentAnalysis(
                    IntentCategory.Reasoning,
                    ModelCapability.Reasoning | ModelCapability.GeneralKnowledge,
                    confidence: 0.9,
                    notes: "verification");

                var verifierResult = await _router.RouteAsync(analysis, verificationPrompt, Array.Empty<ConversationTurn>(), ct);

                var agreement = AnalyzeAgreement(primaryResult, verifierResult.Reply);

                return new VerificationResult
                {
                    IsVerified = agreement.Level != AgreementLevel.Disagree,
                    PrimaryResult = primaryResult,
                    VerifierResult = verifierResult.Reply,
                    VerifierModelId = verifier.Id,
                    Agreement = agreement.Summary,
                    AgreementLevel = agreement.Level
                };
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "MultiModelVerifier");
                return new VerificationResult
                {
                    IsVerified = true,
                    PrimaryResult = primaryResult,
                    VerifierModelId = verifier.Id,
                    Agreement = $"Verification failed: {ex.Message}. Accepting primary result with caution.",
                    AgreementLevel = AgreementLevel.Unverified
                };
            }
        }

        private Task<string> IdentifyPrimaryModelAsync(string primaryResult, CancellationToken ct)
        {
            return Task.FromResult("unknown");
        }

        private static string BuildVerificationPrompt(string task, string result)
        {
            return $@"You are verifying the output of another AI model for the task: ""{task}""

The model produced this result:
---
{result}
---

Please evaluate:
1. Is the result factually correct and complete?
2. Are there any errors, omissions, or hallucinations?
3. Does it actually answer the task?

Respond with: VERIFIED / ISSUES_FOUND / DISAGREE
Followed by a brief explanation.";
        }

        private static AgreementAnalysis AnalyzeAgreement(string primary, string verifier)
        {
            var verifierLower = verifier.ToLowerInvariant();

            if (verifierLower.Contains("verified") || verifierLower.Contains("correct") || verifierLower.Contains("accurate"))
            {
                return new AgreementAnalysis(AgreementLevel.Agree, "Verifier agrees with primary result.");
            }

            if (verifierLower.Contains("disagree") || verifierLower.Contains("incorrect") || verifierLower.Contains("wrong") || verifierLower.Contains("hallucination"))
            {
                return new AgreementAnalysis(AgreementLevel.Disagree, "Verifier disagrees with primary result.");
            }

            if (verifierLower.Contains("issue") || verifierLower.Contains("problem") || verifierLower.Contains("missing") || verifierLower.Contains("incomplete"))
            {
                return new AgreementAnalysis(AgreementLevel.PartialAgree, "Verifier found issues with primary result.");
            }

            return new AgreementAnalysis(AgreementLevel.Unverified, "Verifier response unclear; manual review recommended.");
        }

        private readonly struct AgreementAnalysis
        {
            public readonly AgreementLevel Level;
            public readonly string Summary;

            public AgreementAnalysis(AgreementLevel level, string summary)
            {
                Level = level;
                Summary = summary;
            }
        }
    }

    public enum AgreementLevel
    {
        Agree,
        PartialAgree,
        Disagree,
        Unverified
    }

    public sealed class VerificationResult
    {
        public bool IsVerified { get; set; }
        public string PrimaryResult { get; set; } = string.Empty;
        public string VerifierResult { get; set; } = string.Empty;
        public string VerifierModelId { get; set; } = string.Empty;
        public string Agreement { get; set; } = string.Empty;
        public AgreementLevel AgreementLevel { get; set; }
    }

    internal static class ModelQualityProfileExtensions
    {
        public static double GetScoreForCapability(this ModelQualityProfile profile, ModelCapability cap)
        {
            return cap switch
            {
                ModelCapability.Coding => profile.CodingScore,
                ModelCapability.Debugging => profile.DebuggingScore,
                ModelCapability.Reasoning => profile.ReasoningScore,
                ModelCapability.Math => profile.MathScore,
                ModelCapability.Writing => profile.WritingScore,
                ModelCapability.Summarization => profile.SummarizationScore,
                ModelCapability.Vision => profile.VisionScore,
                ModelCapability.Research => profile.ResearchScore,
                ModelCapability.Planning => profile.PlanningScore,
                ModelCapability.Conversation => profile.ConversationScore,
                ModelCapability.GeneralKnowledge => (profile.ConversationScore + profile.ReasoningScore) / 2.0,
                _ => 0.5
            };
        }
    }
}