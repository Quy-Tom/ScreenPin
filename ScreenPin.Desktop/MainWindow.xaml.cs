using ScreenPin.Native;
using ScreenPin.Services;
using ScreenPin.Views;
using System;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using ScreenPin.Rendering;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;

namespace ScreenPin;

public partial class MainWindow : Window
{
    private HotkeyService? _hotkeyService;

    private TrayService? _trayService;

    private bool _isCapturing;

    private bool _isExiting;

    private BrowserCaptureServer? _browserCaptureServer;

    public MainWindow()
    {
        InitializeComponent();

        SourceInitialized += MainWindow_SourceInitialized;

        Loaded += MainWindow_Loaded;

        Closing += MainWindow_Closing;

        Closed += MainWindow_Closed;

        InitializeTray();
    }

    #region System Tray

    private void InitializeTray()
    {
        _trayService = new TrayService();

        _trayService.OpenRequested +=
            () => Dispatcher.Invoke(ShowMainWindow);

        _trayService.StaticPinRequested +=
            () => Dispatcher.Invoke(OnHotkeyPressed);

        _trayService.LivePinRequested +=
            () => Dispatcher.Invoke(OnLiveHotkeyPressed);

        _trayService.UnlockRequested +=
            () => Dispatcher.Invoke(OnUnlockHotkeyPressed);

        _trayService.CloseAllRequested +=
            () => Dispatcher.Invoke(CloseAllPins);

        _trayService.ExitRequested +=
            () => Dispatcher.Invoke(ExitApplication);

        _trayService.TogglePinsRequested += () =>
        {
            Dispatcher.Invoke(() =>
            {
                PinVisibilityService.Instance.ToggleAll();
            });
        };

        _trayService.SettingsRequested += () =>
        {
            Dispatcher.Invoke(() =>
            {
                OpenSettings();
            });
        };
    }

    private void ShowMainWindow()
    {
        if (_isExiting || _isCapturing)
            return;

        Show();

        WindowState = WindowState.Normal;

        Activate();
    }

    private void CloseAllPins()
    {
        // Close native GPU pins.
        GpuPinWindow.CloseAll();

        // Close WPF pins.
        var pinWindows =
            Application.Current.Windows
                .OfType<PinWindow>()
                .ToList();

        foreach (var pinWindow in pinWindows)
        {
            pinWindow.Close();
        }
    }

    private async void ExitApplication()
    {
        if (_isExiting)
            return;

        _isExiting = true;

        CloseAllPins();

        try
        {
            await StopBrowserCaptureServerAsync();
        }
        catch (Exception ex)
        {
            AppLogger.Error("MainWindow.StopBrowserCaptureServer", ex);
        }
        finally
        {
            Application.Current.Shutdown();
        }
    }

    #endregion

    #region Global Hotkey


