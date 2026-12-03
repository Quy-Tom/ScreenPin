using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace ScreenPin.Native;

public static class NativeWindowHelper
{
    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public static readonly IntPtr HWND_NOTOPMOST = new(-2);

    public const int WS_EX_LAYERED = 0x00080000;

    private const int WS_EX_TRANSPARENT = 0x00000020;

    private const int GWL_EXSTYLE = -20;

    private const uint LWA_ALPHA = 0x00000002;

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;

    private const int SW_HIDE = 0;

    private const int SW_SHOWNOACTIVATE = 4;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll",
        EntryPoint = "GetWindowLongW",
        SetLastError = true)]
    private static extern int GetWindowLong(
        IntPtr hwnd,
        int index);

    [DllImport("user32.dll",
        EntryPoint = "SetWindowLongW",
        SetLastError = true)]
    private static extern int SetWindowLong(
        IntPtr hwnd,
        int index,
        int value);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetLayeredWindowAttributes(
        IntPtr hwnd,
        uint colorKey,
        byte alpha,
        uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetWindowRect(
        IntPtr hwnd,
        out RECT rect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetClientRect(
        IntPtr hwnd,
        out RECT rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetCursorPos(
        out POINT point);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr hwnd,
        IntPtr insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(
    IntPtr hwnd,
    int command);

    private static int GetExtendedStyle(IntPtr hwnd)
    {
        int style = GetWindowLong(hwnd, GWL_EXSTYLE);

        int error = Marshal.GetLastPInvokeError();

        if (style == 0 && error != 0)
            throw new Win32Exception(error);

        return style;
    }

    private static void SetExtendedStyle(
        IntPtr hwnd,
        int style)
    {
        int result = SetWindowLong(
            hwnd,
            GWL_EXSTYLE,
            style);

        int error = Marshal.GetLastPInvokeError();

        if (result == 0 && error != 0)
            throw new Win32Exception(error);
    }

    public static void InitializeLayeredWindow(
        IntPtr hwnd)
    {
        int style = GetExtendedStyle(hwnd);

        if ((style & WS_EX_LAYERED) == 0)
        {
            throw new InvalidOperationException(
                "Window must be created with WS_EX_LAYERED.");
        }

        SetOpacity(hwnd, 1.0);
    }

    public static void SetOpacity(
        IntPtr hwnd,
        double opacity)
    {
        opacity = Math.Clamp(opacity, 0.0, 1.0);

        byte alpha = (byte)Math.Round(
            opacity * 255);

        if (!SetLayeredWindowAttributes(
                hwnd,
                0,
                alpha,
                LWA_ALPHA))
        {
            throw new Win32Exception(
                Marshal.GetLastPInvokeError());
        }
    }

    public static void SetClickThrough(
        IntPtr hwnd,
        bool enabled)
    {
        int style = GetExtendedStyle(hwnd);

        if ((style & WS_EX_LAYERED) == 0)
        {
            throw new InvalidOperationException(
                "Click-through requires a layered window.");
        }

        int newStyle = enabled
            ? style | WS_EX_TRANSPARENT
            : style & ~WS_EX_TRANSPARENT;

        if (style == newStyle)
            return;

        SetExtendedStyle(hwnd, newStyle);

        bool success = SetWindowPos(
            hwnd,
            IntPtr.Zero,
            0,
            0,
            0,
            0,
            SWP_NOMOVE |
            SWP_NOSIZE |
            SWP_NOZORDER |
            SWP_NOACTIVATE |
            SWP_FRAMECHANGED);

        if (!success)
        {
            int error = Marshal.GetLastPInvokeError();

            SetExtendedStyle(hwnd, style);

            throw new Win32Exception(error);
        }

        System.Diagnostics.Debug.WriteLine(
            $"[Native Window] Click-through: {enabled}, " +
            $"Style: 0x{GetExtendedStyle(hwnd):X8}");
    }

    public static void SetTopmost(
        IntPtr hwnd,
        bool enabled)
    {
        bool result = SetWindowPos(
            hwnd,
            enabled ? HWND_TOPMOST : HWND_NOTOPMOST,
            0,
            0,
            0,
            0,
            SWP_NOMOVE |
            SWP_NOSIZE |
            SWP_NOACTIVATE);

        if (!result)
        {
            throw new Win32Exception(
                Marshal.GetLastPInvokeError());
        }
    }

    public static void Resize(
        IntPtr hwnd,
        int width,
        int height)
    {
        bool result = SetWindowPos(
            hwnd,
            IntPtr.Zero,
            0,
            0,
            width,
            height,
            SWP_NOMOVE |
            SWP_NOZORDER |
            SWP_NOACTIVATE);

        if (!result)
        {
            throw new Win32Exception(
                Marshal.GetLastPInvokeError());
        }
    }

    public static void SetBounds(
    IntPtr hwnd,
    int x,
    int y,
    int width,
    int height)
    {
        if (hwnd == IntPtr.Zero)
        {
            throw new ArgumentException(
                "Invalid window handle.",
                nameof(hwnd));
        }

        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(width),
                "Window dimensions must be positive.");
        }

        bool result = SetWindowPos(
            hwnd,
            IntPtr.Zero,
            x,
            y,
            width,
            height,
            SWP_NOZORDER |
            SWP_NOACTIVATE);

        if (!result)
        {
            throw new Win32Exception(
                Marshal.GetLastPInvokeError());
        }
    }
    public static void HideWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return;

        ShowWindow(hwnd, SW_HIDE);
    }

    public static void ShowWindowWithoutActivation(
        IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return;

        ShowWindow(hwnd, SW_SHOWNOACTIVATE);
    }
}