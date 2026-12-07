using System;

namespace Nova.Core
{
    /// <summary>
    /// The richer classification result the Orchestrator now expects
    /// from <see cref="IIntentClassifier"/>. Extends the legacy single
    /// <see cref="IntentCategory"/> with the capability hints the AI
    /// router uses to pick a real model — the user said "look at this
    /// screenshot," the classifier returns Coding (because the legacy
    /// category is "general"), and the router reads the Vision
    /// capability hint to actually pick a vision-capable model.
    ///
    /// The legacy IntentCategory is preserved so all the existing
    /// routing (PcCommand → local, Automation → engine, etc.) still
    /// works exactly as before; the new fields are pure additions for
    /// the AI router.
    /// </summary>
    public class IntentAnalysis
    {
        public IntentCategory Category { get; }
        public ModelCapability RequiredCapabilities { get; }
        public double Confidence { get; }
        public string Notes { get; }

        public IntentAnalysis(
            IntentCategory category,
            ModelCapability requiredCapabilities = ModelCapability.None,
            double confidence = 1.0,
            string notes = "")
        {
            Category = category;
            RequiredCapabilities = requiredCapabilities;
            Confidence = Math.Clamp(confidence, 0.0, 1.0);
            Notes = notes ?? string.Empty;
        }

        /// <summary>True when this analysis describes a request that should be answered by an AI model at all.</summary>
        public bool RequiresAiModel => Category != IntentCategory.PcCommand
                                     && Category != IntentCategory.Automation;

        /// <summary>
        /// Build the default analysis for a category, deriving the
        /// obvious capability set so callers don't have to spell out the
        /// common cases. Conversation → Conversation/GeneralKnowledge;
        /// Coding → Coding/Debugging; Reasoning → Reasoning/Math; etc.
        /// </summary>
        public static IntentAnalysis Default(IntentCategory category, string notes = "")
        {
            var caps = category switch
            {
                IntentCategory.Coding => ModelCapability.Coding | ModelCapability.Debugging | ModelCapability.GeneralKnowledge,
                IntentCategory.Reasoning => ModelCapability.Reasoning | ModelCapability.Math | ModelCapability.GeneralKnowledge,
                IntentCategory.Conversation => ModelCapability.Conversation | ModelCapability.GeneralKnowledge,
                IntentCategory.ImageGeneration => ModelCapability.ImageGeneration,
                _ => ModelCapability.None
            };
            return new IntentAnalysis(category, caps, 0.6, notes);
        }
    }
}
