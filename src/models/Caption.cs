using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;

using LiveCaptionsTranslator.utils;

namespace LiveCaptionsTranslator.models
{
    public class Caption : INotifyPropertyChanged
    {
        public const int MAX_CONTEXTS = 10;

        private static Caption? instance = null;
        public event PropertyChangedEventHandler? PropertyChanged;

        private string displayOriginalCaption = string.Empty;
        private string displayTranslatedCaption = string.Empty;
        private string overlayOriginalCaption = " ";
        private string overlayCurrentTranslation = " ";
        private string overlayNoticePrefix = " ";

        public string TranslatedCaption { get; set; } = string.Empty;

        // Changed by background threads while the windows read it.
        private readonly Queue<TranslationHistoryEntry> contexts = new(MAX_CONTEXTS);
        private bool isOverlayOriginalCleared = false;
        private bool isOverlayTranslationCleared = false;

        // A copy, the oldest entry first.
        public IReadOnlyList<TranslationHistoryEntry> Contexts
        {
            get
            {
                lock (contexts)
                    return contexts.ToArray();
            }
        }

        public IEnumerable<TranslationHistoryEntry> DisplayLogCards =>
            GetPreviousContexts(Translator.Setting.DisplaySentences).Reverse();

        public string DisplayOriginalCaption
        {
            get => displayOriginalCaption;
            set
            {
                displayOriginalCaption = value;
                OnPropertyChanged("DisplayOriginalCaption");
            }
        }
        public string DisplayTranslatedCaption
        {
            get => displayTranslatedCaption;
            set
            {
                displayTranslatedCaption = value;
                OnPropertyChanged("DisplayTranslatedCaption");
            }
        }

        public string OverlayOriginalCaption
        {
            get => isOverlayOriginalCleared ? string.Empty : overlayOriginalCaption;
            set
            {
                if (value != overlayOriginalCaption)
                    isOverlayOriginalCleared = false;
                overlayOriginalCaption = value;
                OnPropertyChanged("OverlayOriginalCaption");
            }
        }
        public string OverlayNoticePrefix =>
            isOverlayTranslationCleared ? string.Empty : overlayNoticePrefix;
        public string OverlayCurrentTranslation =>
            isOverlayTranslationCleared ? string.Empty : overlayCurrentTranslation;

        public string OverlayPreviousTranslation =>
            isOverlayTranslationCleared
                ? string.Empty
                : GetPreviousText(Translator.Setting.DisplaySentences, TextType.Translation);

        private Caption()
        {
        }

        public static Caption GetInstance()
        {
            if (instance != null)
                return instance;
            instance = new Caption();
            return instance;
        }

        public void AddContext(TranslationHistoryEntry entry)
        {
            lock (contexts)
            {
                if (contexts.Count >= MAX_CONTEXTS)
                    contexts.Dequeue();
                contexts.Enqueue(entry);
            }
            OnPropertyChanged("DisplayLogCards");
            OnPropertyChanged("OverlayPreviousTranslation");
        }

        public void ClearContexts()
        {
            lock (contexts)
                contexts.Clear();
            OnPropertyChanged("DisplayLogCards");
            OnPropertyChanged("OverlayPreviousTranslation");
        }

        /// <summary>
        /// Empties the overlay window until somebody speaks again.
        /// </summary>
        public void ClearOverlay()
        {
            if (isOverlayOriginalCleared && isOverlayTranslationCleared)
                return;
            isOverlayOriginalCleared = true;
            isOverlayTranslationCleared = true;
            OnPropertyChanged("OverlayOriginalCaption");
            OnOverlayTranslationChanged();
        }

        public void ShowOverlayTranslation(string noticePrefix, string currentTranslation)
        {
            isOverlayTranslationCleared = false;
            overlayNoticePrefix = noticePrefix;
            overlayCurrentTranslation = currentTranslation;
            OnOverlayTranslationChanged();
        }

        private void OnOverlayTranslationChanged()
        {
            OnPropertyChanged("OverlayNoticePrefix");
            OnPropertyChanged("OverlayPreviousTranslation");
            OnPropertyChanged("OverlayCurrentTranslation");
        }

        public string GetPreviousText(int count, TextType textType)
        {
            var contexts = Contexts;
            if (count <= 0 || contexts.Count == 0)
                return string.Empty;

            var prev = contexts
                .Reverse().Take(count).Reverse()
                .Select(entry => entry == null || string.CompareOrdinal(entry.TranslatedText, "N/A") == 0 ||
                                 entry.TranslatedText.Contains("[ERROR]") || entry.TranslatedText.Contains("[WARNING]") ?
                    "" : (textType == TextType.Caption ? entry.SourceText : entry.TranslatedText))
                .Aggregate((accu, cur) =>
                {
                    if (!string.IsNullOrEmpty(accu))
                    {
                        if (Array.IndexOf(TextUtil.PUNC_EOS, accu[^1]) == -1)
                            accu += TextUtil.isCJChar(accu[^1]) ? "。" : ". ";
                        else
                            accu += TextUtil.isCJChar(accu[^1]) ? "" : " ";
                    }
                    cur = RegexPatterns.NoticePrefix().Replace(cur, "");
                    return accu + cur;
                });

            if (textType == TextType.Translation)
                prev = RegexPatterns.NoticePrefix().Replace(prev, "");
            if (!string.IsNullOrEmpty(prev) && Array.IndexOf(TextUtil.PUNC_EOS, prev[^1]) == -1)
                prev += TextUtil.isCJChar(prev[^1]) ? "。" : ".";
            if (!string.IsNullOrEmpty(prev) && Encoding.UTF8.GetByteCount(prev[^1].ToString()) < 2)
                prev += " ";
            return prev;
        }

        public IEnumerable<TranslationHistoryEntry> GetPreviousContexts(int count)
        {
            var contexts = Contexts;
            if (count <= 0 || contexts.Count == 0)
                return [];

            return contexts
                .Reverse().Take(count).Reverse()
                .Where(entry => entry != null && string.CompareOrdinal(entry.TranslatedText, "N/A") != 0 &&
                                !entry.TranslatedText.Contains("[ERROR]") &&
                                !entry.TranslatedText.Contains("[WARNING]"));
        }

        public void OnPropertyChanged([CallerMemberName] string propName = "")
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }

    public enum TextType
    {
        Caption,
        Translation
    }
}