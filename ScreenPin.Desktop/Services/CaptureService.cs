using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace ScreenPin.Services;

public class CaptureService
{
    public static BitmapSource CaptureRegion(Int32Rect region)
    {
        using var bitmap = new Bitmap(
            region.Width,
            region.Height,
            PixelFormat.Format32bppArgb);

        using var graphics = Graphics.FromImage(bitmap);

        graphics.CopyFromScreen(
            region.X,
            region.Y,
            0,
            0,
            new System.Drawing.Size(
                region.Width,
                region.Height));

        using var stream = new MemoryStream();

        bitmap.Save(stream, ImageFormat.Png);
        stream.Position = 0;

        var image = new BitmapImage();

        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();

        return image;
    }
}