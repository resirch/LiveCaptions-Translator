using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

using LiveCaptionsTranslator.utils;

namespace LiveCaptionsTranslator
{
    public partial class MainWindow : FluentWindow
    {
        public OverlayWindow? OverlayWindow { get; set; } = null;
        public bool IsAutoHeight { get; set; } = true;

        private readonly GlobalHotkeys hotkeys;

        public MainWindow()
        {
            InitializeComponent();
            ApplicationThemeManager.ApplySystemTheme();

            Loaded += (s, e) =>
            {
                SystemThemeWatcher.Watch(this, WindowBackdropType.Mica, true);
                RootNavigation.Navigate(typeof(CaptionPage));
                IsAutoHeight = true;
                hotkeys.SetEnabled(Translator.Setting.GlobalHotkeys);
                ShowTrayIcon(Translator.Setting.MinimizeToTray);
                if (Translator.Setting.OverlayWindow.IsOpen)
                    ShowOverlay(true);
                CheckForFirstUse();
                CheckForUpdates();
            };

            double screenWidth = SystemParameters.PrimaryScreenWidth;
            double screenHeight = SystemParameters.PrimaryScreenHeight;
            WindowHandler.RestoreState(this, Translator.Setting, new Rect(
                (screenWidth - 775) / 2, screenHeight * 3 / 4 - 167, 775, 167));

            ToggleTopmost(Translator.Setting.MainWindow.Topmost);
            ShowLogCard(Translator.Setting.MainWindow.CaptionLogEnabled);

            hotkeys = new GlobalHotkeys(this,
                (Key.F9, () => ShowOverlay(OverlayWindow == null)),
                (Key.F10, () => OverlayWindow?.SetClickThrough(!OverlayWindow.IsClickThrough)),
                (Key.F11, () => SetLogOnly(!Translator.LogOnlyFlag)),
                (Key.F12, SentenceBreaker.RequestBreak));
            Translator.Setting.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(models.Setting.GlobalHotkeys))
                    hotkeys.SetEnabled(Translator.Setting.GlobalHotkeys);
                if (e.PropertyName == nameof(models.Setting.MinimizeToTray))
                    ShowTrayIcon(Translator.Setting.MinimizeToTray);
            };
            StateChanged += (s, e) =>
            {
                if (WindowState == WindowState.Minimized && Translator.Setting.MinimizeToTray)
                    Hide();
            };
        }

        private void SentenceBreakButton_Click(object sender, RoutedEventArgs e)
        {
            // Once focused, the button also responds to Space and Enter.
            SentenceBreaker.RequestBreak();
        }

        private void TopmostButton_Click(object sender, RoutedEventArgs e)
        {
            ToggleTopmost(!this.Topmost);
        }

        private void OverlayModeButton_Click(object sender, RoutedEventArgs e)
        {
            ShowOverlay(OverlayWindow == null);
        }

        private void ShowOverlay(bool enabled)
        {
            if (enabled == (OverlayWindow != null))
                return;

            if (OverlayModeButton.Icon is SymbolIcon symbolIcon)
            {
                symbolIcon.Symbol = enabled ? SymbolRegular.ClosedCaption24 : SymbolRegular.ClosedCaptionOff24;
                symbolIcon.Filled = enabled;
            }
            Translator.Setting.OverlayWindow.IsOpen = enabled;

            if (enabled)
            {
                var overlayWindow = new OverlayWindow();
                double screenWidth = SystemParameters.PrimaryScreenWidth;
                double screenHeight = SystemParameters.PrimaryScreenHeight;
                WindowHandler.RestoreState(overlayWindow, Translator.Setting, new Rect(
                    (screenWidth - 650) / 2, screenHeight * 5 / 6 - 135, 650, 135));

                overlayWindow.SizeChanged += (s, e) => WindowHandler.SaveState(overlayWindow, Translator.Setting);
                overlayWindow.LocationChanged += (s, e) => WindowHandler.SaveState(overlayWindow, Translator.Setting);
                OverlayWindow = overlayWindow;
                overlayWindow.Show();
            }
            else
            {
                OverlayWindow?.Close();
                OverlayWindow = null;
            }
        }

        private void LogOnlyButton_Click(object sender, RoutedEventArgs e)
        {
            SetLogOnly(!Translator.LogOnlyFlag);
        }

        private void SetLogOnly(bool enabled)
        {
            Translator.SetLogOnly(enabled);
            if (LogOnlyButton.Icon is SymbolIcon symbolIcon)
                symbolIcon.Filled = enabled;
        }

        private void ShowTrayIcon(bool enabled)
        {
            if (enabled && !TrayIcon.IsRegistered)
                TrayIcon.Register();
            else if (!enabled && TrayIcon.IsRegistered)
            {
                TrayIcon.Unregister();
                RestoreFromTray();
            }
        }

        private void TrayIcon_LeftClick(object sender, RoutedEventArgs e)
        {
            RestoreFromTray();
        }

        private void TrayShowMenuItem_Click(object sender, RoutedEventArgs e)
        {
            RestoreFromTray();
        }

        private void TrayOverlayMenuItem_Click(object sender, RoutedEventArgs e)
        {
            ShowOverlay(OverlayWindow == null);
        }

        private void TrayPauseMenuItem_Click(object sender, RoutedEventArgs e)
        {
            SetLogOnly(!Translator.LogOnlyFlag);
        }

        private void TrayExitMenuItem_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void RestoreFromTray()
        {
            if (IsVisible)
                return;
            Show();
            WindowState = WindowState.Normal;
            Activate();
        }

        private void CaptionLogButton_Click(object sender, RoutedEventArgs e)
        {
            Translator.Setting.MainWindow.CaptionLogEnabled = !Translator.Setting.MainWindow.CaptionLogEnabled;
            ShowLogCard(Translator.Setting.MainWindow.CaptionLogEnabled);
            CaptionPage.Instance?.AutoHeight();
        }

        private void MainWindow_LocationChanged(object sender, EventArgs e)
        {
            var window = sender as Window;
            WindowHandler.SaveState(window, Translator.Setting);
        }

        private void MainWindow_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            MainWindow_LocationChanged(sender, e);
            IsAutoHeight = false;
        }

        public void ToggleTopmost(bool enabled)
        {
            if (TopmostButton.Icon is SymbolIcon symbolIcon)
                symbolIcon.Filled = enabled;
            this.Topmost = enabled;
            Translator.Setting.MainWindow.Topmost = enabled;
        }

        private void CheckForFirstUse()
        {
            if (!Translator.FirstUseFlag)
                return;

            RootNavigation.Navigate(typeof(SettingPage));
            LiveCaptionsHandler.RestoreLiveCaptions(Translator.Window);

            Dispatcher.InvokeAsync(() =>
            {
                var welcomeWindow = new WelcomeWindow
                {
                    Owner = this
                };
                welcomeWindow.Show();
            }, System.Windows.Threading.DispatcherPriority.Background);
        }

        private async Task CheckForUpdates()
        {
            if (Translator.FirstUseFlag)
                return;

            string latestVersion = string.Empty;
            try
            {
                latestVersion = await UpdateUtil.GetLatestVersion();
            }
            catch (Exception ex)
            {
                SnackbarHost.Show("[ERROR] Update Check Failed.", ex.Message, SnackbarType.Error,
                    timeout: 2, closeButton: true);

                return;
            }

            var currentVersion = Assembly.GetExecutingAssembly().GetName().Version;
            var ignoredVersion = Translator.Setting.IgnoredUpdateVersion;
            if (!string.IsNullOrEmpty(ignoredVersion) && ignoredVersion == latestVersion)
                return;
            if (UpdateUtil.IsNewer(latestVersion, currentVersion))
            {
                var dialog = new Wpf.Ui.Controls.MessageBox
                {
                    Title = "New Version Available",
                    Content = $"A new version has been detected: {latestVersion}\n" +
                              $"Current version: {currentVersion}\n" +
                              $"Please visit GitHub to download the latest release.",
                    PrimaryButtonText = "Update",
                    CloseButtonText = "Ignore this version"
                };
                var result = await dialog.ShowDialogAsync();

                if (result == Wpf.Ui.Controls.MessageBoxResult.Primary)
                {
                    var url = UpdateUtil.GitHubReleasesUrl;
                    try
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = url,
                            UseShellExecute = true
                        });
                    }
                    catch (Exception ex)
                    {
                        SnackbarHost.Show("[ERROR] Open Browser Failed.", ex.Message, SnackbarType.Error,
                            timeout: 2, closeButton: true);
                    }
                }
                else
                    Translator.Setting.IgnoredUpdateVersion = latestVersion;
            }
        }

        public void ShowLogCard(bool enabled)
        {
            if (CaptionLogButton.Icon is SymbolIcon icon)
            {
                if (enabled)
                    icon.Symbol = SymbolRegular.History24;
                else
                    icon.Symbol = SymbolRegular.HistoryDismiss24;
                CaptionPage.Instance?.CollapseTranslatedCaption(enabled);
            }
        }

        public void AutoHeightAdjust(int minHeight = -1, int maxHeight = -1)
        {
            if (minHeight > 0 && Height < minHeight)
            {
                Height = minHeight;
                IsAutoHeight = true;
            }

            if (IsAutoHeight && maxHeight > 0 && Height > maxHeight)
                Height = maxHeight;
        }
    }
}