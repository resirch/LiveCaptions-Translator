using System.Text;

namespace LiveCaptionsTranslator.utils
{
    /// <summary>
    /// Decides which part of the captions is translated and when.
    /// It gets the whole text of LiveCaptions on every read and returns the segments to translate:
    /// complete sentences, cut-off parts of very long ones, and previews of the unfinished sentence.
    /// </summary>
    public sealed class CaptionSegmenter
    {
        public const int FORCE_SPLIT_THRESHOLD = 120;
        private const double PREFIX_SIM_THRESHOLD = 0.7;
        private const double DUPLICATE_SIM_THRESHOLD = 0.85;
        private const int DUPLICATE_WINDOW_MS = 20_000;
        private const int DUPLICATE_MIN_LENGTH = 8;

        public readonly record struct Segment(string Text, bool IsComplete);

        public sealed class Options
        {
            // A preview is sent after this many changes of the unfinished sentence.
            public int MaxSyncInterval { get; init; } = 3;
            // A preview is sent after this many reads without a change.
            public int MaxIdleInterval { get; init; } = 50;
            public bool SplitLongSentences { get; init; } = true;
            // No previews while somebody is speaking, only after a pause.
            public bool CompleteOnly { get; init; } = false;
        }

        public readonly record struct Reading(string Latest, int LatestStart, IReadOnlyList<Segment> Segments);

        private readonly Func<long> clock;
        private readonly List<(string key, long time)> recent = [];

        private string originalCaption = string.Empty;
        private string lastQueued = string.Empty;
        // The beginning of the current sentence that has already been cut off and queued.
        private string forcedPrefix = string.Empty;
        private int idleCount = 0;
        private int syncCount = 0;

        public CaptionSegmenter(Func<long>? clock = null)
        {
            this.clock = clock ?? (() => Environment.TickCount64);
        }

        /// <summary>
        /// Cleans up the raw text of LiveCaptions.
        /// Decimal points become `．`, so that they do not end a sentence. See <see cref="TextUtil.RestoreDecimals"/>.
        /// </summary>
        public static string Preprocess(string fullText)
        {
            fullText = RegexPatterns.DecimalPoint().Replace(fullText, "．");
            fullText = RegexPatterns.Acronym().Replace(fullText, "$1$2");
            fullText = RegexPatterns.AcronymWithWords().Replace(fullText, "$1 $2");
            fullText = RegexPatterns.PunctuationSpace().Replace(fullText, "$1 ");
            fullText = RegexPatterns.CJPunctuationSpace().Replace(fullText, "$1");
            // Note: For certain languages (such as Japanese), LiveCaptions excessively uses `\n`.
            // Replace redundant `\n` within sentences with comma or period.
            return TextUtil.ReplaceNewlines(fullText, TextUtil.MEDIUM_THRESHOLD);
        }

        /// <param name="fullText">All captions, preprocessed. Must not be empty.</param>
        public Reading Read(string fullText, Options options)
        {
            var segments = new List<Segment>();
            int start = FindLatestStart(fullText);
            string latest = fullText.Substring(start);
            var reading = new Reading(latest, start, segments);

            string current = RemoveForcedPrefix(latest);
            int lastEOS = current.LastIndexOfAny(TextUtil.PUNC_EOS);
            if (lastEOS != -1)
                // If extended by the previous sentence, only retain the complete sentence.
                current = current.Substring(0, lastEOS + 1);
            else if (options.SplitLongSentences && Encoding.UTF8.GetByteCount(current) >= FORCE_SPLIT_THRESHOLD)
            {
                // LiveCaptions seldom ends a sentence during continuous speech, so it can grow to hundreds of
                // characters. Translate the first part now instead of the whole sentence again and again.
                int split = SplitRules.FindSplit(current);
                if (split > 0)
                {
                    string head = current.Substring(0, split);
                    forcedPrefix += head;
                    syncCount = 0;
                    AddComplete(segments, head, isForced: true);
                    current = current.Substring(split);
                }
            }

            current = current.TrimStart();
            if (!current.Any(char.IsLetterOrDigit))
                return reading;

            bool isComplete = Array.IndexOf(TextUtil.PUNC_EOS, current[^1]) != -1;
            if (string.CompareOrdinal(originalCaption, current) != 0)
            {
                originalCaption = current;
                idleCount = 0;
                if (isComplete)
                {
                    syncCount = 0;
                    AddSkipped(segments, fullText.Substring(0, start));
                    AddComplete(segments, current, isForced: false);
                }
                else if (Encoding.UTF8.GetByteCount(current) >= TextUtil.SHORT_THRESHOLD)
                    syncCount++;
            }
            else
                idleCount++;

            // A complete sentence has been queued already.
            if (!isComplete && ((syncCount > options.MaxSyncInterval && !options.CompleteOnly) ||
                                idleCount == options.MaxIdleInterval))
            {
                syncCount = 0;
                segments.Add(new Segment(TextUtil.RestoreDecimals(current), false));
            }
            return reading;
        }

