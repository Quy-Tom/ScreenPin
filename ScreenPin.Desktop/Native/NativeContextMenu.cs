using System;
using System.Runtime.InteropServices;

namespace ScreenPin.Native;

public static class NativeContextMenu
{
    private const uint MF_STRING = 0x0000;

    private const uint MF_CHECKED = 0x0008;

    private const uint MF_SEPARATOR = 0x0800;

    private const uint TPM_RETURNCMD = 0x0100;

    private const uint TPM_NONOTIFY = 0x0080;

    private const uint TPM_RIGHTBUTTON = 0x0002;

    public const uint CMD_TOPMOST = 1001;

    public const uint CMD_RESET_SIZE = 1002;

    public const uint CMD_CLOSE = 1003;

    public const uint CMD_CLICK_THROUGH = 1004;

    public const uint CMD_OPACITY_100 = 1100;

    public const uint CMD_OPACITY_80 = 1101;

    public const uint CMD_OPACITY_60 = 1102;

    public const uint CMD_OPACITY_40 = 1103;

    public const uint CMD_OPACITY_20 = 1104;

    private const uint MF_POPUP = 0x00000010;

    public const uint CMD_COPY_IMAGE = 1005;

    public const uint CMD_LOCK_ASPECT_RATIO = 1007;

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport(
        "user32.dll",
        CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AppendMenu(
        IntPtr menu,
        uint flags,
        UIntPtr itemId,
        string? text);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenu(
        IntPtr menu,
        uint flags,
        int x,
        int y,
        int reserved,
        IntPtr hwnd,
        IntPtr rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyMenu(
        IntPtr menu);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(
        IntPtr hwnd);

    public static uint Show(
    IntPtr hwnd,
    bool isTopmost,
    bool isClickThrough,
    float opacity,
    bool isAspectRatioLocked = true)
    {
        IntPtr menu = CreatePopupMenu();

        if (menu == IntPtr.Zero)
            return 0;

        IntPtr opacityMenu = IntPtr.Zero;

        bool submenuAttached = false;

        try
        {
            AppendMenu(
                menu,
                MF_STRING |
                (isTopmost ? MF_CHECKED : 0),
                new UIntPtr(CMD_TOPMOST),
                "Always on top");

            AppendMenu(
                menu,
                MF_STRING |
                (isClickThrough ? MF_CHECKED : 0),
                new UIntPtr(CMD_CLICK_THROUGH),
                "Click-through");

            AppendMenu(
                menu,
                MF_STRING |
                (isAspectRatioLocked ? MF_CHECKED : 0u),
                new UIntPtr(CMD_LOCK_ASPECT_RATIO),
                "Lock aspect ratio");

            AppendMenu(
                menu,
                MF_SEPARATOR,
                UIntPtr.Zero,
                null);

            opacityMenu = CreatePopupMenu();

            if (opacityMenu == IntPtr.Zero)
            {
                throw new InvalidOperationException(
                    "Cannot create opacity menu.");
            }

            AppendOpacityItem(
                opacityMenu,
                CMD_OPACITY_100,
                1.0f,
                opacity);

            AppendOpacityItem(
                opacityMenu,
                CMD_OPACITY_80,
                0.8f,
                opacity);

            AppendOpacityItem(
                opacityMenu,
                CMD_OPACITY_60,
                0.6f,
                opacity);

            AppendOpacityItem(
                opacityMenu,
                CMD_OPACITY_40,
                0.4f,
                opacity);

            AppendOpacityItem(
                opacityMenu,
                CMD_OPACITY_20,
                0.2f,
                opacity);

            submenuAttached = AppendMenu(
                menu,
                MF_POPUP,
                unchecked((UIntPtr)(nuint)opacityMenu),
                $"Opacity ({opacity:P0})");

            if (!submenuAttached)
            {
                throw new InvalidOperationException(
                    "Cannot attach opacity menu.");
            }

            AppendMenu(
                menu,
                MF_STRING,
                new UIntPtr(CMD_COPY_IMAGE),
                "Copy image");

            AppendMenu(
                menu,
                MF_STRING,
                new UIntPtr(CMD_RESET_SIZE),
                "Reset size");

            AppendMenu(
                menu,
                MF_SEPARATOR,
                UIntPtr.Zero,
                null);

            AppendMenu(
                menu,
                MF_STRING,
                new UIntPtr(CMD_CLOSE),
                "Close");

            if (!NativeWindowHelper.GetCursorPos(
                    out var point))
            {
                return 0;
            }

            SetForegroundWindow(hwnd);

            return TrackPopupMenu(
                menu,
                TPM_RETURNCMD |
                TPM_NONOTIFY |
                TPM_RIGHTBUTTON,
                point.X,
                point.Y,
                0,
                hwnd,
                IntPtr.Zero);
        }
        finally
        {
            if (!submenuAttached &&
                opacityMenu != IntPtr.Zero)
            {
                DestroyMenu(opacityMenu);
            }

            DestroyMenu(menu);
        }
    }
    private static void AppendOpacityItem(
    IntPtr menu,
    uint command,
    float value,
    float currentOpacity)
    {
        bool isChecked =
            Math.Abs(value - currentOpacity)
            < 0.001f;

        AppendMenu(
            menu,
            MF_STRING |
            (isChecked ? MF_CHECKED : 0),
            new UIntPtr(command),
            $"{value:P0}");
    }
}