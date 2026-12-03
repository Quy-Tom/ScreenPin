using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;

using Point = System.Windows.Point;

namespace ScreenPin.Native;

public static class CursorHelper
{
    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(
        out POINT point);

    public static Point GetPosition()
    {
        if (!GetCursorPos(out POINT point))
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error());
        }

        return new Point(
            point.X,
            point.Y);
    }
}