    private void MainWindow_SourceInitialized(
        object? sender,
        EventArgs e)
    {
        _hotkeyService = new HotkeyService(this);

        _hotkeyService.HotkeyPressed +=
            OnHotkeyPressed;

        _hotkeyService.UnlockHotkeyPressed +=
            OnUnlockHotkeyPressed;

        _hotkeyService.LiveHotkeyPressed +=
            OnLiveHotkeyPressed;

        _hotkeyService.ToggleVisibilityHotkeyPressed +=
            OnToggleVisibilityHotkeyPressed;

        _hotkeyService.CloseAllHotkeyPressed +=
            OnCloseAllHotkeyPressed;

        if (!_hotkeyService.RegisterAll(out var error))
        {
            MessageBox.Show(
                error ?? "Cannot register keyboard shortcuts.",
                "Hotkey registration",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }


    private async void OnHotkeyPressed()
    {
        await StartStaticPinAsync(false);
    }

    private async void OnLiveHotkeyPressed()
    {
        await StartLivePinAsync(false);
    }

    private void OnUnlockHotkeyPressed()
    {
        // Unlock GPU Pins.
        GpuPinWindow.UnlockAll();

        // Unlock WPF Pins.
        var pinWindows =
            Application.Current.Windows
                .OfType<PinWindow>()
                .ToList();

        foreach (var pinWindow in pinWindows)
        {
            if (pinWindow.IsClickThrough)
            {
                pinWindow.SetClickThrough(false);
            }
        }
    }

    private void OnToggleVisibilityHotkeyPressed()
    {
        if (_isExiting)
            return;

        PinVisibilityService.Instance.ToggleAll();
    }

    private void OnCloseAllHotkeyPressed()
    {
        if (_isExiting)
            return;

        CloseAllPins();
    }


    #endregion

    #region Static Pin

    private async void StaticPin_Click(
        object sender,
        RoutedEventArgs e)
    {
        await StartStaticPinAsync(true);
    }

    private async Task StartStaticPinAsync(
        bool restoreMainWindow)
    {
        if (_isCapturing || _isExiting)
            return;

        _isCapturing = true;

        bool wasVisible = IsVisible;

        try
        {
            if (wasVisible)
                Hide();

            await Task.Delay(200);

            if (_isExiting)
                return;

            var selectionWindow = new SelectionWindow();

            if (selectionWindow.ShowDialog() == true)
            {
                var region =
                    selectionWindow.SelectedRegion;

                await Task.Delay(150);

                if (_isExiting)
                    return;

                var image =
                    CaptureService.CaptureRegion(region);

                var pinWindow =
                    new PinWindow(image, region);

                pinWindow.Show();
            }
        }
        catch (Exception ex)
        {
            if (!_isExiting)
                MessageBox.Show(ex.Message);
        }
        finally
        {
            _isCapturing = false;

            if (!_isExiting &&
                restoreMainWindow &&
                wasVisible)
            {
                Show();
            }
        }
    }

    #endregion

    #region Live Pin

    private async void LivePin_Click(
        object sender,
        RoutedEventArgs e)
    {
        await StartLivePinAsync(true);
    }

    private async Task StartLivePinAsync(
    bool restoreMainWindow)
    {
        if (_isCapturing || _isExiting)
            return;

        _isCapturing = true;

        bool wasVisible = IsVisible;

        try
        {
            if (IsVisible)
                Hide();

            await Task.Delay(150);

            if (_isExiting)
                return;

            var pickerWindow =
                new SourcePickerWindow();

            if (pickerWindow.ShowDialog() != true)
                return;

            var selectedSource =
                pickerWindow.SelectedSource;

            if (selectedSource == null || _isExiting)
                return;

            var previewWindow =
                new LivePreviewWindow(selectedSource);

            previewWindow.ShowDialog();
        }
        catch (Exception ex)
        {
            if (!_isExiting)
            {
                MessageBox.Show(
                    ex.ToString(),
                    "Live Pin Error");
            }
        }
        finally
        {
            _isCapturing = false;

            if (!_isExiting &&
                restoreMainWindow &&
                wasVisible)
            {
                Show();
            }
        }
    }

    #endregion

    #region Window Lifecycle

    private void MainWindow_Closing(
        object? sender,
        CancelEventArgs e)
    {
        if (!_isExiting)
        {
            e.Cancel = true;

            Hide();
        }
    }


    private void MainWindow_Closed(
        object? sender,
        EventArgs e)
    {
        if (_hotkeyService != null)
        {
            _hotkeyService.HotkeyPressed -=
                OnHotkeyPressed;

            _hotkeyService.UnlockHotkeyPressed -=
                OnUnlockHotkeyPressed;

            _hotkeyService.LiveHotkeyPressed -=
                OnLiveHotkeyPressed;

            _hotkeyService.ToggleVisibilityHotkeyPressed -=
                OnToggleVisibilityHotkeyPressed;

            _hotkeyService.CloseAllHotkeyPressed -=
                OnCloseAllHotkeyPressed;

            _hotkeyService.Dispose();

            _hotkeyService = null;
        }

        _trayService?.Dispose();

        _trayService = null;

        GpuPinWindow.CloseAll();
    }


    #endregion

    private void Settings_Click(
    object sender,
    RoutedEventArgs e)
    {
        OpenSettings();
    }

    private void OpenSettings()
    {
        if (_isExiting || _isCapturing)
            return;

        var existingWindow = Application.Current.Windows
            .OfType<SettingsWindow>()
            .FirstOrDefault();

        if (existingWindow != null)
        {
            existingWindow.Activate();
            return;
        }

        if (_hotkeyService == null)
            return;

        var window =
            new SettingsWindow(_hotkeyService);

        if (IsVisible)
        {
            window.Owner = this;
        }
        else
        {
            window.WindowStartupLocation =
                WindowStartupLocation.CenterScreen;

            window.ShowInTaskbar = true;
        }

        if (!_hotkeyService.SuspendHotkeys(
        out var suspendError))
        {
            System.Windows.MessageBox.Show(
                suspendError ??
                    "Cannot suspend keyboard shortcuts.",
                "Hotkey error",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            return;
        }

        try
        {
            window.ShowDialog();
        }
        finally
        {
            if (!_hotkeyService.ResumeHotkeys(
                    out var resumeError))
            {
                System.Windows.MessageBox.Show(
                    resumeError ??
                        "Cannot restore keyboard shortcuts.",
                    "Hotkey error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }
    }

    private void MainWindow_Loaded(
    object sender,
    RoutedEventArgs e)
    {
        Loaded -= MainWindow_Loaded;

        StartBrowserCaptureServerAsync();

        if (App.IsStartupLaunch || SettingsService.Instance.Current.StartMinimized)
        {
            Hide();
        }
    }
    private async Task StartBrowserCaptureServerAsync()
    {
        if (_browserCaptureServer != null)
            return;

        var server = new BrowserCaptureServer(
            "kldhkenephjnbgkajcankjokjdmobmec"
        );

        try
        {
#if DEBUG
            BrowserGpuDiagnostics.Run();
#endif

            await server.StartAsync();

            _browserCaptureServer = server;

#if DEBUG
            System.Diagnostics.Debug.WriteLine(
                $"[BrowserCapture] Pairing token: " +
                server.PairingToken);
#endif
        }
        catch (Exception ex)
        {
            await server.DisposeAsync();

            System.Diagnostics.Debug.WriteLine(ex);

            System.Windows.MessageBox.Show(
                ex.Message,
                "Browser Capture Server");
        }
    }

    private async Task StopBrowserCaptureServerAsync()
    {
        var server = _browserCaptureServer;

        _browserCaptureServer = null;

        if (server != null)
        {
            await server.DisposeAsync();
        }
    }
}
