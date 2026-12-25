using System.Windows;

using LiveCaptionsTranslator.utils;

namespace LiveCaptionsTranslator
{
    public partial class App : Application
    {
        App()
        {
            AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
            Translator.Setting?.Save();

            Task.Run(() => Translator.SyncLoop());
            Task.Run(() => Translator.TranslateLoop());
            Task.Run(() => Translator.DisplayLoop());
        }

        private static void OnProcessExit(object sender, EventArgs e)
        {
            var window = Translator.Window;
            Translator.Stop();
            if (window != null)
            {
                LiveCaptionsHandler.RestoreLiveCaptions(window);
                LiveCaptionsHandler.KillLiveCaptions(window);
            }
            // A window may have been moved right before the end.
            Translator.Setting?.Save();
        }
    }
}
