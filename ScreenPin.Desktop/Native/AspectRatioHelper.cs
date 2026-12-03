
using System;
using System.Runtime.InteropServices;

namespace ScreenPin.Native;

public static class AspectRatioHelper
{
    public const int WM_SIZING = 0x0214;

    private const int WMSZ_LEFT = 1;
    private const int WMSZ_RIGHT = 2;
    private const int WMSZ_TOP = 3;
    private const int WMSZ_TOPLEFT = 4;
    private const int WMSZ_TOPRIGHT = 5;
    private const int WMSZ_BOTTOM = 6;
    private const int WMSZ_BOTTOMLEFT = 7;
    private const int WMSZ_BOTTOMRIGHT = 8;

    public static bool Apply(
        IntPtr wParam,
        IntPtr lParam,
        double aspectRatio,
        int minWidth = 80,
        int minHeight = 60)
    {
        if (lParam == IntPtr.Zero ||
            !double.IsFinite(aspectRatio) ||
            aspectRatio <= 0)
        {
            return false;
        }

        var rect = Marshal.PtrToStructure<
            NativeWindowHelper.RECT>(lParam);

        int edge = wParam.ToInt32();

        if (edge < 1 || edge > 8)
            return false;

        int width = Math.Max(1, rect.Width);
        int height = Math.Max(1, rect.Height);

        int requiredWidth = Math.Max(
            minWidth,
            (int)Math.Ceiling(
                minHeight * aspectRatio));

        if (edge == WMSZ_TOP ||
            edge == WMSZ_BOTTOM)
        {
            width = (int)Math.Round(
                height * aspectRatio);
        }

        width = Math.Max(width, requiredWidth);

        height = Math.Max(
            minHeight,
            (int)Math.Round(width / aspectRatio));

        switch (edge)
        {
            case WMSZ_LEFT:
                rect.Left = rect.Right - width;
                rect.Bottom = rect.Top + height;
                break;

            case WMSZ_RIGHT:
                rect.Right = rect.Left + width;
                rect.Bottom = rect.Top + height;
                break;

            case WMSZ_TOP:
                rect.Top = rect.Bottom - height;
                rect.Right = rect.Left + width;
                break;

            case WMSZ_BOTTOM:
                rect.Bottom = rect.Top + height;
                rect.Right = rect.Left + width;
                break;

            case WMSZ_TOPLEFT:
                rect.Left = rect.Right - width;
                rect.Top = rect.Bottom - height;
                break;

            case WMSZ_TOPRIGHT:
                rect.Right = rect.Left + width;
                rect.Top = rect.Bottom - height;
                break;

            case WMSZ_BOTTOMLEFT:
                rect.Left = rect.Right - width;
                rect.Bottom = rect.Top + height;
                break;

            case WMSZ_BOTTOMRIGHT:
                rect.Right = rect.Left + width;
                rect.Bottom = rect.Top + height;
                break;
        }

        Marshal.StructureToPtr(
            rect,
            lParam,
            false);

        return true;
    }
}
