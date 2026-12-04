using System;
using System.Globalization;
using System.Windows;

namespace ScreenPin.Services;

public readonly record struct BrowserSelection(int Left, int Top, int Right, int Bottom)
{
    public static bool TryParse(string value, out BrowserSelection selection)
    {
        selection = default;
        var parts = value.Split(',');
        if (parts.Length != 4) return false;
        var v = new int[4];
        for (int i = 0; i < 4; i++)
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out v[i]) || v[i] < 0 || v[i] > 10000) return false;
        if (v[0] >= v[2] || v[1] >= v[3]) return false;
        selection = new(v[0], v[1], v[2], v[3]);
        return true;
    }

    public Int32Rect ToPixels(int width, int height)
    {
        if (this == default) return new Int32Rect(0, 0, width, height);
        int x = (int)Math.Floor(Left * width / 10000.0);
        int y = (int)Math.Floor(Top * height / 10000.0);
        int r = Math.Min(width, (int)Math.Ceiling(Right * width / 10000.0));
        int b = Math.Min(height, (int)Math.Ceiling(Bottom * height / 10000.0));
        return new Int32Rect(x, y, r - x, b - y);
    }
}
