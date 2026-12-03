
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

using ScreenPin.Models;

namespace ScreenPin.Services;

public sealed class HotkeyService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;

    private readonly IntPtr _handle;

    private readonly HwndSource _source;

    public bool IsSuspended { get; private set; }

    private readonly Dictionary<HotkeyAction, HotkeyGesture>
        _registeredHotkeys = new();

    private bool _disposed;

    public int RegisteredCount =>
        _registeredHotkeys.Count;

    public event Action? HotkeyPressed;

    public event Action? UnlockHotkeyPressed;

    public event Action? LiveHotkeyPressed;

    public event Action? ToggleVisibilityHotkeyPressed;

    public event Action? CloseAllHotkeyPressed;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(
        IntPtr hWnd,
        int id,
        uint fsModifiers,
        uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(
        IntPtr hWnd,
        int id);

    public HotkeyService(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);

        window.Dispatcher.VerifyAccess();

        _handle = new WindowInteropHelper(window)
            .EnsureHandle();

        _source = HwndSource.FromHwnd(_handle)
            ?? throw new InvalidOperationException(
                "Cannot get window source.");

        _source.AddHook(WndProc);
    }

    #region Configuration

    private static Dictionary<HotkeyAction, string>
        GetConfiguredHotkeys(AppSettings settings)
    {
        return new()
        {
            [HotkeyAction.StaticPin] =
                settings.StaticPinHotkey,

            [HotkeyAction.LivePin] =
                settings.LivePinHotkey,

            [HotkeyAction.UnlockAllPins] =
                settings.UnlockHotkey,

            [HotkeyAction.ToggleVisibility] =
                settings.ToggleVisibilityHotkey,

            [HotkeyAction.CloseAllPins] =
                settings.CloseAllHotkey
        };
    }

    private static bool TryBuildHotkeys(
        AppSettings settings,
        out Dictionary<HotkeyAction, HotkeyGesture> hotkeys,
        out string? error)
    {
        hotkeys = new();

        error = null;

        var usedGestures =
            new Dictionary<(uint Modifiers, uint Key),
                HotkeyAction>();

        foreach (var pair in GetConfiguredHotkeys(settings))
        {
            if (!HotkeyGesture.TryParse(
                    pair.Value,
                    out var gesture))
            {
                error =
                    $"Invalid shortcut for " +
                    $"{GetActionName(pair.Key)}: " +
                    $"{pair.Value}";

                return false;
            }

            var nativeGesture = (
                gesture.NativeModifiers,
                gesture.VirtualKey);

            if (usedGestures.TryGetValue(
                    nativeGesture,
                    out var existingAction))
            {
                error =
                    $"Shortcut {gesture} is assigned to " +
                    $"both {GetActionName(existingAction)} " +
                    $"and {GetActionName(pair.Key)}.";

                return false;
            }

            usedGestures.Add(
                nativeGesture,
                pair.Key);

            hotkeys.Add(
                pair.Key,
                gesture);
        }

        return true;
    }

    public static bool ValidateSettings(
        AppSettings settings,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return TryBuildHotkeys(
            settings,
            out _,
            out error);
    }

    public static string GetActionName(
        HotkeyAction action)
    {
        return action switch
        {
            HotkeyAction.StaticPin =>
                "Static Pin",

            HotkeyAction.LivePin =>
                "Live Pin",

            HotkeyAction.UnlockAllPins =>
                "Unlock All Pins",

            HotkeyAction.ToggleVisibility =>
                "Hide / Show All Pins",

            HotkeyAction.CloseAllPins =>
                "Close All Pins",

            _ => action.ToString()
        };
    }

    #endregion

    #region Native Registration

    private bool RegisterInternal(
        HotkeyAction action,
        HotkeyGesture gesture,
        out string? error)
    {
        error = null;

        if (_registeredHotkeys.TryGetValue(
                action,
                out var existing))
        {
            if (existing == gesture)
                return true;

            error =
                $"{GetActionName(action)} " +
                "is already registered.";

            return false;
        }

        bool success = RegisterHotKey(
            _handle,
            (int)action,
            gesture.NativeModifiers,
            gesture.VirtualKey);

        if (!success)
        {
            int errorCode =
                Marshal.GetLastWin32Error();

            AppLogger.Error("HotkeyService.RegisterInternal",
                new Win32Exception(errorCode));

            error =
                $"Cannot register {gesture} for " +
                $"{GetActionName(action)}. " +
                new Win32Exception(errorCode).Message;

            return false;
        }

        _registeredHotkeys.Add(
            action,
            gesture);

        System.Diagnostics.Debug.WriteLine(
            $"[Hotkey] Registered: " +
            $"{GetActionName(action)} = {gesture}");

        return true;
    }

    private bool UnregisterInternal(
        HotkeyAction action,
        out string? error)
    {
        error = null;

        if (!_registeredHotkeys.ContainsKey(action))
            return true;

        if (!UnregisterHotKey(
                _handle,
                (int)action))
        {
            int errorCode =
                Marshal.GetLastWin32Error();

            AppLogger.Error("HotkeyService.UnregisterInternal",
                new Win32Exception(errorCode));

            error =
                $"Cannot unregister " +
                $"{GetActionName(action)}. " +
                new Win32Exception(errorCode).Message;

            return false;
        }

        _registeredHotkeys.Remove(action);

        System.Diagnostics.Debug.WriteLine(
            $"[Hotkey] Unregistered: " +
            $"{GetActionName(action)}");

        return true;
    }

    private bool UnregisterAllInternal(
        out string? error)
    {
        var errors = new List<string>();

        foreach (var action in
                 _registeredHotkeys.Keys.ToArray())
        {
            if (!UnregisterInternal(
                    action,
                    out var unregisterError))
            {
                errors.Add(
                    unregisterError ??
                    "Unknown unregister error.");
            }
        }

        error = errors.Count > 0
            ? string.Join(Environment.NewLine, errors)
            : null;

        return errors.Count == 0;
    }

    #endregion

    #region Apply Settings

    public bool ApplySettings(
        AppSettings settings,
        out string? error)
    {
        _source.Dispatcher.VerifyAccess();

        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        ArgumentNullException.ThrowIfNull(settings);

        if (!TryBuildHotkeys(
                settings,
                out var newHotkeys,
                out error))
        {
            return false;
        }

        // Không đăng ký lại nếu cấu hình không đổi.
        bool unchanged =
            _registeredHotkeys.Count == newHotkeys.Count &&
            newHotkeys.All(pair =>
                _registeredHotkeys.TryGetValue(
                    pair.Key,
                    out var current) &&
                current == pair.Value);

        if (unchanged)
            return true;

        // Backup cấu hình đang hoạt động.
        var previousHotkeys =
            new Dictionary<HotkeyAction, HotkeyGesture>(
                _registeredHotkeys);

        // Chỉ gỡ những hotkey bị thay đổi.
        foreach (var pair in previousHotkeys)
        {
            if (newHotkeys.TryGetValue(
                    pair.Key,
                    out var newGesture) &&
                newGesture == pair.Value)
            {
                continue;
            }

            if (!UnregisterInternal(
                    pair.Key,
                    out error))
            {
                Rollback(
                    previousHotkeys,
                    ref error);

                return false;
            }
        }

        // Đăng ký cấu hình mới.
        foreach (var pair in newHotkeys)
        {
            if (!RegisterInternal(
                    pair.Key,
                    pair.Value,
                    out error))
            {
                Rollback(
                    previousHotkeys,
                    ref error);

                return false;
            }
        }

        System.Diagnostics.Debug.WriteLine(
            $"[Hotkey] Settings applied. " +
            $"Registered: {RegisteredCount}");

        error = null;

        return true;
    }

    private void Rollback(
        Dictionary<HotkeyAction, HotkeyGesture>
            previousHotkeys,
        ref string? error)
    {
        var rollbackErrors = new List<string>();

        // Gỡ các hotkey mới hoặc đã thay đổi.
        foreach (var pair in
                 _registeredHotkeys.ToArray())
        {
            if (previousHotkeys.TryGetValue(
                    pair.Key,
                    out var previousGesture) &&
                previousGesture == pair.Value)
            {
                continue;
            }

            if (!UnregisterInternal(
                    pair.Key,
                    out var unregisterError))
            {
                rollbackErrors.Add(
                    unregisterError ??
                    "Rollback unregister failed.");
            }
        }

        // Khôi phục cấu hình trước đó.
        foreach (var pair in previousHotkeys)
        {
            if (!RegisterInternal(
                    pair.Key,
                    pair.Value,
                    out var registerError))
            {
                rollbackErrors.Add(
                    registerError ??
                    "Rollback register failed.");
            }
        }

        if (rollbackErrors.Count > 0)
        {
            AppLogger.Error("HotkeyService.Rollback",
                new InvalidOperationException("Hotkey rollback was incomplete."));
            error += Environment.NewLine +
                "Hotkey rollback was incomplete:" +
                Environment.NewLine +
                string.Join(
                    Environment.NewLine,
                    rollbackErrors);

            System.Diagnostics.Debug.WriteLine(
                $"[Hotkey] Rollback incomplete: {error}");
        }
        else
        {
            System.Diagnostics.Debug.WriteLine(
                "[Hotkey] Previous shortcuts restored.");
        }
    }

    public bool RegisterAll(out string? error)
    {
        return ApplySettings(
            SettingsService.Instance.Current,
            out error);
    }

    #endregion

    #region Backward Compatibility

    private bool RegisterConfiguredHotkey(
        HotkeyAction action)
    {
        _source.Dispatcher.VerifyAccess();

        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        var settings =
            SettingsService.Instance.Current;

        var configuredHotkeys =
            GetConfiguredHotkeys(settings);

        if (!HotkeyGesture.TryParse(
                configuredHotkeys[action],
                out var gesture))
        {
            return false;
        }

        bool success = RegisterInternal(
            action,
            gesture,
            out var error);

        if (!success)
        {
            System.Diagnostics.Debug.WriteLine(
                $"[Hotkey] {error}");
        }

        return success;
    }

    public bool Register()
    {
        return RegisterConfiguredHotkey(
            HotkeyAction.StaticPin);
    }

    public bool RegisterUnlockHotkey()
    {
        return RegisterConfiguredHotkey(
            HotkeyAction.UnlockAllPins);
    }

    public bool RegisterLiveHotkey()
    {
        return RegisterConfiguredHotkey(
            HotkeyAction.LivePin);
    }

    public bool RegisterToggleVisibilityHotkey()
    {
        return RegisterConfiguredHotkey(
            HotkeyAction.ToggleVisibility);
    }

    public bool RegisterCloseAllHotkey()
    {
        return RegisterConfiguredHotkey(
            HotkeyAction.CloseAllPins);
    }

    #endregion

    #region Window Message

    private IntPtr WndProc(
        IntPtr hwnd,
        int msg,
        IntPtr wParam,
        IntPtr lParam,
        ref bool handled)
    {
        if (_disposed || msg != WM_HOTKEY)
            return IntPtr.Zero;

        if (IsSuspended)
        {
            handled = true;

            return IntPtr.Zero;
        }

        var action =
            (HotkeyAction)wParam.ToInt32();

        if (!_registeredHotkeys.TryGetValue(
                action,
                out var gesture))
        {
            return IntPtr.Zero;
        }

        // Bỏ qua message cũ còn trong hàng đợi
        // sau khi thay đổi cấu hình hotkey.
        long data = lParam.ToInt64();

        uint modifiers =
            (uint)(data & 0x000F);

        uint virtualKey =
            (uint)((data >> 16) & 0xFFFF);

        if (modifiers !=
                (gesture.NativeModifiers & 0x000F) ||
            virtualKey != gesture.VirtualKey)
        {
            handled = true;

            return IntPtr.Zero;
        }

        handled = true;

        switch (action)
        {
            case HotkeyAction.StaticPin:

                HotkeyPressed?.Invoke();

                break;

            case HotkeyAction.UnlockAllPins:

                UnlockHotkeyPressed?.Invoke();

                break;

            case HotkeyAction.LivePin:

                LiveHotkeyPressed?.Invoke();

                break;

            case HotkeyAction.ToggleVisibility:

                ToggleVisibilityHotkeyPressed?.Invoke();

                break;

            case HotkeyAction.CloseAllPins:

                CloseAllHotkeyPressed?.Invoke();

                break;
        }

        return IntPtr.Zero;
    }

    #endregion

    #region Suspend / Resume

    public bool SuspendHotkeys(out string? error)
    {
        _source.Dispatcher.VerifyAccess();

        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        error = null;

        if (IsSuspended && _registeredHotkeys.Count == 0)
        {
            return true;
        }

        var previousHotkeys =
            new Dictionary<HotkeyAction, HotkeyGesture>(
                _registeredHotkeys);

        if (!UnregisterAllInternal(out error))
        {
            Rollback(previousHotkeys, ref error);

            return false;
        }

        IsSuspended = true;

        System.Diagnostics.Debug.WriteLine(
            "[Hotkey] Suspended.");

        return true;
    }

    public bool ResumeHotkeys(out string? error)
    {
        _source.Dispatcher.VerifyAccess();

        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        if (!RegisterAll(out error))
            return false;

        IsSuspended = false;

        System.Diagnostics.Debug.WriteLine(
            "[Hotkey] Resumed.");

        return true;
    }

    #endregion

    #region Resource Management

    public void Dispose()
    {
        _source.Dispatcher.VerifyAccess();

        if (_disposed)
            return;

        _disposed = true;

        if (!UnregisterAllInternal(out var error))
        {
            AppLogger.Error("HotkeyService.Dispose",
                new InvalidOperationException("Hotkey cleanup was incomplete."));
            System.Diagnostics.Debug.WriteLine(
                $"[Hotkey] Cleanup error: {error}");
        }

        _registeredHotkeys.Clear();

        if (!_source.IsDisposed)
        {
            _source.RemoveHook(WndProc);
        }

        System.Diagnostics.Debug.WriteLine(
            "[Hotkey] Disposed.");
    }

    #endregion
}
