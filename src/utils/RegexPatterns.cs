using System.Text.RegularExpressions;

namespace LiveCaptionsTranslator.utils
{
    public static partial class RegexPatterns
    {
        // Remove the `.` between two uppercase letters. (Cope with acronym)
        [GeneratedRegex(@"([A-Z])\s*\.\s*([A-Z])(?![A-Za-z]+)")]
        public static partial Regex Acronym();

        // If an acronym is followed by a word, preserve the space between them.
        [GeneratedRegex(@"([A-Z])\s*\.\s*([A-Z])(?=[A-Za-z]+)")]
        public static partial Regex AcronymWithWords();

        // The point in `2.5`, also while LiveCaptions has not written the digits after it yet.
        [GeneratedRegex(@"(?<=\d)\.(?=\d|$)")]
        public static partial Regex DecimalPoint();

        // A point that `DecimalPoint` has been replaced with.
        [GeneratedRegex(@"(?<=\d)．")]
        public static partial Regex ProtectedDecimalPoint();

        // Remove redundant spaces and `\n` around punctuation. (Not in `1,000`)
        [GeneratedRegex(@"\s*([.!?]|(?<!\d),|,(?!\d{3}))\s*")]
        public static partial Regex PunctuationSpace();

        // If it is Chinese or Japanese punctuation, no need to insert spaces.
        [GeneratedRegex(@"\s*([。！？，、])\s*")]
        public static partial Regex CJPunctuationSpace();

        // Only the notices of this app: a translation can start with brackets as well.
        [GeneratedRegex(@"^\[(?:\s*\d+ ms|ERROR|WARNING|Paused)\] ")]
        public static partial Regex NoticePrefix();

        [GeneratedRegex(@"^(https?:\/\/)")]
        public static partial Regex HttpPrefix();

        [GeneratedRegex(@"\/{2,}")]
        public static partial Regex MultipleSlashes();

        [GeneratedRegex(@"<think>.*?<\/think>\s*", RegexOptions.Singleline)]
        public static partial Regex ModelThinking();

        [GeneratedRegex(@"\s*[\r\n]+\s*")]
        public static partial Regex LineBreaks();

        [GeneratedRegex(@"[^0-9.]")]
        public static partial Regex VersionNumber();

        [GeneratedRegex(@"🔤\s*(.+?)\s*🔤")]
        public static partial Regex TargetSentence();
    }
}