        private static int FindLatestStart(string fullText)
        {
            int lastEOSIndex = Array.IndexOf(TextUtil.PUNC_EOS, fullText[^1]) != -1
                ? fullText[0..^1].LastIndexOfAny(TextUtil.PUNC_EOS)
                : fullText.LastIndexOfAny(TextUtil.PUNC_EOS);

            // If the last sentence is too short, extend it by adding the previous sentence.
            // Note: LiveCaptions may generate multiple characters including EOS at once.
            if (lastEOSIndex > 0 &&
                Encoding.UTF8.GetByteCount(fullText.AsSpan(lastEOSIndex + 1)) < TextUtil.SHORT_THRESHOLD)
                lastEOSIndex = fullText[0..lastEOSIndex].LastIndexOfAny(TextUtil.PUNC_EOS);
            return lastEOSIndex + 1;
        }

        // LiveCaptions keeps revising recognized words, so the prefix is found by similarity, not by its exact text.
        private string RemoveForcedPrefix(string latest)
        {
            if (forcedPrefix.Length == 0)
                return latest;

            int length = forcedPrefix.Length;
            if (latest.Length < length ||
                TextUtil.EditSimilarity(latest.Substring(0, length), forcedPrefix) < PREFIX_SIM_THRESHOLD)
            {
                // Another sentence, or rewritten beyond recognition.
                forcedPrefix = string.Empty;
                return latest;
            }

            // A revision may have moved the end of the prefix by a few characters.
            string anchor = forcedPrefix.Substring(Math.Max(0, length - 6));
            int searchStart = Math.Max(0, length - anchor.Length - 10);
            int searchLength = Math.Min(latest.Length - searchStart, anchor.Length + 20);
            int index = latest.IndexOf(anchor, searchStart, searchLength, StringComparison.Ordinal);
            if (index != -1)
                length = index + anchor.Length;

            forcedPrefix = latest.Substring(0, length);
            return latest.Substring(length);
        }

        // When LiveCaptions finishes more than one sentence between two reads (fast speech, or several
        // sentences punctuated at once), only the last one used to be queued and the others were never translated.
        // Queue the finished text between the previously queued sentence and the current one.
        private void AddSkipped(List<Segment> segments, string textBeforeLatest)
        {
            // A very short sentence ("Yes.") may occur several times, so it can't be used to find the position.
            if (Encoding.UTF8.GetByteCount(lastQueued) < TextUtil.SHORT_THRESHOLD)
                return;
            // Not found: it scrolled out, was revised by LiveCaptions, or is part of the current sentence.
            int index = textBeforeLatest.LastIndexOf(lastQueued, StringComparison.Ordinal);
            if (index == -1)
                return;

            string skipped = textBeforeLatest.Substring(index + lastQueued.Length).Trim();
            if (skipped.IndexOfAny(TextUtil.PUNC_EOS) != -1)
                AddComplete(segments, skipped, isForced: false);
        }

        // Every revision by LiveCaptions would otherwise send the same sentence again.
        private void AddComplete(List<Segment> segments, string text, bool isForced)
        {
            lastQueued = text.Trim();
            string key = TextUtil.ComparisonKey(text);
            if (!key.Any(char.IsLetterOrDigit))
                return;

            long now = clock();
            recent.RemoveAll(entry => now - entry.time > DUPLICATE_WINDOW_MS);

            bool isDuplicate =
                // Only punctuation or spaces have changed.
                (recent.Count > 0 && recent[^1].key == key) ||
                // The same words again after another sentence. Short sentences are really repeated.
                (key.Length >= DUPLICATE_MIN_LENGTH && recent.Any(entry => entry.key == key)) ||
                // The same first part, cut off again because its sentence was revised. A complete sentence is not
                // compared this way: one changed word can turn its meaning around.
                (isForced && recent.Any(entry =>
                    TextUtil.EditSimilarity(entry.key, key) >= DUPLICATE_SIM_THRESHOLD));
            if (isDuplicate)
                return;

            recent.Add((key, now));
            segments.Add(new Segment(TextUtil.RestoreDecimals(lastQueued), true));
        }
    }
}
