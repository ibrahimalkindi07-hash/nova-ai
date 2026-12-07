using System.Linq;
using Nova.Core;

namespace Nova.Language
{
    /// <summary>
    /// Detects English vs Urdu by script rather than vocabulary: Urdu is
    /// written in a Perso-Arabic script (Unicode block U+0600–U+06FF)
    /// that never overlaps with Latin letters, which makes this reliable
    /// even for sentences that mix the two languages — whichever script
    /// has more characters wins. Deliberately simple, and lives entirely
    /// behind ILanguageDetector so a more capable detector (e.g. one that
    /// also recognizes Urdu written in Roman/Latin script, which this one
    /// cannot distinguish from English) can replace it later without
    /// touching anything that uses it.
    /// </summary>
    public class ScriptLanguageDetector : ILanguageDetector
    {
        private readonly SupportedLanguage _fallback;

        public ScriptLanguageDetector(SupportedLanguage fallback = SupportedLanguage.Urdu)
        {
            _fallback = fallback;
        }

        public SupportedLanguage Detect(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return _fallback;
            }

            var urduScriptCount = text.Count(IsUrduScriptCharacter);
            var latinLetterCount = text.Count(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'));

            if (urduScriptCount == 0 && latinLetterCount == 0)
            {
                // No language-bearing characters at all (digits, punctuation only).
                return _fallback;
            }

            return urduScriptCount >= latinLetterCount ? SupportedLanguage.Urdu : SupportedLanguage.English;
        }

        private static bool IsUrduScriptCharacter(char c)
        {
            return c >= '\u0600' && c <= '\u06FF';
        }
    }
}
