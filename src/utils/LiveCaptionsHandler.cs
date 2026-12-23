using System.Diagnostics;
using System.Windows.Automation;

using LiveCaptionsTranslator.apis;

namespace LiveCaptionsTranslator.utils
{
    public static class LiveCaptionsHandler
    {
        public static readonly string PROCESS_NAME = "LiveCaptions";

        private const int LAUNCH_TIMEOUT_MS = 15_000;
        private const int KEEP_HIDDEN_INTERVAL_MS = 300;
        private const int OFF_SCREEN = -32000;
        private const int OFF_SCREEN_THRESHOLD = -10000;
        private const int HIDDEN_STYLE =
            WindowsAPI.WS_EX_TOOLWINDOW | WindowsAPI.WS_EX_TRANSPARENT | WindowsAPI.WS_EX_NOACTIVATE;

        private static AutomationElement? captionsTextBlock = null;
        private static RECT? visibleRect = null;
        private static long lastHiddenCheck = 0;

        /// <summary>
        /// Whether LiveCaptions is supposed to be hidden, also after it had to be started again.
        /// </summary>
        public static bool IsHidden { get; private set; } = false;

        public static AutomationElement LaunchLiveCaptions()
        {
            // Init
            KillAllProcessesByPName(PROCESS_NAME);
            captionsTextBlock = null;
            var process = Process.Start(PROCESS_NAME);

            // Search for window
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < LAUNCH_TIMEOUT_MS)
            {
                try
                {
                    var window = FindWindowByPId(process.Id);
                    if (window?.Current.ClassName == "LiveCaptionsDesktopWindow")
                        return window;
                }
                catch (ElementNotAvailableException)
                {
                }
                Thread.Sleep(20);
            }
            throw new Exception("Failed to launch LiveCaptions!");
        }

        public static AutomationElement RelaunchLiveCaptions()
        {
            var window = LaunchLiveCaptions();
            if (IsHidden)
                HideLiveCaptions(window);
            return window;
        }

        public static void KillLiveCaptions(AutomationElement window)
        {
            // Search for process
            nint hWnd = new nint((long)window.Current.NativeWindowHandle);
            WindowsAPI.GetWindowThreadProcessId(hWnd, out int processId);
            var process = Process.GetProcessById(processId);

            // Kill process
            process.Kill();
            process.WaitForExit();
        }

        /// <summary>
        /// Hides LiveCaptions by making it transparent and moving it off the screen.
        /// It used to be minimized, but since Windows 11 24H2 LiveCaptions can crash when it gets new captions
        /// while it is minimized. (Found by sepuhMazda)
        /// </summary>
        public static void HideLiveCaptions(AutomationElement window)
        {
            nint hWnd = new nint((long)window.Current.NativeWindowHandle);
            if (WindowsAPI.GetWindowRect(hWnd, out RECT rect) && rect.Left > OFF_SCREEN_THRESHOLD)
                visibleRect = rect;

            IsHidden = true;
            int exStyle = WindowsAPI.GetWindowLong(hWnd, WindowsAPI.GWL_EXSTYLE);
            WindowsAPI.SetWindowLong(hWnd, WindowsAPI.GWL_EXSTYLE,
                exStyle | HIDDEN_STYLE | WindowsAPI.WS_EX_LAYERED);
            WindowsAPI.SetLayeredWindowAttributes(hWnd, 0, 0, WindowsAPI.LWA_ALPHA);
            WindowsAPI.SetWindowPos(hWnd, nint.Zero, OFF_SCREEN, OFF_SCREEN, 0, 0,
                WindowsAPI.SWP_NOSIZE | WindowsAPI.SWP_NOZORDER | WindowsAPI.SWP_NOACTIVATE);
        }

        /// <summary>
        /// LiveCaptions resets its position and transparency by itself, especially right after the start.
        /// </summary>
        public static void KeepHidden(AutomationElement window)
        {
            if (!IsHidden || Environment.TickCount64 - lastHiddenCheck < KEEP_HIDDEN_INTERVAL_MS)
                return;
            lastHiddenCheck = Environment.TickCount64;

            nint hWnd = new nint((long)window.Current.NativeWindowHandle);
            bool isOffScreen = WindowsAPI.GetWindowRect(hWnd, out RECT rect) && rect.Left <= OFF_SCREEN_THRESHOLD;
            bool isTransparent =
                WindowsAPI.GetLayeredWindowAttributes(hWnd, out _, out byte alpha, out uint flags) &&
                (flags & WindowsAPI.LWA_ALPHA) != 0 && alpha == 0;
            if (!isOffScreen || !isTransparent)
                HideLiveCaptions(window);
        }

