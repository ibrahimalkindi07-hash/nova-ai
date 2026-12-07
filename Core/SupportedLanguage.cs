namespace Nova.Core
{
    /// <summary>
    /// Languages Nova's language layer currently understands. Kept to
    /// exactly the two requested for now — extending this to a third
    /// language later only means adding a case in ScriptLanguageDetector
    /// (or replacing it with a smarter detector), not touching anything
    /// that consumes SupportedLanguage.
    /// </summary>
    public enum SupportedLanguage
    {
        English,
        Urdu
    }
}
