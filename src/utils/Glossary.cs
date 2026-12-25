using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace LiveCaptionsTranslator.utils
{
    public sealed record GlossaryTerm(IReadOnlyList<string> Sources, string Translation);

    /// <summary>
    /// Fixed translations for names and special terms, one per line:
    /// <code>
    /// term | another spelling = translation
    /// wrong translation => right translation
    /// # comment
    /// </code>
    /// Only the terms that occur in a sentence are sent along with it.
    /// </summary>
    public sealed class Glossary
    {
        // Common words of Japanese streams that translation models get wrong or translate differently every time.
        public const string JAPANESE_STREAM_TERMS =
            """
            スーパーチャット | スパチャ = Super Chat
            チャンネルポイント = Channel Points
            サブスク = subscription
            サブギフト | サブギフ = gifted subs
            メンバーシップ | メンシプ = membership
            ビッツ = Bits
            レイド = raid
            同接 = concurrent viewers
            初見さん = first-time viewer
            切り抜き = clips
            アーカイブ = VOD
            概要欄 = description box
            コメント欄 = chat
            歌枠 = karaoke stream
            雑談配信 = chatting stream
            耐久配信 = endurance stream
            ネタバレ = spoiler
            神ゲー = amazing game
            クソゲー = terrible game
            縛りプレイ = challenge run
            """;

        private readonly List<GlossaryTerm> terms = [];
        private readonly List<(string wrong, string right)> corrections = [];
        // Building an expression takes far longer than using it, and every streamed word needs all of them.
        private readonly ConcurrentDictionary<string, Regex> patterns = new();

        public Glossary(string? text)
        {
            foreach (string rawLine in (text ?? string.Empty).Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith('#'))
                    continue;

                int arrow = line.IndexOf("=>", StringComparison.Ordinal);
                if (arrow > 0)
                {
                    corrections.Add((line.Substring(0, arrow).Trim(), line.Substring(arrow + 2).Trim()));
                    continue;
                }

                int equals = line.IndexOfAny(['=', '＝']);
                if (equals <= 0)
                    continue;
                string translation = line.Substring(equals + 1).Trim();
                var sources = line.Substring(0, equals).Split('|', '｜')
                    .Select(source => source.Trim()).Where(source => source.Length > 0).ToList();
                if (sources.Count > 0 && translation.Length > 0)
                    terms.Add(new GlossaryTerm(sources, translation));
            }
        }

        public IReadOnlyList<GlossaryTerm> FindTerms(string sentence)
        {
            return terms.Where(term => term.Sources.Any(source => WordPattern(source).IsMatch(sentence))).ToList();
        }

        /// <summary>
        /// For translate APIs without a prompt: puts the translations into the sentence before it is sent.
        /// </summary>
        public string ReplaceTerms(string sentence)
        {
            var replacements = FindTerms(sentence)
                .SelectMany(term => term.Sources.Select(source => (source, term.Translation)))
                .OrderByDescending(pair => pair.source.Length);
            foreach (var (source, translation) in replacements)
                sentence = WordPattern(source).Replace(sentence, translation.Replace("$", "$$"));
            return sentence;
        }

        public string CorrectTranslation(string translation)
        {
            foreach (var (wrong, right) in corrections)
                translation = WordPattern(wrong).Replace(translation, right.Replace("$", "$$"));
            return translation;
        }

        /// <summary>
        /// Adds the lines of <paramref name="addition"/> whose terms are not in the glossary yet.
        /// </summary>
        public static string Merge(string? text, string addition)
        {
            var known = new Glossary(text).terms.SelectMany(term => term.Sources).ToHashSet();
            var newLines = addition.Split('\n').Select(line => line.Trim())
                .Where(line => !new Glossary(line).terms.SelectMany(term => term.Sources).Any(known.Contains));
            return string.Join('\n', new[] { (text ?? string.Empty).TrimEnd() }.Concat(newLines)).Trim();
        }

        private Regex WordPattern(string word) =>
            patterns.GetOrAdd(word, static word => new Regex(BuildWordPattern(word), RegexOptions.IgnoreCase));

        // "art" must not match "start", but Japanese and Chinese have no spaces between words.
        private static string BuildWordPattern(string word)
        {
            string pattern = Regex.Escape(word);
            if (IsSpacedLetter(word[0]))
                pattern = @"(?<![\p{L}\p{Nd}-[\u3040-\u9FFF]])" + pattern;
            if (IsSpacedLetter(word[^1]))
                pattern += @"(?![\p{L}\p{Nd}-[\u3040-\u9FFF]])";
            return pattern;
        }

        private static bool IsSpacedLetter(char ch) =>
            char.IsLetterOrDigit(ch) && ch is not (>= '\u3040' and <= '\u9FFF');
    }
}
