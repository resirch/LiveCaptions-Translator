using LiveCaptionsTranslator.utils;

namespace LiveCaptionsTranslator.Tests
{
    public class CaptionSegmenterTests
    {
        private readonly CaptionSegmenter segmenter;
        private long now = 0;

        public CaptionSegmenterTests()
        {
            segmenter = new CaptionSegmenter(() => now);
        }

        private List<CaptionSegmenter.Segment> Read(string text, CaptionSegmenter.Options? options = null)
        {
            now += 25;
            return segmenter.Read(CaptionSegmenter.Preprocess(text), options ?? new()).Segments.ToList();
        }

        private static CaptionSegmenter.Segment Complete(string text) => new(text, true);
        private static CaptionSegmenter.Segment Preview(string text) => new(text, false);

        [Fact]
        public void A_complete_sentence_is_sent_once()
        {
            Assert.Equal([Complete("今日はゲームをします。")], Read("今日はゲームをします。"));
            for (int i = 0; i < 100; i++)
                Assert.Empty(Read("今日はゲームをします。"));
        }

        [Fact]
        public void An_unfinished_sentence_is_previewed_after_some_changes_and_after_a_pause()
        {
            var options = new CaptionSegmenter.Options { MaxSyncInterval = 2, MaxIdleInterval = 5 };
            Assert.Empty(Read("今日はゲ", options));
            Assert.Empty(Read("今日はゲーム", options));
            Assert.Equal([Preview("今日はゲームを")], Read("今日はゲームを", options));
            for (int i = 0; i < 4; i++)
                Assert.Empty(Read("今日はゲームを", options));
            Assert.Equal([Preview("今日はゲームを")], Read("今日はゲームを", options));
            Assert.Empty(Read("今日はゲームを", options));
        }

        [Fact]
        public void CompleteOnly_previews_only_after_a_pause()
        {
            var options = new CaptionSegmenter.Options { MaxSyncInterval = 0, MaxIdleInterval = 3, CompleteOnly = true };
            Assert.Empty(Read("今日はゲーム", options));
            Assert.Empty(Read("今日はゲームを", options));
            Assert.Empty(Read("今日はゲームを", options));
            Assert.Empty(Read("今日はゲームを", options));
            Assert.Equal([Preview("今日はゲームを")], Read("今日はゲームを", options));
        }

        [Fact]
        public void Sentences_finished_between_two_reads_are_not_lost()
        {
            Read("最初の文章です。");
            var segments = Read("最初の文章です。二番目の文章です。三番目の文章です。最後の文章です。");
            Assert.Equal([Complete("二番目の文章です。三番目の文章です。"), Complete("最後の文章です。")], segments);
        }

        [Fact]
        public void A_decimal_point_does_not_end_a_sentence()
        {
            Assert.Empty(Read("The new version is 2."));
            Assert.Empty(Read("The new version is 2.5 times"));
            Assert.Equal([Complete("The new version is 2.5 times faster.")],
                Read("The new version is 2.5 times faster."));
        }

        [Fact]
        public void A_sentence_that_ends_with_a_number_is_sent_when_the_next_one_begins()
        {
            Read("This was the best game of 2023.");
            Assert.Equal([Complete("This was the best game of 2023.")], Read("This was the best game of 2023. I"));
        }

        [Fact]
        public void Thousands_separators_get_no_space()
        {
            Assert.Equal("I have 1,000 points, thanks",
                CaptionSegmenter.Preprocess("I have 1,000 points ,thanks"));
        }

        [Fact]
        public void Empty_lines_are_ignored()
        {
            Assert.Equal("こんにちは——元気です", CaptionSegmenter.Preprocess("こんにちは\n\n元気です"));
        }

        [Fact]
        public void A_correction_of_the_words_is_translated_again_but_one_of_the_punctuation_is_not()
        {
            Assert.Equal([Complete("明日は配信に行きます。")], Read("明日は配信に行きます。"));
            Assert.Empty(Read("明日は、配信に行きます。"));
            Assert.Equal([Complete("明日は、配信に行きません。")], Read("明日は、配信に行きません。"));
            Assert.Equal([Complete("明日は、配信に行きません？")], Read("明日は、配信に行きません？"));
        }

