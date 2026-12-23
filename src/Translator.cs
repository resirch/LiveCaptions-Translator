using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Windows.Automation;

using LiveCaptionsTranslator.apis;
using LiveCaptionsTranslator.models;
using LiveCaptionsTranslator.utils;

namespace LiveCaptionsTranslator
{
    public static class Translator
    {
        private static AutomationElement? window = null;
        private static Caption? caption = null;
        private static Setting? setting = null;

        private static readonly ConcurrentQueue<CaptionSegmenter.Segment> pendingTextQueue = new();
        private static readonly TranslationTaskQueue translationTaskQueue =
            new(Translate, OnTranslated, () => TranslateAPI.MaxParallel);
        private static readonly ContextMemory contextMemory = new();
        private static readonly TranslationCache translationCache = new();
        // Only one entry of the history is compared and written at a time.
        private static readonly SemaphoreSlim historyLock = new(1, 1);
        private static Glossary glossary = new(string.Empty);
        private static string glossaryText = string.Empty;
        private static long lastCaptionChange = Environment.TickCount64;
        private static volatile bool isStopping = false;

        public static AutomationElement? Window
        {
            get => window;
            set => window = value;
        }
        public static Caption? Caption => caption;
        public static Setting? Setting => setting;

        public static bool LogOnlyFlag { get; private set; } = false;
        public static bool FirstUseFlag { get; set; } = false;

        public static event Action? TranslationLogged;

        static Translator()
        {
            window = LiveCaptionsHandler.LaunchLiveCaptions();
            LiveCaptionsHandler.FixLiveCaptions(Window);
            LiveCaptionsHandler.HideLiveCaptions(Window);

            if (!File.Exists(models.Setting.FilePath))
                FirstUseFlag = true;

            caption = Caption.GetInstance();
            setting = Setting.Load();
        }

        /// <summary>
        /// Ends the loops. Otherwise they would take the end of LiveCaptions for a crash and start it again
        /// while the program is closing.
        /// </summary>
        public static void Stop()
        {
            isStopping = true;
        }

        public static void SyncLoop()
        {
            var segmenter = new CaptionSegmenter();

            while (!isStopping)
            {
                if (Window == null)
                {
                    Thread.Sleep(2000);
                    continue;
                }

                try
                {
                    SyncCaptions(Window, segmenter);
                }
                catch (ElementNotAvailableException)
                {
                    Window = null;
                    continue;
                }
                catch (Exception ex)
                {
                    // One text that can't be handled must not end the captions until the next start.
                    SnackbarHost.Show("[ERROR] Reading the captions failed.", ex.Message, SnackbarType.Error,
                        timeout: 2, closeButton: true);
                    Thread.Sleep(1000);
                }

                Thread.Sleep(25);
            }
        }

