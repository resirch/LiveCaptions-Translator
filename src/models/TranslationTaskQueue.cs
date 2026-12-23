using LiveCaptionsTranslator.utils;

namespace LiveCaptionsTranslator.models
{
    /// <param name="Text">The translation, or an error message.</param>
    /// <param name="Notice">Shown before the translation, e.g. the latency.</param>
    /// <param name="IsReliable">Whether it can serve as context for the next sentences.</param>
    public sealed record TranslationResult(
        string Text, string Notice = "", bool IsError = false, bool IsReliable = true);

    /// <param name="Source">The text that was translated.</param>
    /// <param name="IsFinal">False for previews and while the translation is still being written.</param>
    public sealed record TranslationOutput(string Source, TranslationResult Result, bool IsFinal)
    {
        public static readonly TranslationOutput Empty = new(string.Empty, new TranslationResult(string.Empty), false);
    }

    /// <summary>
    /// Runs the translations and publishes them in the order in which they were spoken.
    ///
    /// Complete sentences are never cancelled. (Canceling everything older than the translation that arrived first
    /// lost finished sentences whenever people talked fast or the API was slow.)
    /// Previews of the unfinished sentence only have to be recent: one is running, one is waiting, and a newer one
    /// replaces the waiting one. The running preview is not cancelled by a newer one, otherwise nothing would be
    /// shown while somebody talks faster than the API answers. A complete sentence makes all previews obsolete.
    /// </summary>
    public sealed class TranslationTaskQueue
    {
        // One slow request must not freeze the screen: later sentences are then shown before it.
        private const int PATIENCE_MS = 2500;

        public delegate Task<TranslationResult?> Worker(
            string text, bool isComplete, Action<string> onProgress, CancellationToken token);
        public delegate Task PublishedHandler(string text, bool isComplete, TranslationResult result);

        private enum State { Waiting, Running, Done }

        private sealed class Job(string text, bool isComplete)
        {
            public string Text { get; } = text;
            public bool IsComplete { get; } = isComplete;
            public CancellationTokenSource CTS { get; } = new();
            public State State { get; set; } = State.Waiting;
            public TranslationResult? Result { get; set; }
            public long DoneAt { get; set; }
            public bool IsShown { get; set; }
        }

        private readonly object sync = new();
        private readonly Worker worker;
        private readonly PublishedHandler onPublished;
        private readonly Func<int> maxParallel;

        // Complete sentences that are not published yet, in the order in which they were spoken.
        private readonly List<Job> sentences = [];
        private Job? preview;
        private Job? nextPreview;

        private Task publishing = Task.CompletedTask;
        private volatile TranslationOutput output = TranslationOutput.Empty;

        public TranslationOutput Output => output;

        public TranslationTaskQueue(Worker worker, PublishedHandler onPublished, Func<int> maxParallel)
        {
            this.worker = worker;
            this.onPublished = onPublished;
            this.maxParallel = maxParallel;
        }

        public void Enqueue(string text, bool isComplete)
        {
            lock (sync)
            {
                var job = new Job(text, isComplete);
                if (isComplete)
                {
                    Cancel(preview);
                    preview = null;
                    nextPreview = null;

                    // Not started yet and already outdated: only translate the newer version.
                    if (sentences.Count > 0 && sentences[^1].State == State.Waiting &&
                        TextUtil.IsRevision(sentences[^1].Text, text))
                        sentences[^1] = job;
                    else
                        sentences.Add(job);
                }
                else
                    nextPreview = job;
                Advance();
            }
        }

        /// <summary>
        /// Drops everything that is not published yet.
        /// </summary>
        public void Clear()
        {
            lock (sync)
            {
                foreach (var job in sentences)
                    Cancel(job);
                sentences.Clear();
                Cancel(preview);
                preview = null;
                nextPreview = null;
                output = TranslationOutput.Empty;
            }
        }

        // `CancellationTokenSource.Cancel` would run the rest of the cancelled job right here, in the middle of a
        // change of the lists. (The lock does not help, since it is the same thread.)
        private static void Cancel(Job? job)
        {
            _ = job?.CTS.CancelAsync();
        }

        // Publish what is done and start what is waiting. Must be called with the lock held.
        private void Advance()
        {
            while (sentences.Count > 0 && sentences[0].State == State.Done)
            {
                var job = sentences[0];
                sentences.RemoveAt(0);
                Publish(job, show: !job.IsShown && !sentences.Any(later => later.IsShown));
            }
            ShowOverdue();

            if (sentences.Count == 0 && preview?.State == State.Done)
            {
                Publish(preview, show: true);
                preview = null;
            }

            int capacity = Math.Max(1, maxParallel()) - sentences.Count(job => job.State == State.Running);
            foreach (var job in sentences.Where(job => job.State == State.Waiting).Take(Math.Max(0, capacity)).ToList())
            {
                Start(job);
                capacity--;
            }
            if (capacity > 0 && preview == null && nextPreview != null)
            {
                preview = nextPreview;
                nextPreview = null;
                Start(preview);
            }
        }

        private void ShowOverdue()
        {
            var overdue = sentences.LastOrDefault(job =>
                job.State == State.Done && Environment.TickCount64 - job.DoneAt >= PATIENCE_MS);
            if (overdue == null || overdue.IsShown)
                return;
            overdue.IsShown = true;
            Show(overdue);
        }

        private void Start(Job job)
        {
            job.State = State.Running;
            _ = Task.Run(() => Run(job));
        }

        private async Task Run(Job job)
        {
            TranslationResult? result = null;
            try
            {
                result = await worker(job.Text, job.IsComplete, text => ShowProgress(job, text), job.CTS.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                result = new TranslationResult($"[ERROR] Translation Failed: {ex.Message}", IsError: true);
            }

            lock (sync)
            {
                job.Result = result;
                job.State = State.Done;
                job.DoneAt = Environment.TickCount64;
                // Another preview may already be running after this one was cancelled.
                if (job != preview && !sentences.Contains(job))
                    return;
                Advance();
                if (sentences.Contains(job))
                    _ = Task.Delay(PATIENCE_MS + 10).ContinueWith(_ =>
                    {
                        lock (sync)
                            ShowOverdue();
                    }, TaskScheduler.Default);
            }
        }

        private void ShowProgress(Job job, string text)
        {
            lock (sync)
            {
                bool isNext = sentences.Count > 0 ? job == sentences[0] : job == preview;
                if (!isNext || job.State != State.Running || string.IsNullOrWhiteSpace(text) ||
                    sentences.Any(later => later.IsShown))
                    return;
                // Don't replace the preview of the same sentence with its first words again.
                if (!output.IsFinal && text.Length < output.Result.Text.Length &&
                    TextUtil.IsRevision(output.Source, job.Text))
                    return;
                output = new TranslationOutput(job.Text, new TranslationResult(text), false);
            }
        }

        private void Publish(Job job, bool show)
        {
            if (job.Result == null || string.IsNullOrWhiteSpace(job.Result.Text))
                return;
            if (show)
                Show(job);
            // Logging happens in the background, but still one after another.
            publishing = publishing.ContinueWith(
                _ => onPublished(job.Text, job.IsComplete, job.Result), TaskScheduler.Default).Unwrap();
        }

        private void Show(Job job)
        {
            if (job.Result != null && !string.IsNullOrWhiteSpace(job.Result.Text))
                output = new TranslationOutput(job.Text, job.Result, job.IsComplete);
        }
    }
}
