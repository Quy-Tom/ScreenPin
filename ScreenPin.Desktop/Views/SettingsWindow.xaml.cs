using System;
using System.Windows;
using ScreenPin.Models;
using ScreenPin.Services;

using MessageBox = System.Windows.MessageBox;

namespace ScreenPin.Views;

public partial class SettingsWindow : Window
{
    private AppSettings _settings;

    private readonly HotkeyService _hotkeyService;

    public SettingsWindow(HotkeyService hotkeyService)
    {
        ArgumentNullException.ThrowIfNull(hotkeyService);

        _hotkeyService = hotkeyService;

        InitializeComponent();

        _settings = SettingsService.Instance.CreateSnapshot();

        _settings.StartWithWindows = StartupService.Instance.IsEnabled();

        RendererModeComboBox.ItemsSource =
            Enum.GetValues<RendererMode>();

        LoadSettings();
    }

    private void LoadSettings()
    {
        RendererModeComboBox.SelectedItem =
            _settings.RendererMode;

        FpsSlider.Value =
            _settings.TargetFps;

        StartWithWindowsCheckBox.IsChecked =
            _settings.StartWithWindows;

        StartMinimizedCheckBox.IsChecked =
            _settings.StartMinimized;

        StaticHotkeyInput.Hotkey =
            _settings.StaticPinHotkey;

        LiveHotkeyInput.Hotkey =
            _settings.LivePinHotkey;

        UnlockHotkeyInput.Hotkey =
            _settings.UnlockHotkey;

        VisibilityHotkeyInput.Hotkey =
            _settings.ToggleVisibilityHotkey;

        CloseAllHotkeyInput.Hotkey =
            _settings.CloseAllHotkey;
    }

    private void ReadSettings()
    {
        if (RendererModeComboBox.SelectedItem
            is RendererMode rendererMode)
        {
            _settings.RendererMode = rendererMode;
        }

        _settings.TargetFps =
            (int)FpsSlider.Value;

        _settings.StartWithWindows =
            StartWithWindowsCheckBox.IsChecked == true;

        _settings.StartMinimized =
            StartMinimizedCheckBox.IsChecked == true;

        _settings.StaticPinHotkey =
            StaticHotkeyInput.Hotkey;

        _settings.LivePinHotkey =
            LiveHotkeyInput.Hotkey;

        _settings.UnlockHotkey =
            UnlockHotkeyInput.Hotkey;

        _settings.ToggleVisibilityHotkey =
            VisibilityHotkeyInput.Hotkey;

        _settings.CloseAllHotkey =
            CloseAllHotkeyInput.Hotkey;
    }

    private static string FormatHotkey(
        string hotkey)
    {
        return hotkey.Replace("+", " + ");
    }



    private void Save_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            var previousSettings =
                SettingsService.Instance.CreateSnapshot();

            bool previousStartup =
                StartupService.Instance.IsEnabled();

            ReadSettings();

            // 1. Validate hotkeys
            if (!HotkeyService.ValidateSettings(
                    _settings,
                    out var validationError))
            {
                System.Windows.MessageBox.Show(
                    this,
                    validationError ?? "Invalid settings.",
                    "Invalid settings",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            // 2. Register new hotkeys
            if (!_hotkeyService.ApplySettings(
                    _settings,
                    out var hotkeyError))
            {
                if (!_hotkeyService.SuspendHotkeys(
                        out var suspendError))
                {
                    hotkeyError += Environment.NewLine
                        + suspendError;
                }

                System.Windows.MessageBox.Show(
                    this,
                    hotkeyError ?? "Hotkey conflict.",
                    "Hotkey conflict",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            bool startupChanged =
                previousStartup != _settings.StartWithWindows;

            try
            {
                // 3. Update startup registry
                if (startupChanged)
                {
                    StartupService.Instance.SetEnabled(
                        _settings.StartWithWindows);
                }

                // 4. Save settings
                SettingsService.Instance.Update(_settings);
            }
            catch (Exception saveError)
            {
                string message = saveError.Message;

                // Rollback startup registry
                if (startupChanged)
                {
                    try
                    {
                        StartupService.Instance.SetEnabled(
                            previousStartup);
                    }
                    catch (Exception rollbackError)
                    {
                        message += Environment.NewLine
                            + "Startup rollback failed: "
                            + rollbackError.Message;
                    }
                }

                // Rollback hotkeys
                if (!_hotkeyService.ApplySettings(
                        previousSettings,
                        out var hotkeyRollbackError))
                {
                    message += Environment.NewLine
                        + "Hotkey rollback failed: "
                        + hotkeyRollbackError;
                }

                // Keep hotkeys suspended while editing
                if (!_hotkeyService.SuspendHotkeys(
                        out var suspendError))
                {
                    message += Environment.NewLine
                        + "Cannot suspend hotkeys: "
                        + suspendError;
                }

                System.Windows.MessageBox.Show(
                    this,
                    message,
                    "Cannot save settings",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);

                return;
            }

            // 5. Apply FPS
            try
            {
                CaptureSessionManager.Instance
                    .SetTargetFps(_settings.TargetFps);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(
                    this,
                    "Settings saved, but FPS could not "
                    + "be applied to active sessions."
                    + Environment.NewLine
                    + ex.Message,
                    "Settings warning",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }

            // 6. Close settings
            DialogResult = true;
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                this,
                ex.Message,
                "Settings error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void ResetDefaults_Click(
        object sender,
        RoutedEventArgs e)
    {
        var defaults = new AppSettings();

        // Performance
        _settings.RendererMode =
            defaults.RendererMode;

        _settings.TargetFps =
            defaults.TargetFps;

        // Application
        _settings.StartMinimized =
            defaults.StartMinimized;
        _settings.StartWithWindows =
            defaults.StartWithWindows;

        // Keyboard shortcuts
        _settings.StaticPinHotkey =
            defaults.StaticPinHotkey;

        _settings.LivePinHotkey =
            defaults.LivePinHotkey;

        _settings.UnlockHotkey =
            defaults.UnlockHotkey;

        _settings.ToggleVisibilityHotkey =
            defaults.ToggleVisibilityHotkey;

        _settings.CloseAllHotkey =
            defaults.CloseAllHotkey;

        LoadSettings();
    }

}