namespace LiveCaptionsTranslator.utils
{
    /// <summary>
    /// The last finished sentences with their translations, as context for the next ones.
    /// </summary>
    public sealed class ContextMemory
    {
        public const int CAPACITY = 10;

        private readonly object sync = new();
        private readonly List<(string source, string translation)> entries = [];

        public void Add(string source, string translation)
        {
            lock (sync)
            {
                if (entries.Count > 0 && TextUtil.IsRevision(entries[^1].source, source))
                    entries.RemoveAt(entries.Count - 1);
                entries.Add((source, translation));
                if (entries.Count > CAPACITY)
                    entries.RemoveAt(0);
            }
        }

        /// <summary>
        /// Returns up to <paramref name="count"/> sentences before <paramref name="current"/>, the oldest first.
        /// </summary>
        public IReadOnlyList<(string source, string translation)> Before(string current, int count)
        {
            lock (sync)
            {
                // The last entry can be an earlier version of the same sentence.
                int end = entries.Count;
                if (end > 0 && TextUtil.IsRevision(entries[^1].source, current))
                    end--;
                int start = Math.Max(0, end - Math.Max(0, count));
                return entries.GetRange(start, end - start);
            }
        }

        public void Clear()
        {
            lock (sync)
                entries.Clear();
        }
    }

    /// <summary>
    /// Translations of the last minute. LiveCaptions often only adds the full stop after a preview has been
    /// translated, and then the same words don't have to be sent again.
    /// </summary>
    public sealed class TranslationCache(Func<long>? clock = null)
    {
        private const int CAPACITY = 20;
        private const int LIFETIME_MS = 60_000;

        private readonly object sync = new();
        private readonly List<(string key, string translation, long time)> entries = [];
        private readonly Func<long> clock = clock ?? (() => Environment.TickCount64);

        /// <param name="scope">Everything else the translation depends on: API, model, prompt, language.</param>
        public string? Find(string scope, string source)
        {
            string key = Key(scope, source);
            lock (sync)
            {
                entries.RemoveAll(entry => clock() - entry.time > LIFETIME_MS);
                return entries.LastOrDefault(entry => entry.key == key).translation;
            }
        }

        public void Add(string scope, string source, string translation)
        {
            string key = Key(scope, source);
            lock (sync)
            {
                entries.RemoveAll(entry => entry.key == key);
                entries.Add((key, translation, clock()));
                if (entries.Count > CAPACITY)
                    entries.RemoveAt(0);
            }
        }

        private static string Key(string scope, string source) =>
            scope + "\n" + source.Trim().TrimEnd('.', '。', ',', '、', '，', ' ');
    }
}
