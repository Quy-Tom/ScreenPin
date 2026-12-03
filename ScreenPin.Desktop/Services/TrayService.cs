
using System;
using System.Drawing;
using System.ComponentModel;

using Forms = System.Windows.Forms;

namespace ScreenPin.Services;

public sealed class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;

    private readonly Forms.ContextMenuStrip _menu;

    private readonly Forms.ToolStripMenuItem
        _staticPinMenuItem;

    private readonly Forms.ToolStripMenuItem
        _livePinMenuItem;

    private readonly Forms.ToolStripMenuItem
        _togglePinsMenuItem;

    private readonly Forms.ToolStripMenuItem
        _unlockPinsMenuItem;

    private readonly Forms.ToolStripMenuItem
        _closeAllMenuItem;

    private bool _disposed;

    public event Action? OpenRequested;

    public event Action? StaticPinRequested;

    public event Action? LivePinRequested;

    public event Action? UnlockRequested;

    public event Action? TogglePinsRequested;

    public event Action? CloseAllRequested;

    public event Action? SettingsRequested;

    public event Action? ExitRequested;

    private Icon? _customIcon;

    public TrayService()
    {
        _menu = new Forms.ContextMenuStrip
        {
            ShowImageMargin = false,
            ShowCheckMargin = false
        };

        // Open application

        _menu.Items.Add(
            CreateMenuItem(
                "Open ScreenPin",
                () => OpenRequested?.Invoke()));

        _menu.Items.Add(
            new Forms.ToolStripSeparator());

        // Capture actions

        _staticPinMenuItem = CreateMenuItem(
            "Static Pin",
            () => StaticPinRequested?.Invoke());

        _livePinMenuItem = CreateMenuItem(
            "Live Pin",
            () => LivePinRequested?.Invoke());

        _menu.Items.Add(_staticPinMenuItem);

        _menu.Items.Add(_livePinMenuItem);

        _menu.Items.Add(
            new Forms.ToolStripSeparator());

        // Pin management

        _togglePinsMenuItem = CreateMenuItem(
            "Hide All Pins",
            () => TogglePinsRequested?.Invoke());

        _unlockPinsMenuItem = CreateMenuItem(
            "Unlock All Pins",
            () => UnlockRequested?.Invoke());

        _closeAllMenuItem = CreateMenuItem(
            "Close All Pins",
            () => CloseAllRequested?.Invoke());

        _menu.Items.Add(_togglePinsMenuItem);

        _menu.Items.Add(_unlockPinsMenuItem);

        _menu.Items.Add(_closeAllMenuItem);

        _menu.Items.Add(
            new Forms.ToolStripSeparator());

        // Application actions

        _menu.Items.Add(
            CreateMenuItem(
                "Settings",
                () => SettingsRequested?.Invoke()));

        _menu.Items.Add(
            CreateMenuItem(
                "Exit",
                () => ExitRequested?.Invoke()));

        _menu.Opening += Menu_Opening;

        // System tray icon

        _notifyIcon = new Forms.NotifyIcon
        {
            Text = "ScreenPin",

            Icon = LoadApplicationIcon(),

            ContextMenuStrip = _menu,

            Visible = true
        };

        _notifyIcon.DoubleClick +=
            NotifyIcon_DoubleClick;
    }

    #region Menu creation

    private static Forms.ToolStripMenuItem CreateMenuItem(
        string text,
        Action action)
    {
        var item =
            new Forms.ToolStripMenuItem(text);

        item.Click += (_, _) => action();

        return item;
    }

    #endregion

    #region Menu state

    private void Menu_Opening(
        object? sender,
        CancelEventArgs e)
    {
        if (_disposed)
        {
            e.Cancel = true;
            return;
        }

        UpdateHotkeyLabels();

        UpdatePinMenuState();
    }

    private void UpdateHotkeyLabels()
    {
        var settings =
            SettingsService.Instance.Current;

        _staticPinMenuItem.ShortcutKeyDisplayString =
            settings.StaticPinHotkey;

        _livePinMenuItem.ShortcutKeyDisplayString =
            settings.LivePinHotkey;

        _togglePinsMenuItem.ShortcutKeyDisplayString =
            settings.ToggleVisibilityHotkey;

        _unlockPinsMenuItem.ShortcutKeyDisplayString =
            settings.UnlockHotkey;

        _closeAllMenuItem.ShortcutKeyDisplayString =
            settings.CloseAllHotkey;
    }

    private void UpdatePinMenuState()
    {
        var service =
            PinVisibilityService.Instance;

        bool hasPins =
            service.TotalPinCount > 0;

        _togglePinsMenuItem.Text =
            service.AreAllPinsHidden
                ? "Show All Pins"
                : "Hide All Pins";

        _togglePinsMenuItem.Enabled =
            hasPins;

        _unlockPinsMenuItem.Enabled =
            hasPins;

        _closeAllMenuItem.Enabled =
            hasPins;
    }

    #endregion

    #region Notify icon

    private void NotifyIcon_DoubleClick(
        object? sender,
        EventArgs e)
    {
        if (_disposed)
            return;

        OpenRequested?.Invoke();
    }

    #endregion

    #region Dispose

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        _menu.Opening -= Menu_Opening;

        _notifyIcon.DoubleClick -=
            NotifyIcon_DoubleClick;

        _notifyIcon.Visible = false;

        _notifyIcon.ContextMenuStrip = null;

        _notifyIcon.Dispose();

        _customIcon?.Dispose();

        _customIcon = null;

        _menu.Dispose();
    }

    #endregion

    private Icon LoadApplicationIcon()
    {
        try
        {
            var resource =
                System.Windows.Application.GetResourceStream(
                    new Uri(
                        "pack://application:,,,/Assets/ScreenPin.ico"));

            if (resource == null)
                return SystemIcons.Application;

            using var stream = resource.Stream;

            using var icon = new Icon(stream);

            _customIcon = (Icon)icon.Clone();

            return _customIcon;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"[Tray] Failed to load icon: {ex}");

            return SystemIcons.Application;
        }
    }
}
