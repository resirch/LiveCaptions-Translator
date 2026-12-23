using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LiveCaptionsTranslator.utils
{
    /// <summary>
    /// How to cut long captions of one language. Based on the work of AG-0814 (branch `comma-split`).
    /// The words are regular expressions, so an entry can say what must not follow it.
    /// </summary>
    public class SplitRule
    {
        // Cut before these words, which start a new clause.
        public List<string> SplitBefore { get; set; } = [];
        // Cut after these words, which end a clause.
        public List<string> SplitAfter { get; set; } = [];
        // Removed before translation when they stand alone.
        public List<string> Fillers { get; set; } = [];
        // Tried before the words above.
        public string SplitPunctuation { get; set; } = ",;—";
        // A shorter first part is not worth translating on its own.
        public int MinHeadChars { get; set; } = 15;
        // Without any place to cut, send everything recognized so far at this length.
        public int HardSplitChars { get; set; } = 60;
        // Whether the language puts spaces between words.
        public bool Spaced { get; set; } = false;
    }

    /// <summary>
    /// Finds a place to cut a sentence that LiveCaptions does not end, and removes fillers.
    /// The rules can be changed with a `split_rules.json` next to the executable.
    /// </summary>
    public static class SplitRules
    {
        public const string FILENAME = "split_rules.json";

        private static readonly Dictionary<string, SplitRule> rules = Load(AppPaths.Combine(FILENAME));

        public static Dictionary<string, SplitRule> Defaults() => new()
        {
            ["ja"] = new SplitRule
            {
                // Not `でも` and `ただ`: they are part of other words (何でも, ただいま).
                SplitBefore = ["それで", "そして", "だから", "次に"],
                SplitAfter =
                [
                    "けれども(?!う)", "けども(?!う)", "けれど(?!も(?!う))", "けど(?!も(?!う))",
                    // `のです`, `のでは`, `のでしょう` do not end a clause.
                    "ので(?![すしはもあ])"
                ],
                // Not `ええ` and `まあ`: they carry meaning (ええやん, まあまあ).
                Fillers = ["えーっと", "えーと", "えっとー", "えっと", "えー", "あのー", "そのー"],
                SplitPunctuation = "、,，;；—",
            },
            ["zh"] = new SplitRule
            {
                SplitBefore = ["然後", "然后", "接下來", "接下来", "所以", "另外", "但是", "不過", "不过", "因為", "因为"],
                Fillers = ["呃", "嗯"],
                // Not `、`: in Chinese it separates list items.
                SplitPunctuation = ",，;；—",
            },
            ["en"] = new SplitRule
            {
                SplitBefore = ["so", "and then", "but", "because", "anyway"],
                Fillers = ["um", "uh"],
                SplitPunctuation = ",;—",
                MinHeadChars = 60,
                HardSplitChars = 180,
                Spaced = true,
            },
        };

        public static Dictionary<string, SplitRule> Load(string path)
        {
            var loaded = Defaults();
            try
            {
                if (File.Exists(path))
                {
                    var custom = JsonSerializer.Deserialize<Dictionary<string, SplitRule>>(File.ReadAllText(path),
                        new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true,
                            ReadCommentHandling = JsonCommentHandling.Skip,
                            AllowTrailingCommas = true,
                        });
                    foreach (var (language, rule) in custom ?? [])
                    {
                        // Report a wrong expression here, not in the middle of a caption.
                        foreach (string word in rule.SplitBefore.Concat(rule.SplitAfter).Concat(rule.Fillers))
                            _ = new Regex(word);
                        loaded[language] = rule;
                    }
                }
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or IOException
                                           or UnauthorizedAccessException)
            {
                // A broken file must not stop the captions.
                SnackbarHost.Show($"[WARNING] {FILENAME} was ignored.", ex.Message, SnackbarType.Warning,
                    timeout: 5, closeButton: true);
                return Defaults();
            }
            return loaded;
        }

        // By the script of the text itself, so it works whatever LiveCaptions is set to.
        public static string DetectLanguage(string text)
        {
            bool hasHan = false;
            foreach (char ch in text)
            {
                if (ch >= '\u3041' && ch <= '\u30FF' && ch != '・')
                    return "ja";
                if (ch >= '\u3400' && ch <= '\u9FFF')
                    hasHan = true;
            }
            return hasHan ? "zh" : "en";
        }

        /// <summary>
        /// Returns the length of the part of <paramref name="text"/> to translate now, or -1 to wait for more.
        /// </summary>
        public static int FindSplit(string text)
        {
            if (!rules.TryGetValue(DetectLanguage(text), out var rule))
                return -1;

            // 1. The last comma.
            for (int i = text.Length - 1; i + 1 >= rule.MinHeadChars; i--)
            {
                if (rule.SplitPunctuation.Contains(text[i]) && !string.IsNullOrWhiteSpace(text[(i + 1)..]))
                    return i + 1;
            }

            // 2. The last word that starts or ends a clause.
            // The last characters are left out: LiveCaptions may still be writing the word.
            int split = -1;
            foreach (string word in rule.SplitBefore)
            {
                foreach (Match match in Regex.Matches(text, rule.Spaced ? $@"(?<=\s)(?:{word})\b" : word,
                             RegexOptions.IgnoreCase))
                    if (match.Index >= rule.MinHeadChars && match.Index + match.Length < text.Length)
                        split = Math.Max(split, match.Index);
            }
            foreach (string word in rule.SplitAfter)
            {
                foreach (Match match in Regex.Matches(text, rule.Spaced ? $@"\b(?:{word})(?=\s)" : word,
                             RegexOptions.IgnoreCase))
                    if (match.Index + match.Length >= rule.MinHeadChars &&
                        match.Index + match.Length + 2 <= text.Length)
                        split = Math.Max(split, match.Index + match.Length);
            }
            if (split > 0)
                return split;

            // 3. Nowhere to cut, but too long to keep waiting.
            if (text.Length < rule.HardSplitChars)
                return -1;
            int lastSpace = rule.Spaced ? text.TrimEnd().LastIndexOf(' ') : -1;
            return lastSpace > 0 ? lastSpace + 1 : text.Length;
        }

        /// <summary>
        /// Removes words such as "um" and "えーと", which are otherwise translated to "Uh" or "Hmm".
        /// A sentence of nothing but fillers is an answer and stays as it is.
        /// </summary>
        public static string RemoveFillers(string text)
        {
            if (!rules.TryGetValue(DetectLanguage(text), out var rule) || rule.Fillers.Count == 0)
                return text;

            string fillers = string.Join('|', rule.Fillers);
            string pattern = rule.Spaced
                ? $@"\b(?:{fillers})\b[,，]?\s*"
                : $@"(?<=^|[、。，！？,.!?\s—])(?:{fillers})(?=$|[、。，！？,.!?…\s—])[、，,…\s—]*";
            string result = Regex.Replace(text, pattern, string.Empty, RegexOptions.IgnoreCase).Trim();
            return result.Any(char.IsLetterOrDigit) ? result : text;
        }
    }
}