        private static void SyncCaptions(AutomationElement window, CaptionSegmenter segmenter)
        {
            // Check LiveCaptions.exe still alive
            _ = window.Current.Name;
            LiveCaptionsHandler.KeepHidden(window);
            // Get the text recognized by LiveCaptions (10-20ms)
            string fullText = LiveCaptionsHandler.GetCaptions(window);
            if (string.IsNullOrWhiteSpace(fullText))
                return;

            fullText = CaptionSegmenter.Preprocess(fullText);
            // Note: Users can end a sentence by hand when LiveCaptions is slow to do so.
            fullText = SentenceBreaker.Apply(fullText);
            if (fullText.Length == 0)
                return;

            // Prevent adding the last sentence from previous running to log cards
            // before the first sentence is completed.
            if (fullText.IndexOfAny(TextUtil.PUNC_EOS) == -1 && Caption.Contexts.Count > 0)
                ClearContexts();

            var reading = segmenter.Read(fullText, new CaptionSegmenter.Options
            {
                MaxSyncInterval = Setting.MaxSyncInterval,
                MaxIdleInterval = Setting.MaxIdleInterval,
                SplitLongSentences = Setting.SplitLongSentences,
                CompleteOnly = Setting.CompleteOnly
            });

            // `OverlayOriginalCaption`: The sentence to be displayed on Overlay Window.
            int overlayStart = reading.LatestStart;
            for (int historyCount = Math.Min(Setting.DisplaySentences, Caption.Contexts.Count);
                 historyCount > 0 && overlayStart > 1;
                 historyCount--)
                overlayStart = fullText[0..(overlayStart - 1)].LastIndexOfAny(TextUtil.PUNC_EOS) + 1;
            string overlayCaption = TextUtil.RestoreDecimals(fullText.Substring(overlayStart));
            if (string.CompareOrdinal(Caption.OverlayOriginalCaption, overlayCaption) != 0)
                Caption.OverlayOriginalCaption = overlayCaption;

            // `DisplayOriginalCaption`: The sentence to be displayed on Main Window.
            // If the last sentence is too long, truncate it when displayed.
            string displayCaption = TextUtil.RestoreDecimals(
                TextUtil.ShortenDisplaySentence(reading.Latest, TextUtil.VERYLONG_THRESHOLD));
            if (string.CompareOrdinal(Caption.DisplayOriginalCaption, displayCaption) != 0)
            {
                Caption.DisplayOriginalCaption = displayCaption;
                Interlocked.Exchange(ref lastCaptionChange, Environment.TickCount64);
            }

            foreach (var segment in reading.Segments)
                pendingTextQueue.Enqueue(segment);
        }

        public static async Task TranslateLoop()
        {
            while (!isStopping)
            {
                // Check LiveCaptions.exe still alive
                if (Window == null && !isStopping)
                {
                    Caption.DisplayTranslatedCaption = "[WARNING] LiveCaptions was unexpectedly closed, restarting...";
                    try
                    {
                        Window = LiveCaptionsHandler.RelaunchLiveCaptions();
                        Caption.DisplayTranslatedCaption = "";
                    }
                    catch (Exception ex)
                    {
                        Caption.DisplayTranslatedCaption = $"[ERROR] LiveCaptions could not be started: {ex.Message}";
                        await Task.Delay(5000);
                        continue;
                    }
                }

                while (pendingTextQueue.TryDequeue(out var segment))
                {
                    if (LogOnlyFlag)
                        await LogOnly(segment.Text);
                    else
                        translationTaskQueue.Enqueue(segment.Text, segment.IsComplete);
                }

                await Task.Delay(20);
            }
        }

        public static async Task DisplayLoop()
        {
            TranslationOutput? shown = null;
            long lastTranslation = Environment.TickCount64;

            while (!isStopping)
            {
                var output = translationTaskQueue.Output;
                bool isChanged = output != shown;
                shown = output;

                if (LogOnlyFlag)
                {
                    if (Caption.DisplayTranslatedCaption != "[Paused]")
                    {
                        Caption.TranslatedCaption = string.Empty;
                        Caption.DisplayTranslatedCaption = "[Paused]";
                        Caption.ShowOverlayTranslation("[Paused]", string.Empty);
                    }
                }
                else if (isChanged && !string.IsNullOrWhiteSpace(output.Result.Text))
                {
                    var (text, notice) = (output.Result.Text, output.Result.Notice);

                    // Main page
                    Caption.TranslatedCaption = text;
                    Caption.DisplayTranslatedCaption = (notice.Length > 0 ? notice + " " : string.Empty) +
                        TextUtil.ShortenDisplaySentence(text, TextUtil.VERYLONG_THRESHOLD);
                    // Overlay window
                    Caption.ShowOverlayTranslation(notice, text);
                    lastTranslation = Environment.TickCount64;
                }

                long lastChange = Math.Max(lastTranslation, Interlocked.Read(ref lastCaptionChange));
                int clearAfter = Setting.OverlayWindow.ClearAfterSeconds;
                if (clearAfter > 0 && !LogOnlyFlag && Environment.TickCount64 - lastChange > clearAfter * 1000L)
                    Caption.ClearOverlay();

                // If the original sentence is a complete sentence, choke for better visual experience.
                if (isChanged && output.IsFinal)
                    await Task.Delay(720);
                await Task.Delay(40);
            }
        }

