using System;
using System.Linq;
using Nova.Core;

namespace Nova.Orchestrator
{
    /// <summary>
    /// Rule-based first pass at intent classification: cheap, instant, and
    /// needs no network round-trip before Nova even knows which AI to
    /// ask. Lives entirely behind <see cref="IIntentClassifier"/>, so a
    /// smarter (e.g. model-based) classifier can replace it later
    /// without changing the Orchestrator or any provider.
    ///
    /// Returns a richer <see cref="IntentAnalysis"/> than the legacy
    /// single-category result: along with the category it also reports
    /// the model capabilities the request actually needs, so the AI
    /// router can pick a model that has them (vision vs. math vs.
    /// coding) rather than always falling back to a generic
    /// conversation model.
    /// </summary>
    public class KeywordIntentClassifier : IIntentClassifier
    {
        // Checked first, and only against the start of the utterance,
        // since PC commands are almost always short imperative phrases
        // ("open notepad", "turn off wifi") rather than something that
        // merely mentions these words in passing. "start " deliberately
        // lives under Automation instead (see below), not here.
        private static readonly string[] PcCommandLeadingPhrases =
        {
            "open ", "close ", "launch ", "quit ", "exit ",
            "shut down", "shutdown", "restart", "reboot",
            "turn on", "turn off", "mute", "unmute",
            "volume up", "volume down", "increase the volume", "lower the volume",
            "take a screenshot", "lock my screen", "lock the screen",
            "minimize", "maximize", "switch to",
            "search for ", "search files for ", "find file ", "find files ", "find a file ",
            "create a folder", "create folder", "make a new folder", "make a folder", "new folder",
            "rename ", "copy ",
            "sleep", "go to sleep", "wake up", "wake nova",
            "deep search",
            "voice one", "voice 1", "voice two", "voice 2", "voice three", "voice 3",
            "red voice", "green voice", "orange voice", "switch to voice", "switch to the red", "switch to the green", "switch to the orange",
            "show architecture", "show the architecture", "show connection diagram", "show connections",
            "how are you connected", "how is nova connected", "show me how nova is connected",
            "hide architecture", "hide the architecture", "hide connections"
        };

        // Automation requests (10.1B follow-up, Phase 11): starting a
        // named workflow, or stopping whatever is currently running.
        // Checked before PcCommandLeadingPhrases so "start " never falls
        // through to the generic PC-command path.
        private static readonly string[] AutomationLeadingPhrases =
        {
            "start ", "run workflow ", "run the workflow ", "begin workflow "
        };

        private static readonly string[] EmergencyStopPhrases =
        {
            "emergency stop", "stop everything", "cancel the workflow",
            "cancel workflow", "abort workflow", "stop the workflow"
        };

        private static readonly string[] CodingKeywords =
        {
            "code", "coding", "function", "bug", "debug", "compile", "compiler",
            "algorithm", "refactor", "script", "python", "javascript", "typescript",
            "c#", "c++", "java ", "html", "css", "sql", "api", "regex", "exception",
            "stack trace", "repository", "git ", "variable", "class ", "method",
            "syntax error"
        };

        private static readonly string[] ImageGenerationKeywords =
        {
            "draw ", "generate an image", "generate a picture", "create an image",
            "create a picture", "image of", "picture of", "illustrate", "illustration of",
            "generate art", "design a logo", "wallpaper of", "paint a", "sketch a"
        };

        private static readonly string[] ReasoningKeywords =
        {
            "explain", "why does", "why is", "homework", "solve", "math problem",
            "essay", "study", "exam", "calculus", "physics", "chemistry", "biology",
            "prove that", "derive", "summarize this chapter", "thesis", "theorem",
            "history of", "define ", "what is the meaning of"
        };

        // Vision / image-analysis phrases. The legacy image-generation
        // list above covers *creating* images; this list is for
        // *looking at* an image the user is attaching / referring to.
        private static readonly string[] VisionKeywords =
        {
            "look at this", "look at the screenshot", "look at this image",
            "look at this picture", "look at this photo", "what is in this image",
            "what is in this picture", "what's in this image", "what's in this picture",
            "describe this image", "describe this picture", "describe this screenshot",
            "what does this image show", "what does this picture show",
            "read this screenshot", "read this image", "screenshot", "attach"
        };

