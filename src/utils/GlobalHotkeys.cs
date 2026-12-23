using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

using LiveCaptionsTranslator.apis;

namespace LiveCaptionsTranslator.utils
{
    /// <summary>
    /// Hotkeys that also work while another program is in front, e.g. a game or the browser with the stream.
    /// (Ideas by eatfio and GoldBro233)
    /// </summary>
    public sealed class GlobalHotkeys
    {
        // Not Ctrl+Alt: that is AltGr, which types letters on many keyboards.
        private const uint MODIFIERS = WindowsAPI.MOD_CONTROL | WindowsAPI.MOD_SHIFT | WindowsAPI.MOD_NOREPEAT;

        private readonly nint hWnd;
        private readonly List<(Key key, Action action)> hotkeys;
        private readonly HashSet<int> registered = [];

        public GlobalHotkeys(Window window, params (Key key, Action action)[] hotkeys)
        {
            this.hotkeys = [.. hotkeys];
            hWnd = new WindowInteropHelper(window).EnsureHandle();
            HwndSource.FromHwnd(hWnd)?.AddHook(OnMessage);
        }

        public void SetEnabled(bool enabled)
        {
            foreach (int id in registered)
                WindowsAPI.UnregisterHotKey(hWnd, id);
            registered.Clear();
            if (!enabled)
                return;

            var failed = new List<string>();
            for (int i = 0; i < hotkeys.Count; i++)
            {
                int id = i + 1;
                if (WindowsAPI.RegisterHotKey(hWnd, id, MODIFIERS, (uint)KeyInterop.VirtualKeyFromKey(hotkeys[i].key)))
                    registered.Add(id);
                else
                    failed.Add($"Ctrl+Shift+{hotkeys[i].key}");
            }
            if (failed.Count > 0)
                SnackbarHost.Show("[WARNING] Some hotkeys are used by another program.", string.Join(", ", failed),
                    SnackbarType.Warning, timeout: 4, closeButton: true);
        }

        private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
        {
            if (message == WindowsAPI.WM_HOTKEY && registered.Contains((int)wParam))
            {
                hotkeys[(int)wParam - 1].action();
                handled = true;
            }
            return nint.Zero;
        }
    }
}