        [Fact]
        public void A_long_sentence_is_split_at_the_last_comma_and_no_word_is_lost()
        {
            const string head = "昨日は友達と一緒に新しいゲームを買いに行ったんですが、";
            const string tail = "売り切れていて買えなかったので別の店に行きました";
            var options = new CaptionSegmenter.Options { MaxSyncInterval = 1000, MaxIdleInterval = 1000 };

            var sent = new List<CaptionSegmenter.Segment>();
            for (int length = 1; length <= (head + tail).Length; length++)
                sent.AddRange(Read((head + tail).Substring(0, length), options));
            Assert.Equal([Complete(head)], sent);

            Assert.Equal([Complete(tail + "。")], Read(head + tail + "。", options));
        }

        [Fact]
        public void A_split_survives_a_correction_by_LiveCaptions()
        {
            const string head = "昨日は友達と一緒に新しいゲームを買いに行ったんですが、";
            const string revisedHead = "昨日は友だちと一緒に新しいゲームを買いにいったんですが、";
            const string tail = "売り切れていて買えなかったので別の店に行きました";
            var options = new CaptionSegmenter.Options { MaxSyncInterval = 1000, MaxIdleInterval = 1000 };
            Assert.Single(Read(head + tail, options));
            Assert.Equal([Complete(tail + "。")], Read(revisedHead + tail + "。", options));
        }

        [Fact]
        public void Splitting_can_be_turned_off()
        {
            var options = new CaptionSegmenter.Options { SplitLongSentences = false };
            Assert.Empty(Read(string.Concat(Enumerable.Repeat("とても長い文章が、", 10)), options));
        }
    }

    public class SplitRulesTests
    {
        [Theory]
        [InlineData("昨日の配信はとても楽しかったんですけど明日の配信はお休みします", "昨日の配信はとても楽しかったんですけど")]
        [InlineData("昨日の配信はとても楽しかったんですけども明日の配信はお休みします", "昨日の配信はとても楽しかったんですけども")]
        [InlineData("明日の朝は早くから仕事があるのでそろそろ配信を終わります", "明日の朝は早くから仕事があるので")]
        [InlineData("今日の配信はここまでにします本当にありがとうそれでまた明日も来てください", "今日の配信はここまでにします本当にありがとう")]
        [InlineData("I wanted to play the new game with all of you this lovely evening but the servers are down",
            "I wanted to play the new game with all of you this lovely evening ")]
        public void Splits_between_clauses(string text, string head)
        {
            int split = SplitRules.FindSplit(text);
            Assert.Equal(head, split < 0 ? null : text.Substring(0, split));
        }

        [Theory]
        // `のです` is not the end of a clause, and `何でも` and `ただいま` are words.
        [InlineData("明日の朝はとても早くから仕事があるのですぐに")]
        [InlineData("このゲームの中では本当に何でも作れるんだよただいま")]
        // LiveCaptions may still be writing けども.
        [InlineData("昨日の配信はとても楽しかったんですけど")]
        [InlineData("I also wanted to play the new sofa game with all of you this evening on")]
        public void Waits_if_there_is_no_place_to_split(string text)
        {
            Assert.Equal(-1, SplitRules.FindSplit(text));
        }

        [Fact]
        public void Does_not_split_inside_an_English_word()
        {
            string text = string.Concat(Enumerable.Repeat("word ", 40)) + "unfinish";
            Assert.Equal(200, SplitRules.FindSplit(text));
        }

        [Theory]
        [InlineData("えーと、今日はゲームをします。", "今日はゲームをします。")]
        [InlineData("今日は、あのー、ゲームをします。", "今日は、ゲームをします。")]
        [InlineData("Um, today we uh play a game.", "today we play a game.")]
        // Part of a word, or the whole answer.
        [InlineData("ねえーすごい。", "ねえーすごい。")]
        [InlineData("えー。", "えー。")]
        [InlineData("The umbrella is wet.", "The umbrella is wet.")]
        public void Removes_fillers(string text, string expected)
        {
            Assert.Equal(expected, SplitRules.RemoveFillers(text));
        }

        [Fact]
        public void A_broken_rule_file_is_ignored()
        {
            string path = Path.GetTempFileName();
            try
            {
                File.WriteAllText(path, """{ "ja": { "SplitBefore": ["("] } }""");
                Assert.Equal(SplitRules.Defaults()["ja"].SplitBefore, SplitRules.Load(path)["ja"].SplitBefore);
                File.WriteAllText(path, """{ "ja": { "SplitBefore": ["しかし"] } }""");
                Assert.Equal(["しかし"], SplitRules.Load(path)["ja"].SplitBefore);
                Assert.Equal(SplitRules.Defaults()["en"].SplitBefore, SplitRules.Load(path)["en"].SplitBefore);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
