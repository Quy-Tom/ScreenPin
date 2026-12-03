using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ScreenPin.Native;

public static class WindowHelper
{
    private const int GWL_EXSTYLE = -20;

    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_LAYERED = 0x00080000;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(
        IntPtr hWnd,
        int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(
        IntPtr hWnd,
        int nIndex,
        int dwNewLong);

    public static void SetClickThrough(
        Window window,
        bool enabled)
    {
        var handle = new WindowInteropHelper(window).Handle;

        if (handle == IntPtr.Zero)
            throw new InvalidOperationException(
                "Window handle is not initialized.");

        int style = GetWindowLong(handle, GWL_EXSTYLE);

        if (enabled)
        {
            style |= WS_EX_LAYERED | WS_EX_TRANSPARENT;
        }
        else
        {
            style &= ~WS_EX_TRANSPARENT;
        }

        Marshal.SetLastPInvokeError(0);

        int result = SetWindowLong(
            handle,
            GWL_EXSTYLE,
            style);

        int error = Marshal.GetLastPInvokeError();

        if (result == 0 && error != 0)
            throw new Win32Exception(error);
    }
}