        private static readonly string[] ScreenAwarenessKeywords =
        {
            "look at my screen", "what's on my screen", "what is on my screen",
            "read my screen", "analyze my screen", "describe my screen",
            "check my screen", "see my screen", "view my screen",
            "screen capture", "capture my screen", "take a screenshot",
            "is there an error on my screen", "error on screen", "what error",
            "read code on screen", "code on screen", "what code"
        };

        // Background automation phrases - for tasks that should run in the background
        private static readonly string[] BackgroundAutomationKeywords =
        {
            "in the background", "background task", "run in background",
            "send a message", "send message to", "message ",
            "upload to youtube", "upload video", "post to youtube",
            "schedule for", "at ", "pm", "am",
            "automate ", "automation ", "background automation"
        };

        // Parallel/multi-task phrases
        private static readonly string[] ParallelTaskKeywords =
        {
            "multiple tasks", "parallel tasks", "run in parallel", "at the same time",
            "simultaneously", "concurrently", "multi task", "multi-task",
            "what are you doing", "what tasks", "list tasks", "show tasks",
            "stop task", "pause task", "resume task", "cancel task",
            "task status", "task list", "active tasks"
        };

        // Research / current-information phrases. The router uses these
        // to prefer a model that has the Research capability (and is
        // allowed to call out to a search backend) over a closed
        // general-knowledge model.
        private static readonly string[] ResearchKeywords =
        {
            "what happened today", "what happened in the news", "latest news",
            "current news", "news today", "today's news", "this week", "right now",
            "currently", "stock price", "share price", "weather in ", "forecast for ",
            "latest version of", "new release", "just released", "breaking"
        };

        // Writing / drafting / summarization phrases. The router
        // prefers a model with a high WritingScore for these.
        private static readonly string[] WritingKeywords =
        {
            "write me ", "draft ", "compose ", "rewrite ", "polish ",
            "proofread", "make this sound", "make it more formal", "make it more casual",
            "email to", "cover letter", "blog post", "tweet", "linkedin post"
        };

        // Planning / multi-step phrases.
        private static readonly string[] PlanningKeywords =
        {
            "plan my ", "plan a ", "plan the ", "schedule ", "step by step",
            "roadmap", "outline ", "break this down", "how should i approach",
            "how should we approach", "strategy for ", "give me a plan"
        };

        // Math-only (in addition to "math problem" in ReasoningKeywords).
        private static readonly string[] MathKeywords =
        {
            "calculate", "compute", "derivative of", "integral of", "solve for x",
            "quadratic", "algebra", "trigonometry", "probability", "statistics",
            "sum of", "factorial", "logarithm"
        };

