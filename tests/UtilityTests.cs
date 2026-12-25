using System.Collections.ObjectModel;

using LiveCaptionsTranslator.models;
using LiveCaptionsTranslator.utils;

namespace LiveCaptionsTranslator.Tests
{
    public class GlossaryTests
    {
        private readonly Glossary glossary = new(
            """
            # names
            チャンネルポイント | チャンネルポイ = Channel Points
            art = Kunst

            stream points => Channel Points
            broken line
            """);

        [Theory]
        [InlineData("チャンネルポイを使って", 1)]
        [InlineData("今日はゲームをします", 0)]
        [InlineData("The Art of war", 1)]
        [InlineData("artを見る", 1)]
        [InlineData("Let's start", 0)]
        public void Finds_the_terms_of_a_sentence(string sentence, int count)
        {
            Assert.Equal(count, glossary.FindTerms(sentence).Count);
        }

        [Fact]
        public void Replaces_the_longest_spelling_for_APIs_without_a_prompt()
        {
            Assert.Equal("Channel Pointsを使う", glossary.ReplaceTerms("チャンネルポイントを使う"));
        }

        [Fact]
        public void Corrects_the_translation()
        {
            Assert.Equal("Use Channel Points, not mainstream pointsmen.",
                glossary.CorrectTranslation("Use Stream points, not mainstream pointsmen."));
        }

        [Fact]
        public void Adding_terms_twice_changes_nothing()
        {
            string merged = Glossary.Merge("スパチャ = donation", Glossary.JAPANESE_STREAM_TERMS);
            Assert.StartsWith("スパチャ = donation\n", merged);
            Assert.DoesNotContain("Super Chat", merged);
            Assert.Contains("同接 = concurrent viewers", merged);
            Assert.Equal(merged, Glossary.Merge(merged, Glossary.JAPANESE_STREAM_TERMS));
        }
    }

    public class TranslationQualityTests
    {
        [Theory]
        [InlineData("今日はゲームをします。", "今日はゲームをします。", "en-US", true)]
        [InlineData("今日はゲームをします。", "I will play a game today.", "en-US", false)]
        [InlineData("今日はゲームをします。", "I will play ゲーム today.", "en-US", false)]
        [InlineData("草。", "草", "en-US", false)]
        [InlineData("OK, let's go.", "OK, let's go.", "en-US", false)]
        [InlineData("I will play a game.", "I will play a game.", "ko-KR", true)]
        [InlineData("今日はゲームをします。", "今日はゲームをします。", "ja-JP", false)]
        public void Finds_repeated_sentences(string source, string translation, string language, bool expected)
        {
            Assert.Equal(expected, TranslationQuality.IsUntranslated(source, translation, language));
        }
    }

    public class TranslationMemoryTests
    {
        [Fact]
        public void Contexts_leave_out_the_current_sentence()
        {
            var memory = new ContextMemory();
            memory.Add("最初の文章です。", "The first.");
            memory.Add("二番目の話です", "The second");
            memory.Add("二番目の話ですよね。", "The second, right.");
            memory.Add("今日はゲームを", "Today a game");
            Assert.Equal([("最初の文章です。", "The first."), ("二番目の話ですよね。", "The second, right.")],
                memory.Before("今日はゲームをします。", 2));
            Assert.Equal([("今日はゲームを", "Today a game")], memory.Before("明日はお休みです。", 1));
            Assert.Empty(memory.Before("明日はお休みです。", 0));
        }

        [Fact]
        public void The_cache_ignores_the_full_stop_but_not_a_question_mark()
        {
            long now = 0;
            var cache = new TranslationCache(() => now);
            cache.Add("api", "行きます", "I'm going");
            Assert.Equal("I'm going", cache.Find("api", "行きます。"));
            Assert.Null(cache.Find("api", "行きます？"));
            Assert.Null(cache.Find("another api", "行きます"));
            now += 61_000;
            Assert.Null(cache.Find("api", "行きます"));
        }
    }

    public class MiscellaneousTests
    {
        [Fact]
        public void Subtitles_contain_the_last_session()
        {
            var start = new DateTime(2026, 1, 1, 20, 0, 0);
            var entries = SubtitleExport.LastSession(
            [
                (start.AddHours(-5), "yesterday"), (start, "one"), (start.AddSeconds(3), "two\nlines"),
                (start.AddSeconds(63), "three")
            ]);
            Assert.Equal(
                "1\r\n00:00:00,000 --> 00:00:03,000\r\none\r\n\r\n" +
                "2\r\n00:00:03,000 --> 00:00:11,000\r\ntwo lines\r\n\r\n" +
                "3\r\n00:01:03,000 --> 00:01:07,000\r\nthree\r\n\r\n", SubtitleExport.ToSrt(entries));
            Assert.Equal(string.Empty, SubtitleExport.ToSrt(SubtitleExport.LastSession([])));
        }

        [Theory]
        [InlineData("1.9.0", "1.8.0.0", true)]
        [InlineData("1.8.0", "1.8.0.0", false)]
        [InlineData("1.7.1300.1822", "1.8.0.0", false)]
        [InlineData("", "1.8.0.0", false)]
        public void Only_newer_versions_are_updates(string latest, string current, bool expected)
        {
            Assert.Equal(expected, UpdateUtil.IsNewer(latest, Version.Parse(current)));
        }

        [Theory]
        [InlineData("[ 123 ms] Hello", "Hello")]
        [InlineData("[laughs] Hello [again] there", "[laughs] Hello [again] there")]
        public void Only_notices_of_the_app_are_removed(string text, string expected)
        {
            Assert.Equal(expected, RegexPatterns.NoticePrefix().Replace(text, ""));
        }
    }

    public class HistoryRowsTests
    {
        private static TranslationHistoryEntry Entry(string text) => new()
        {
            Timestamp = "2026-01-01 10:00",
            TimestampFull = "2026-01-01 10:00:00",
            SourceText = text,
            TranslatedText = text,
            TargetLanguage = "en-US",
            ApiUsed = "Google"
        };

        [Theory]
        [InlineData("", "cba", 0)]
        [InlineData("cba", "cba", 3)]
        // A new entry, which moves the oldest one to the next page.
        [InlineData("cba", "dcb", 2)]
        // A newer version of the last entry.
        [InlineData("cba", "Cba", 2)]
        [InlineData("cba", "edCba", 2)]
        [InlineData("cba", "fed", 0)]
        [InlineData("cba", "", 0)]
        [InlineData("dcba", "da", 1)]
        [InlineData("aaa", "aaaa", 3)]
        [InlineData("cba", "abc", 1)]
        public void Only_changed_rows_are_replaced(string before, string after, int kept)
        {
            var rows = new ObservableCollection<TranslationHistoryEntry>(before.Select(ch => Entry(ch.ToString())));
            var old = rows.ToList();

            HistoryRows.Update(rows, after.Select(ch => Entry(ch.ToString())).ToList());

            Assert.Equal(after, string.Concat(rows.Select(row => row.SourceText)));
            Assert.Equal(kept, rows.Count(old.Contains));
        }
    }
}
