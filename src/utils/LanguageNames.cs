using System.Globalization;

namespace LiveCaptionsTranslator.utils
{
    /// <summary>
    /// Small models often take a tag such as "en-US" for noise and answer in the source language,
    /// so prompts use the name of the language. (Found by Sky-lll27)
    /// </summary>
    public static class LanguageNames
    {
        private static readonly Dictionary<string, string> names = new(StringComparer.OrdinalIgnoreCase)
        {
            ["zh-CN"] = "Simplified Chinese",
            ["zh-TW"] = "Traditional Chinese",
            ["en-US"] = "English",
            ["en-GB"] = "British English",
            ["ja-JP"] = "Japanese",
            ["ko-KR"] = "Korean",
            ["fr-FR"] = "French",
            ["th-TH"] = "Thai",
            ["ru-RU"] = "Russian",
            ["es-ES"] = "Spanish",
            ["pt-BR"] = "Brazilian Portuguese",
            ["tr-TR"] = "Turkish",
            ["ar-SA"] = "Arabic",
        };

        public static string ForPrompt(string language)
        {
            language = language.Trim();
            if (names.TryGetValue(language, out string? name))
                return name;
            // Users can type any text as the target language, e.g. "German" or "de-DE".
            if (!System.Text.RegularExpressions.Regex.IsMatch(language, "^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*$"))
                return language;
            try
            {
                var culture = CultureInfo.GetCultureInfo(language, predefinedOnly: true);
                return culture.EnglishName;
            }
            catch (CultureNotFoundException)
            {
                return language;
            }
        }
    }
}