        public IntentAnalysis Classify(string userInput)
        {
            var text = (userInput ?? string.Empty).Trim().ToLowerInvariant();

            if (text.Length == 0)
            {
                return IntentAnalysis.Default(IntentCategory.Conversation, "empty input");
            }

            if (Array.IndexOf(EmergencyStopPhrases, text) >= 0 ||
                AutomationLeadingPhrases.Any(phrase => text.StartsWith(phrase, StringComparison.Ordinal)))
            {
                return new IntentAnalysis(
                    IntentCategory.Automation,
                    ModelCapability.None,
                    confidence: 0.95,
                    notes: "matched automation phrase");
            }

            if (PcCommandLeadingPhrases.Any(phrase => text.StartsWith(phrase, StringComparison.Ordinal)))
            {
                return new IntentAnalysis(
                    IntentCategory.PcCommand,
                    ModelCapability.None,
                    confidence: 0.95,
                    notes: "matched pc-command leading phrase");
            }

            // Image generation: a model-level ask to create art.
            // Checked before generic "image" mentions so a "look at this
            // image" request falls into Vision (below) instead of being
            // misread as a request to *generate* one.
            if (ImageGenerationKeywords.Any(text.Contains))
            {
                return new IntentAnalysis(
                    IntentCategory.ImageGeneration,
                    ModelCapability.ImageGeneration,
                    confidence: 0.85,
                    notes: "matched image-generation keyword");
            }

            // Screen Awareness: explicit request to look at/analyze the user's screen
            // Checked before generic vision keywords so "look at my screen" falls here
            if (ScreenAwarenessKeywords.Any(text.Contains))
            {
                return new IntentAnalysis(
                    IntentCategory.ScreenAwareness,
                    ModelCapability.Vision | ModelCapability.Reasoning | ModelCapability.GeneralKnowledge,
                    confidence: 0.95,
                    notes: "matched screen-awareness keyword");
            }

            // The category decision + the capability hints are computed
            // from the same keyword lists so the router sees consistent
            // information either way. Vision and Research are pure
            // capability hints — they don't change the legacy
            // IntentCategory, only what the AI router looks for.
            var category = IntentCategory.Conversation;
            var capabilities = ModelCapability.Conversation | ModelCapability.GeneralKnowledge;
            var matchedSignals = new System.Collections.Generic.List<string>();

            if (CodingKeywords.Any(text.Contains))
            {
                category = IntentCategory.Coding;
                capabilities |= ModelCapability.Coding | ModelCapability.Debugging;
                matchedSignals.Add("coding");
            }
            else if (ReasoningKeywords.Any(text.Contains))
            {
                category = IntentCategory.Reasoning;
                capabilities |= ModelCapability.Reasoning;
                matchedSignals.Add("reasoning");
            }

            if (MathKeywords.Any(text.Contains))
            {
                capabilities |= ModelCapability.Math;
                matchedSignals.Add("math");
            }

            if (WritingKeywords.Any(text.Contains))
            {
                capabilities |= ModelCapability.Writing | ModelCapability.Summarization;
                matchedSignals.Add("writing");
            }

            if (PlanningKeywords.Any(text.Contains))
            {
                capabilities |= ModelCapability.Planning;
                matchedSignals.Add("planning");
            }

            if (VisionKeywords.Any(text.Contains))
            {
                capabilities |= ModelCapability.Vision;
                matchedSignals.Add("vision");
            }

            if (ResearchKeywords.Any(text.Contains))
            {
                capabilities |= ModelCapability.Research;
                matchedSignals.Add("research");
            }

            if (BackgroundAutomationKeywords.Any(text.Contains))
            {
                capabilities |= ModelCapability.Vision | ModelCapability.Reasoning | ModelCapability.Planning | ModelCapability.GeneralKnowledge;
                matchedSignals.Add("background_automation");
            }

            if (ParallelTaskKeywords.Any(text.Contains))
            {
                capabilities |= ModelCapability.Reasoning | ModelCapability.Planning | ModelCapability.GeneralKnowledge;
                matchedSignals.Add("parallel_tasks");
            }

            // "summarize" with no other strong signal is a summarization
            // task — keep the category as Conversation but add the
            // capability hint so the router prefers a model that's
            // actually good at it.
            if (text.Contains("summarize") || text.Contains("summary"))
            {
                capabilities |= ModelCapability.Summarization;
                matchedSignals.Add("summarization");
            }

            // A long, descriptive utterance (> ~140 chars) is a strong
            // signal the user wants a thoughtful answer, not a quick
            // chat — raise the model's "needs long context" hint so the
            // router prefers a model that holds it well.
            if (text.Length > 140)
            {
                capabilities |= ModelCapability.LongContext;
                matchedSignals.Add("long-input");
            }

            var confidence = matchedSignals.Count == 0 ? 0.4 : Math.Min(0.95, 0.55 + (matchedSignals.Count * 0.1));
            var notes = matchedSignals.Count == 0
                ? "no specific keyword matched; defaulting to conversation"
                : "matched: " + string.Join(", ", matchedSignals);

            return new IntentAnalysis(category, capabilities, confidence, notes);
        }
    }
}
