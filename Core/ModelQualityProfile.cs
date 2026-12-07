namespace Nova.Core
{
    /// <summary>
    /// A modeler's view of how good a particular model is at each
    /// dimension that matters when the AI router has to choose between
    /// models for a real request. Every score is on a 0.0–1.0 scale, with
    /// no particular scale being a "right answer" — these are relative
    /// weights Nova uses to pick the best model for the current task,
    /// not benchmark claims.
    ///
    /// Defaults are deliberately conservative: a model that the human
    /// doesn't know enough about yet just registers as "okay at
    /// everything," which still lets it serve a request but won't make
    /// the router prefer it over a well-described specialist.
    /// </summary>
    public class ModelQualityProfile
    {
        public double CodingScore { get; set; } = 0.5;
        public double ReasoningScore { get; set; } = 0.5;
        public double MathScore { get; set; } = 0.5;
        public double WritingScore { get; set; } = 0.5;
        public double VisionScore { get; set; } = 0.0;
        public double ResearchScore { get; set; } = 0.5;
        public double SummarizationScore { get; set; } = 0.5;
        public double PlanningScore { get; set; } = 0.5;
        public double DebuggingScore { get; set; } = 0.5;
        public double ConversationScore { get; set; } = 0.5;

        /// <summary>
        /// Higher = faster expected response. 1.0 is near-instant, 0.0 is
        /// a model that takes many seconds for a typical request.
        /// </summary>
        public double SpeedScore { get; set; } = 0.5;

        /// <summary>
        /// Higher = cheaper per request. 1.0 is essentially free, 0.0 is
        /// a model the user only wants invoked when nothing cheaper can
        /// do the job.
        /// </summary>
        public double CostScore { get; set; } = 0.5;

        /// <summary>
        /// Higher = more consistently available / fewer transient
        /// failures. Used to break ties and to bias against flaky models
        /// when a more reliable alternative fits the same capability.
        /// </summary>
        public double ReliabilityScore { get; set; } = 0.7;

        /// <summary>
        /// Approximate context window, in tokens. Used to make sure a
        /// model isn't picked for a request that obviously exceeds what
        /// it can hold in context — a routing guardrail, not a guarantee.
        /// </summary>
        public int MaxContextTokens { get; set; } = 8000;
    }
}
