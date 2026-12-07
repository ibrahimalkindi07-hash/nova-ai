namespace Nova.Core
{
    /// <summary>
    /// Contract for detecting which language a piece of text is written
    /// in. Rule-based today; swappable later for something smarter
    /// (e.g. a model-based detector, or one that also recognizes Urdu
    /// written in Roman/Latin script) without changing anything that
    /// calls it.
    /// </summary>
    public interface ILanguageDetector
    {
        /// <summary>
        /// Best-guess language for the given text. For mixed/code-switched
        /// input, returns whichever language appears to dominate, so
        /// Nova always has a single language to reply in.
        /// </summary>
        SupportedLanguage Detect(string text);
    }
}