        public static void RestoreLiveCaptions(AutomationElement window)
        {
            nint hWnd = new nint((long)window.Current.NativeWindowHandle);
            IsHidden = false;

            int exStyle = WindowsAPI.GetWindowLong(hWnd, WindowsAPI.GWL_EXSTYLE);
            WindowsAPI.SetWindowLong(hWnd, WindowsAPI.GWL_EXSTYLE, exStyle & ~HIDDEN_STYLE);
            WindowsAPI.SetLayeredWindowAttributes(hWnd, 0, 255, WindowsAPI.LWA_ALPHA);
            WindowsAPI.ShowWindow(hWnd, WindowsAPI.SW_RESTORE);

            if (WindowsAPI.GetWindowRect(hWnd, out RECT rect) && rect.Left <= OFF_SCREEN_THRESHOLD)
                WindowsAPI.SetWindowPos(hWnd, nint.Zero, visibleRect?.Left ?? 300, visibleRect?.Top ?? 100, 0, 0,
                    WindowsAPI.SWP_NOSIZE | WindowsAPI.SWP_NOZORDER);
            WindowsAPI.SetForegroundWindow(hWnd);
        }

        public static void FixLiveCaptions(AutomationElement window)
        {
            nint hWnd = new nint((long)window.Current.NativeWindowHandle);

            RECT rect;
            if (!WindowsAPI.GetWindowRect(hWnd, out rect))
                throw new Exception("Unable to get the window rectangle of LiveCaptions!");
            int width = rect.Right - rect.Left;
            int height = rect.Bottom - rect.Top;
            int x = rect.Left;
            int y = rect.Top;

            bool isSuccess = true;
            // Negative positions are normal on a monitor to the left of or above the main one.
            if (x <= OFF_SCREEN_THRESHOLD || y <= OFF_SCREEN_THRESHOLD || width < 100 || height < 100)
                isSuccess = WindowsAPI.MoveWindow(hWnd, 800, 600, 600, 200, true);
            if (!isSuccess)
                throw new Exception("Failed to fix LiveCaptions!");
        }

        public static string GetCaptions(AutomationElement window)
        {
            if (captionsTextBlock == null)
                captionsTextBlock = FindElementByAId(window, "CaptionsTextBlock");
            try
            {
                return captionsTextBlock?.Current.Name ?? string.Empty;
            }
            catch (ElementNotAvailableException)
            {
                captionsTextBlock = null;
                throw;
            }
        }

        private static AutomationElement? FindWindowByPId(int processId)
        {
            var condition = new PropertyCondition(AutomationElement.ProcessIdProperty, processId);
            return AutomationElement.RootElement.FindFirst(TreeScope.Children, condition);
        }

        public static AutomationElement? FindElementByAId(
            AutomationElement window, string automationId, CancellationToken token = default)
        {
            try
            {
                PropertyCondition condition = new PropertyCondition(
                    AutomationElement.AutomationIdProperty, automationId);
                return window.FindFirst(TreeScope.Descendants, condition);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (NullReferenceException)
            {
                return null;
            }
        }

        public static void PrintAllElementsAId(AutomationElement window)
        {
            var treeWalker = TreeWalker.RawViewWalker;
            var stack = new Stack<AutomationElement>();
            stack.Push(window);

            while (stack.Count > 0)
            {
                var element = stack.Pop();
                if (!string.IsNullOrEmpty(element.Current.AutomationId))
                    Console.WriteLine(element.Current.AutomationId);

                var child = treeWalker.GetFirstChild(element);
                while (child != null)
                {
                    stack.Push(child);
                    child = treeWalker.GetNextSibling(child);
                }
            }
        }

        public static bool ClickSettingsButton(AutomationElement window)
        {
            var settingsButton = FindElementByAId(window, "SettingsButton");
            if (settingsButton != null)
            {
                var invokePattern = settingsButton.GetCurrentPattern(InvokePattern.Pattern) as InvokePattern;
                if (invokePattern != null)
                {
                    invokePattern.Invoke();
                    return true;
                }
            }
            return false;
        }

        private static void KillAllProcessesByPName(string processName)
        {
            var processes = Process.GetProcessesByName(processName);
            if (processes.Length == 0)
                return;
            foreach (Process process in processes)
            {
                process.Kill();
                process.WaitForExit();
            }
        }
    }
}
