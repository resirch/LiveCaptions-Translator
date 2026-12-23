using System.Text;

namespace LiveCaptionsTranslator.utils
{
    /// <summary>
    /// Writes the history as SubRip subtitles, e.g. to watch a recording with them. (Idea by sepuhMazda)
    /// </summary>
    public static class SubtitleExport
    {
        private static readonly TimeSpan sessionGap = TimeSpan.FromMinutes(30);
        private static readonly TimeSpan minDuration = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan maxDuration = TimeSpan.FromSeconds(8);
        private static readonly TimeSpan lastDuration = TimeSpan.FromSeconds(4);

        /// <summary>
        /// Returns the entries after the last break of more than half an hour.
        /// </summary>
        public static List<(DateTime time, string text)> LastSession(IReadOnlyList<(DateTime time, string text)> entries)
        {
            int start = entries.Count - 1;
            while (start > 0 && entries[start].time - entries[start - 1].time <= sessionGap)
                start--;
            return entries.Skip(Math.Max(0, start)).ToList();
        }

        /// <param name="entries">The oldest entry first. The first one starts at 0:00.</param>
        public static string ToSrt(IReadOnlyList<(DateTime time, string text)> entries)
        {
            var srt = new StringBuilder();
            for (int i = 0; i < entries.Count; i++)
            {
                TimeSpan start = entries[i].time - entries[0].time;
                TimeSpan duration = i + 1 < entries.Count ? entries[i + 1].time - entries[i].time : lastDuration;
                duration = duration < minDuration ? minDuration : duration > maxDuration ? maxDuration : duration;

                srt.Append(i + 1).Append("\r\n")
                    .Append(Format(start)).Append(" --> ").Append(Format(start + duration)).Append("\r\n")
                    .Append(RegexPatterns.LineBreaks().Replace(entries[i].text, " ")).Append("\r\n\r\n");
            }
            return srt.ToString();
        }

        private static string Format(TimeSpan time) =>
            $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00},{time.Milliseconds:000}";
    }
}
