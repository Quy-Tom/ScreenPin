
using System.Windows;
using System.Windows.Input;

using ScreenPin.Models;

using TextBox = System.Windows.Controls.TextBox;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace ScreenPin.Controls;

public sealed class HotkeyInput : TextBox
{
    public static readonly DependencyProperty HotkeyProperty =
        DependencyProperty.Register(
            nameof(Hotkey),
            typeof(string),
            typeof(HotkeyInput),
            new FrameworkPropertyMetadata(
                string.Empty,
                FrameworkPropertyMetadataOptions
                    .BindsTwoWayByDefault,
                OnHotkeyChanged));

    public string Hotkey
    {
        get => (string)GetValue(HotkeyProperty);

        set => SetValue(HotkeyProperty, value);
    }

    public HotkeyInput()
    {
        IsReadOnly = true;

        IsReadOnlyCaretVisible = false;

        IsUndoEnabled = false;

        Focusable = true;

        AllowDrop = false;

        TextAlignment =
            System.Windows.TextAlignment.Center;

        VerticalContentAlignment =
            System.Windows.VerticalAlignment.Center;

        InputMethod.SetIsInputMethodEnabled(
            this,
            false);

        ToolTip =
            "Click here and press a keyboard shortcut.";
    }

    private static void OnHotkeyChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e)
    {
        if (d is HotkeyInput input)
        {
            input.UpdateDisplay();
        }
    }

    private void UpdateDisplay()
    {
        Text = string.IsNullOrWhiteSpace(Hotkey)
            ? "Not assigned"
            : Hotkey.Replace("+", " + ");
    }

    protected override void OnPreviewKeyDown(
        KeyEventArgs e)
    {
        if (e.Key == Key.Tab)
        {
            base.OnPreviewKeyDown(e);

            return;
        }

        e.Handled = true;

        if (e.IsRepeat)
            return;

        Key key = e.Key == Key.System
            ? e.SystemKey
            : e.Key;

        if (key == Key.Escape)
        {
            MoveFocus(
                new TraversalRequest(
                    FocusNavigationDirection.Next));

            return;
        }

        var gesture = new HotkeyGesture(
            Keyboard.Modifiers,
            key);

        if (!gesture.IsValid)
            return;

        SetCurrentValue(
            HotkeyProperty,
            gesture.ToString());
    }

    protected override void OnGotKeyboardFocus(
        KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);

        SelectAll();
    }
}
