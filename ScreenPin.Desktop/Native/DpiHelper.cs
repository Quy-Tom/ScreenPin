using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

using Size = System.Windows.Size;

namespace ScreenPin.Native;

public static class DpiHelper
{
    public const double DEFAULT_DPI = 96.0;

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(
        IntPtr hwnd);

    public static double GetWindowDpi(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return DEFAULT_DPI;

        uint dpi = GetDpiForWindow(hwnd);

        return dpi == 0
            ? DEFAULT_DPI
            : dpi;
    }

    public static double GetScale(IntPtr hwnd)
    {
        return GetWindowDpi(hwnd) / DEFAULT_DPI;
    }

    public static DpiScale GetVisualDpi(
        Visual visual)
    {
        ArgumentNullException.ThrowIfNull(visual);

        return VisualTreeHelper.GetDpi(visual);
    }

    public static double DipToPixel(
        double dip,
        double dpi)
    {
        return dip * dpi / DEFAULT_DPI;
    }

    public static double PixelToDip(
        double pixel,
        double dpi)
    {
        return pixel * DEFAULT_DPI / dpi;
    }

    public static Size DipToPixel(
        Size size,
        DpiScale dpi)
    {
        return new Size(
            size.Width * dpi.DpiScaleX,
            size.Height * dpi.DpiScaleY);
    }

    public static Size PixelToDip(
        Size size,
        DpiScale dpi)
    {
        return new Size(
            size.Width / dpi.DpiScaleX,
            size.Height / dpi.DpiScaleY);
    }

    public static Size PixelToDip(
        int width,
        int height,
        IntPtr hwnd)
    {
        double scale = GetScale(hwnd);

        return new Size(
            width / scale,
            height / scale);
    }
}