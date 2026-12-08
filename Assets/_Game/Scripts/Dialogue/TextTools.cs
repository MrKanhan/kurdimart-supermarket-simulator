using System.Text.RegularExpressions;

namespace KurdiMart.Dialogue
{
    /// <summary>Detects whether typed text is English, Arabic or Kurdish Sorani.</summary>
    public static class LanguageDetector
    {
        // Letters Sorani uses and Arabic does not (ڕ ڵ ۆ ێ ە پ چ ژ گ ڤ, Kurdish ک and ی forms).
        static readonly Regex s_Sorani = new Regex("[ڕڵۆێەپچژگڤکی]");
        // Letters and marks Arabic uses and Sorani does not (Arabic kaf and yeh, ta marbuta,
        // alef maksura, hamza on alef, tanween and harakat, ث ذ ض ظ).
        static readonly Regex s_ArabicOnly = new Regex("[كيةىأإثذضظ\u064B-\u0652]");
        static readonly Regex s_Arabic = new Regex("[؀-ۿ]");
        static readonly Regex s_Latin = new Regex("[A-Za-z]");

        /// <summary>"ckb", "ar", "en", or the fallback when the text has no letters.</summary>
        public static string Detect(string text, string fallback)
        {
            if (string.IsNullOrWhiteSpace(text))
                return fallback;
            var arabicScript = s_Arabic.Matches(text).Count;
            var latin = s_Latin.Matches(text).Count;
            if (arabicScript == 0 && latin == 0)
                return fallback;
            if (arabicScript >= latin)
            {
                // Arabic-script text with Sorani-only letters is Kurdish; plain Arabic letters are
                // ambiguous for very short words, so keep a Sorani player's language then.
                var sorani = s_Sorani.Matches(text).Count;
                var arabicOnly = s_ArabicOnly.Matches(text).Count;
                if (sorani > arabicOnly)
                    return "ckb";
                if (arabicOnly > 0)
                    return "ar";
                return fallback == "ckb" && arabicScript < 6 ? "ckb" : "ar";
            }
            return "en";
        }
    }

    /// <summary>
    /// Masks swear words in NPC lines when the profanity filter is on. The server prompt already
    /// forbids them; this is the last safety net (English words, the only ones the free models use
    /// often enough to matter).
    /// </summary>
    public static class ProfanityFilter
    {
        static readonly Regex s_Swears = new Regex(
            @"\b(f+u+c+k+\w*|sh+i+t+\w*|bitch\w*|bastard\w*|asshole\w*|ass\b|damn\w*|crap\w*|hell\b|dick\w*|piss\w*|wtf)\b",
            RegexOptions.IgnoreCase);

        public static string Mask(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text;
            return s_Swears.Replace(text, m => m.Value[0] + new string('*', System.Math.Max(1, m.Value.Length - 1)));
        }
    }
}
