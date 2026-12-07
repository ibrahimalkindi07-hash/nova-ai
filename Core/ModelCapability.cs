using System;

namespace Nova.Core
{
    /// <summary>
    /// The kinds of tasks a model can handle. A model can declare any
    /// subset, and the AI router combines these flags with the request's
    /// required capabilities to pick a model that actually fits the
    /// current task — so a vision task is never sent to a model that
    /// hasn't declared Vision, and a code-debugging question never lands
    /// on a model that only does general conversation.
    ///
    /// Flags (not a single value) because real models legitimately do
    /// several things at once — a strong reasoning model is also good at
    /// math and explanation, a coding model is also good at debugging, etc.
    /// </summary>
    [Flags]
    public enum ModelCapability
    {
        None = 0,

        /// <summary>Casual back-and-forth, simple Q&amp;A, social chat.</summary>
        Conversation = 1 << 0,

        /// <summary>Writing, reviewing, or refactoring code.</summary>
        Coding = 1 << 1,

        /// <summary>Tracing a bug, finding a root cause, reading a stack trace.</summary>
        Debugging = 1 << 2,

        /// <summary>Step-by-step logical reasoning, careful analysis.</summary>
        Reasoning = 1 << 3,

        /// <summary>Math, calculus, formal proofs, derivations.</summary>
        Math = 1 << 4,

        /// <summary>Long-form writing, essays, tone-aware drafting.</summary>
        Writing = 1 << 5,

        /// <summary>Compressing a long text into a short summary.</summary>
        Summarization = 1 << 6,

        /// <summary>Research / current information via web tools.</summary>
        Research = 1 << 7,

        /// <summary>Looking at images/screenshots and explaining them.</summary>
        Vision = 1 << 8,

        /// <summary>Generating an image from a text prompt.</summary>
        ImageGeneration = 1 << 9,

        /// <summary>Multi-step planning, breaking a goal into ordered steps.</summary>
        Planning = 1 << 10,

        /// <summary>General world knowledge / fact answering.</summary>
        GeneralKnowledge = 1 << 11,

        /// <summary>Supports very long context windows (book-length input).</summary>
        LongContext = 1 << 12,
    }
}