        /// <summary>
        /// Translates one segment. Returns null if there is nothing worth showing.
        /// </summary>
        private static async Task<TranslationResult?> Translate(
            string text, bool isComplete, Action<string> onProgress, CancellationToken token)
        {
            var watch = Stopwatch.StartNew();
            string source = Setting.RemoveFillers ? SplitRules.RemoveFillers(text) : text;
            string scope = string.Join('\n', Setting.ApiName, Setting.TargetLanguage, Setting.Glossary,
                TranslateAPI.GetPrompt(Setting.ApiName), (Setting[Setting.ApiName] as BaseLLMConfig)?.ModelName);

            string? translation = translationCache.Find(scope, source);
            bool isReliable = true;
            if (translation == null)
            {
                translation = await RequestTranslation(source, isInsisting: false, onProgress, token);

                if (TranslateAPI.IsLLMBased && !IsNotice(translation) &&
                    TranslationQuality.IsUntranslated(source, translation, Setting.TargetLanguage))
                {
                    // The sentence was repeated instead of translated. The next preview or the complete sentence
                    // will follow soon, so only the latter is worth another request.
                    if (!isComplete)
                        return null;
                    string secondTry = await RequestTranslation(source, isInsisting: true, null, token);
                    if (!IsNotice(secondTry))
                        translation = secondTry;
                    isReliable = !TranslationQuality.IsUntranslated(source, translation, Setting.TargetLanguage);
                }

                if (!IsNotice(translation) && isReliable)
                    translationCache.Add(scope, source, translation);
            }

            string notice = string.Empty;
            if (IsNotice(translation) && Setting.FallbackToGoogle && !Setting.ApiName.StartsWith("Google"))
            {
                string fallback = await TranslateAPI.Google(GetGlossary().ReplaceTerms(source), token);
                if (!IsNotice(fallback))
                {
                    translation = GetGlossary().CorrectTranslation(fallback);
                    notice = "[Google]";
                }
            }

            if (IsNotice(translation))
                return new TranslationResult(translation, IsError: true, IsReliable: false);
            if (Setting.MainWindow.LatencyShow)
                notice = $"[{watch.ElapsedMilliseconds,4} ms]" + notice;
            return new TranslationResult(translation, notice, IsReliable: isReliable);
        }

        private static async Task<string> RequestTranslation(
            string text, bool isInsisting, Action<string>? onProgress, CancellationToken token)
        {
            var glossary = GetGlossary();
            string apiName = Setting.ApiName;
            var contexts = Setting.ContextAware ? contextMemory.Before(text, Setting.NumContexts) : [];

            string translation;
            if (TranslateAPI.IsLLM(apiName))
            {
                var request = new PromptRequest(
                    TranslateAPI.GetPrompt(apiName), LanguageNames.ForPrompt(Setting.TargetLanguage), text)
                {
                    Contexts = contexts,
                    Terms = glossary.FindTerms(text),
                    Insist = isInsisting
                };
                Action<string>? onText = Setting.StreamTranslation && onProgress != null
                    ? partial => onProgress(glossary.CorrectTranslation(partial))
                    : null;
                translation = await TranslateAPI.TranslateWithLLM(apiName, request, onText, token);
            }
            else
            {
                var translate = TranslateAPI.TRANSLATE_FUNCTIONS[apiName];
                text = glossary.ReplaceTerms(text);
                translation = string.Empty;
                if (contexts.Count > 0)
                {
                    string context = string.Join(' ', contexts.Select(entry => entry.source));
                    translation = await translate($"{context} {PromptBuilder.Enclose(text)}", token);
                    if (!IsNotice(translation))
                        translation = RegexPatterns.TargetSentence().Match(translation).Groups[1].Value;
                }
                // Also if the API has lost the marks around the sentence.
                if (string.IsNullOrWhiteSpace(translation))
                    translation = await translate(text, token);
            }

            return IsNotice(translation) ? translation : glossary.CorrectTranslation(translation);
        }

