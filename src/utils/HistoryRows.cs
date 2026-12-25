using System.Collections.ObjectModel;

using LiveCaptionsTranslator.models;

namespace LiveCaptionsTranslator.utils
{
    /// <summary>
    /// Keeps the rows of the history page up to date.
    /// A new translation only changes the top of the list, so the other rows stay as they are: nothing has to be
    /// drawn again, and the list does not lose its scroll position.
    /// </summary>
    public static class HistoryRows
    {
        public static void Update(ObservableCollection<TranslationHistoryEntry> rows,
            List<TranslationHistoryEntry> history)
        {
            // The rows before the first one that is still there: deleted, or replaced by a newer version.
            int kept = -1;
            while (rows.Count > 0 && (kept = history.FindIndex(entry => IsSame(entry, rows[0]))) < 0)
                rows.RemoveAt(0);

            int position = 0;
            while (position < kept)
                rows.Insert(position, history[position++]);
            while (position < rows.Count && position < history.Count && IsSame(rows[position], history[position]))
                position++;

            while (rows.Count > position)
                rows.RemoveAt(rows.Count - 1);
            while (position < history.Count)
                rows.Add(history[position++]);
        }

        private static bool IsSame(TranslationHistoryEntry a, TranslationHistoryEntry b) =>
            a.TimestampFull == b.TimestampFull && a.SourceText == b.SourceText &&
            a.TranslatedText == b.TranslatedText && a.ApiUsed == b.ApiUsed && a.TargetLanguage == b.TargetLanguage;
    }
}
