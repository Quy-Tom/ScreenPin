
using System;
using System.Collections.Generic;
using System.Windows.Input;

namespace ScreenPin.Models;

public readonly record struct HotkeyGesture(
    ModifierKeys Modifiers,
    Key Key)
{
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_WIN = 0x0008;
    private const uint MOD_NOREPEAT = 0x4000;

    public bool IsValid =>
        Modifiers != ModifierKeys.None &&
        KeyInterop.VirtualKeyFromKey(Key) > 0 &&
        Key is not (
            Key.None or
            Key.System or
            Key.LeftCtrl or
            Key.RightCtrl or
            Key.LeftShift or
            Key.RightShift or
            Key.LeftAlt or
            Key.RightAlt or
            Key.LWin or
            Key.RWin or
            Key.Escape or
            Key.F12);

    public uint VirtualKey =>
        (uint)KeyInterop.VirtualKeyFromKey(Key);

    public uint NativeModifiers
    {
        get
        {
            uint result = MOD_NOREPEAT;

            if (Modifiers.HasFlag(ModifierKeys.Control))
                result |= MOD_CONTROL;

            if (Modifiers.HasFlag(ModifierKeys.Shift))
                result |= MOD_SHIFT;

            if (Modifiers.HasFlag(ModifierKeys.Alt))
                result |= MOD_ALT;

            if (Modifiers.HasFlag(ModifierKeys.Windows))
                result |= MOD_WIN;

            return result;
        }
    }

    public override string ToString()
    {
        var parts = new List<string>();

        if (Modifiers.HasFlag(ModifierKeys.Control))
            parts.Add("Ctrl");

        if (Modifiers.HasFlag(ModifierKeys.Shift))
            parts.Add("Shift");

        if (Modifiers.HasFlag(ModifierKeys.Alt))
            parts.Add("Alt");

        if (Modifiers.HasFlag(ModifierKeys.Windows))
            parts.Add("Win");

        parts.Add(Key.ToString());

        return string.Join("+", parts);
    }

    public static bool TryParse(
        string? text,
        out HotkeyGesture gesture)
    {
        gesture = default;

        if (string.IsNullOrWhiteSpace(text))
            return false;

        var parts = text.Split(
            '+',
            StringSplitOptions.TrimEntries);

        if (parts.Length < 2)
            return false;

        ModifierKeys modifiers = ModifierKeys.None;

        for (int i = 0; i < parts.Length - 1; i++)
        {
            ModifierKeys modifier =
                parts[i].ToUpperInvariant() switch
                {
                    "CTRL" or "CONTROL"
                        => ModifierKeys.Control,

                    "SHIFT"
                        => ModifierKeys.Shift,

                    "ALT"
                        => ModifierKeys.Alt,

                    "WIN" or "WINDOWS"
                        => ModifierKeys.Windows,

                    _ => ModifierKeys.None
                };

            if (modifier == ModifierKeys.None ||
                modifiers.HasFlag(modifier))
            {
                return false;
            }

            modifiers |= modifier;
        }

        if (!Enum.TryParse<Key>(
                parts[^1],
                true,
                out var key) ||
            !Enum.IsDefined(key))
        {
            return false;
        }

        gesture = new HotkeyGesture(
            modifiers,
            key);

        return gesture.IsValid;
    }

    public static HotkeyGesture Parse(string text)
    {
        if (!TryParse(text, out var gesture))
        {
            throw new FormatException(
                $"Invalid hotkey: {text}");
        }

        return gesture;
    }
}