        private static bool IsNotice(string text) => text.StartsWith("[ERROR]") || text.StartsWith("[WARNING]");

        private static Glossary GetGlossary()
        {
            string text = Setting.Glossary ?? string.Empty;
            if (!ReferenceEquals(text, glossaryText))
                (glossary, glossaryText) = (new Glossary(text), text);
            return glossary;
        }

        private static async Task OnTranslated(string originalText, bool isComplete, TranslationResult result)
        {
            // The same error follows for the complete sentence.
            if (result.IsError && !isComplete)
                return;
            if (isComplete && !result.IsError && result.IsReliable)
                contextMemory.Add(originalText, result.Text);

            await historyLock.WaitAsync();
            try
            {
                bool isOverwrite = await IsOverwrite(originalText);
                if (!isOverwrite)
                    await AddContexts();
                await Log(originalText, result.Text, isOverwrite);
            }
            finally
            {
                historyLock.Release();
            }
        }

        /// <summary>
        /// Pauses the translation. The captions are still written to the history.
        /// </summary>
        public static void SetLogOnly(bool enabled)
        {
            LogOnlyFlag = enabled;
            translationTaskQueue.Clear();
            ClearContexts();
            if (!enabled)
            {
                Caption.DisplayTranslatedCaption = string.Empty;
                Caption.ShowOverlayTranslation(string.Empty, string.Empty);
            }
        }

        public static async Task Log(string originalText, string translatedText,
            bool isOverwrite = false, CancellationToken token = default)
        {
            string targetLanguage, apiName;
            if (Setting != null)
            {
                targetLanguage = Setting.TargetLanguage;
                apiName = Setting.ApiName;
            }
            else
            {
                targetLanguage = "N/A";
                apiName = "N/A";
            }

            try
            {
                if (isOverwrite)
                    await SQLiteHistoryLogger.DeleteLastTranslation(token);
                await SQLiteHistoryLogger.LogTranslation(originalText, translatedText, targetLanguage, apiName);
                TranslationLogged?.Invoke();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                SnackbarHost.Show("[ERROR] Logging history failed.", ex.Message, SnackbarType.Error,
                    timeout: 2, closeButton: true);
            }
        }

        public static async Task LogOnly(string originalText, CancellationToken token = default)
        {
            await historyLock.WaitAsync(token);
            try
            {
                if (await IsOverwrite(originalText, token))
                    await SQLiteHistoryLogger.DeleteLastTranslation(token);
                await SQLiteHistoryLogger.LogTranslation(originalText, "N/A", "N/A", "LogOnly");
                TranslationLogged?.Invoke();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                SnackbarHost.Show("[ERROR] Logging history failed.", ex.Message, SnackbarType.Error,
                    timeout: 2, closeButton: true);
            }
            finally
            {
                historyLock.Release();
            }
        }

        public static async Task AddContexts(CancellationToken token = default)
        {
            var lastLog = await SQLiteHistoryLogger.LoadLastTranslation(token);
            if (lastLog == null)
                return;

            Caption?.AddContext(lastLog);
        }

        public static void ClearContexts()
        {
            Caption?.ClearContexts();
            contextMemory.Clear();
        }

        // If this text is too similar to the last one, overwrite it when logging.
        public static async Task<bool> IsOverwrite(string originalText, CancellationToken token = default)
        {
            string lastOriginalText = await SQLiteHistoryLogger.LoadLastSourceText(token);
            return !string.IsNullOrEmpty(lastOriginalText) && TextUtil.IsRevision(lastOriginalText, originalText);
        }
    }
}
