using System.Collections.Concurrent;

using LiveCaptionsTranslator.models;

namespace LiveCaptionsTranslator.Tests
{
    public class TranslationTaskQueueTests
    {
        private sealed record Call(string Text, Action<string> OnProgress,
            TaskCompletionSource<TranslationResult?> Answer, CancellationToken Token);

        private readonly ConcurrentDictionary<string, Call> calls = new();
        private readonly ConcurrentQueue<string> published = new();
        private readonly TranslationTaskQueue queue;
        private int maxParallel = 3;

        public TranslationTaskQueueTests()
        {
            queue = new TranslationTaskQueue(
                (text, isComplete, onProgress, token) =>
                {
                    var answer = new TaskCompletionSource<TranslationResult?>();
                    token.Register(() => answer.TrySetCanceled());
                    calls[text] = new Call(text, onProgress, answer, token);
                    return answer.Task;
                },
                (text, isComplete, result) =>
                {
                    published.Enqueue(result.Text);
                    return Task.CompletedTask;
                },
                () => maxParallel);
        }

        private static async Task Until(Func<bool> condition)
        {
            for (int i = 0; i < 500 && !condition(); i++)
                await Task.Delay(10);
            Assert.True(condition());
        }

        private async Task<Call> Started(string text)
        {
            await Until(() => calls.ContainsKey(text));
            return calls[text];
        }

        private async Task Answer(string text) =>
            (await Started(text)).Answer.TrySetResult(new TranslationResult(text.ToUpperInvariant()));

        [Fact]
        public async Task Sentences_are_published_in_order_even_if_a_later_one_is_faster()
        {
            queue.Enqueue("first one.", true);
            queue.Enqueue("another thing.", true);
            queue.Enqueue("last words.", true);
            await Answer("last words.");
            await Answer("another thing.");
            await Task.Delay(50);
            Assert.Empty(published);
            await Answer("first one.");
            await Until(() => published.Count == 3);
            Assert.Equal(["FIRST ONE.", "ANOTHER THING.", "LAST WORDS."], published);
            Assert.Equal("LAST WORDS.", queue.Output.Result.Text);
        }

        [Fact]
        public async Task A_slow_sentence_does_not_freeze_the_screen_and_is_still_published()
        {
            queue.Enqueue("first one.", true);
            queue.Enqueue("another thing.", true);
            await Answer("another thing.");
            await Until(() => queue.Output.Result.Text == "ANOTHER THING.");
            Assert.Empty(published);
            await Answer("first one.");
            await Until(() => published.Count == 2);
            Assert.Equal(["FIRST ONE.", "ANOTHER THING."], published);
            Assert.Equal("ANOTHER THING.", queue.Output.Result.Text);
        }

        [Fact]
        public async Task A_failed_sentence_does_not_block_the_next_one()
        {
            queue.Enqueue("first one.", true);
            queue.Enqueue("another thing.", true);
            await Answer("another thing.");
            (await Started("first one.")).Answer.SetException(new InvalidOperationException("no network"));
            await Until(() => published.Count == 2);
            Assert.Equal(["[ERROR] Translation Failed: no network", "ANOTHER THING."], published);
        }

        [Fact]
        public async Task Only_the_newest_waiting_preview_is_translated()
        {
            queue.Enqueue("one", false);
            await Started("one");
            queue.Enqueue("one two", false);
            queue.Enqueue("one two three", false);
            Assert.False(calls["one"].Token.IsCancellationRequested);
            await Answer("one");
            await Answer("one two three");
            await Until(() => published.Count == 2);
            Assert.Equal(["ONE", "ONE TWO THREE"], published);
            Assert.False(calls.ContainsKey("one two"));
        }

        [Fact]
        public async Task A_complete_sentence_replaces_its_previews()
        {
            queue.Enqueue("one", false);
            await Started("one");
            queue.Enqueue("one two", false);
            queue.Enqueue("one two three.", true);
            await Until(() => calls["one"].Token.IsCancellationRequested);
            await Answer("one two three.");
            await Until(() => published.Count == 1);
            Assert.Equal(["ONE TWO THREE."], published);
            Assert.False(calls.ContainsKey("one two"));
        }

        [Fact]
        public async Task A_preview_of_the_next_sentence_waits_for_the_complete_one()
        {
            queue.Enqueue("first one.", true);
            queue.Enqueue("another", false);
            await Answer("another");
            await Task.Delay(50);
            Assert.Empty(published);
            await Answer("first one.");
            await Until(() => published.Count == 2);
            Assert.Equal(["FIRST ONE.", "ANOTHER"], published);
        }

        [Fact]
        public async Task A_local_model_gets_one_request_at_a_time()
        {
            maxParallel = 1;
            queue.Enqueue("first one.", true);
            queue.Enqueue("another thing.", true);
            queue.Enqueue("preview", false);
            await Started("first one.");
            await Task.Delay(50);
            Assert.Single(calls);
            await Answer("first one.");
            await Started("another thing.");
            Assert.Equal(2, calls.Count);
            await Answer("another thing.");
            await Answer("preview");
            await Until(() => published.Count == 3);
        }

        [Fact]
        public async Task A_streamed_sentence_does_not_shorten_its_preview()
        {
            queue.Enqueue("one two", false);
            await Answer("one two");
            await Until(() => queue.Output.Result.Text == "ONE TWO");

            queue.Enqueue("one two three.", true);
            var call = await Started("one two three.");
            call.OnProgress("ONE");
            Assert.Equal("ONE TWO", queue.Output.Result.Text);
            call.OnProgress("ONE TWO THREE");
            Assert.Equal("ONE TWO THREE", queue.Output.Result.Text);

            // The next sentence starts with its first word again.
            await Answer("one two three.");
            await Until(() => queue.Output.IsFinal);
            queue.Enqueue("something else.", true);
            (await Started("something else.")).OnProgress("SO");
            Assert.Equal("SO", queue.Output.Result.Text);
        }

        [Fact]
        public async Task Clear_drops_everything()
        {
            queue.Enqueue("first one.", true);
            await Started("first one.");
            queue.Clear();
            await Until(() => calls["first one."].Token.IsCancellationRequested);
            queue.Enqueue("another thing.", true);
            await Answer("another thing.");
            await Until(() => published.Count == 1);
            Assert.Equal(["ANOTHER THING."], published);
        }
    }
}
