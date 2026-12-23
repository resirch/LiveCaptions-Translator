namespace LiveCaptionsTranslator.utils
{
    /// <summary>
    /// Finds answers in which the model repeated the sentence instead of translating it. (Idea by Sky-lll27)
    /// </summary>
    public static class TranslationQuality
    {
        private const double MIN_TARGET_RATIO = 0.3;
        private const int MIN_LETTERS = 4;

        public static bool IsUntranslated(string source, string translation, string targetLanguage)
        {
            var isTargetLetter = LettersOf(targetLanguage);
            if (isTargetLetter == null)
                return false;
            // Nothing to compare if the source is written in the letters of the target language, e.g. a name.
            if (Ratio(source, isTargetLetter) >= MIN_TARGET_RATIO)
                return false;
            return translation.Count(char.IsLetter) >= MIN_LETTERS &&
                   Ratio(translation, isTargetLetter) < MIN_TARGET_RATIO;
        }

        private static double Ratio(string text, Func<char, bool> isTargetLetter)
        {
            int letters = text.Count(char.IsLetter);
            return letters == 0 ? 0 : (double)text.Count(ch => char.IsLetter(ch) && isTargetLetter(ch)) / letters;
        }

        // Only for languages whose script is certain.
        private static Func<char, bool>? LettersOf(string targetLanguage)
        {
            string language = targetLanguage.Split('-')[0].ToLowerInvariant();
            return language switch
            {
                "en" or "fr" or "es" or "pt" or "tr" or "de" or "it" or "nl" or "pl" or "vi" or "id" or "sv"
                    or "english" => ch => ch < '\u0250' || ch is >= '\u1E00' and <= '\u1EFF',
                "ko" => ch => ch is >= '\uAC00' and <= '\uD7AF',
                "ru" or "uk" => ch => ch is >= '\u0400' and <= '\u052F',
                "ar" => ch => ch is >= '\u0600' and <= '\u06FF',
                "th" => ch => ch is >= '\u0E00' and <= '\u0E7F',
                _ => null
            };
        }
    }
}
