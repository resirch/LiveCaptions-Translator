using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Threading;

using LiveCaptionsTranslator.models;

namespace LiveCaptionsTranslator.utils
{
    public static class WindowHandler
    {
        // Moving or resizing a window raises an event for every step, and saving writes the whole setting file.
        // So the position is saved once, as soon as the window has not moved for this long.
        private static readonly TimeSpan saveDelay = TimeSpan.FromMilliseconds(500);
        private static DispatcherTimer? saveTimer;

        public static Rect SaveState(Window? window, Setting? setting)
        {
            if (window == null || setting == null)
                return Rect.Empty;
            string windowName = window.GetType().Name;
            setting.WindowBounds[windowName] = Regex.Replace(
                window.RestoreBounds.ToString(System.Globalization.CultureInfo.InvariantCulture),
                @"(\d+\.\d{1})\d+", "$1");
            SaveLater(setting);
            return window.RestoreBounds;
        }

        private static void SaveLater(Setting setting)
        {
            if (saveTimer == null)
            {
                saveTimer = new DispatcherTimer { Interval = saveDelay };
                saveTimer.Tick += (s, e) =>
                {
                    saveTimer.Stop();
                    setting.Save();
                };
            }
            saveTimer.Stop();
            saveTimer.Start();
        }

        public static Rect LoadState(Window? window, Setting? setting)
        {
            if (window == null || setting == null)
                return Rect.Empty;
            string windowName = window.GetType().Name;
            Rect bound = Rect.Parse(setting.WindowBounds[windowName]);
            return bound;
        }

        public static void RestoreState(Window? window, Rect bound)
        {
            if (window == null || bound.IsEmpty)
                return;
            window.Top = bound.Top;
            window.Left = bound.Left;

            // The overlay window fits its height to the text, but its width is chosen by the user.
            if (window.SizeToContent is SizeToContent.Manual or SizeToContent.Height)
                window.Width = Math.Max(bound.Width, window.MinWidth);
            if (window.SizeToContent == SizeToContent.Manual)
                window.Height = bound.Height;
        }

        /// <summary>
        /// Restores the window where it was, or at <paramref name="defaultBound"/> if that monitor is gone.
        /// </summary>
        public static void RestoreState(Window window, Setting? setting, Rect defaultBound)
        {
            Rect bound = LoadState(window, setting);
            RestoreState(window, IsOnScreen(bound) ? bound : defaultBound);
        }

        // Not only on the primary monitor. (Found by birowsi)
        private static bool IsOnScreen(Rect bound)
        {
            if (bound.IsEmpty)
                return false;
            var screens = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            // Enough of the title bar must be visible to drag the window.
            return bound.Left + 50 < screens.Right && bound.Right - 50 > screens.Left &&
                   bound.Top + 20 < screens.Bottom && bound.Top >= screens.Top - 10;
        }
    }
}
