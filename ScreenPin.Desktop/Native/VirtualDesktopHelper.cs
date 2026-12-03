using System;
using System.Runtime.InteropServices;
using System.Windows;

namespace ScreenPin.Native;

public static class VirtualDesktopHelper
{
    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_YVIRTUALSCREEN = 77;
    private const int SM_CXVIRTUALSCREEN = 78;
    private const int SM_CYVIRTUALSCREEN = 79;
    private const int SM_CMONITORS = 80;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(
        int nIndex);

    public static int MonitorCount =>
        GetSystemMetrics(SM_CMONITORS);

    public static Int32Rect GetBounds()
    {
        int x = GetSystemMetrics(
            SM_XVIRTUALSCREEN);

        int y = GetSystemMetrics(
            SM_YVIRTUALSCREEN);

        int width = GetSystemMetrics(
            SM_CXVIRTUALSCREEN);

        int height = GetSystemMetrics(
            SM_CYVIRTUALSCREEN);

        return new Int32Rect(
            x,
            y,
            width,
            height);
    }

    public static Int32Rect ClampRegion(
        Int32Rect region)
    {
        Int32Rect bounds = GetBounds();

        int left = Math.Max(
            region.X,
            bounds.X);

        int top = Math.Max(
            region.Y,
            bounds.Y);

        int right = Math.Min(
            region.X + region.Width,
            bounds.X + bounds.Width);

        int bottom = Math.Min(
            region.Y + region.Height,
            bounds.Y + bounds.Height);

        if (right <= left || bottom <= top)
            return Int32Rect.Empty;

        return new Int32Rect(
            left,
            top,
            right - left,
            bottom - top);
    }
}