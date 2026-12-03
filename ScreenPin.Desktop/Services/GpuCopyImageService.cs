using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using Vortice.Direct3D11;
using Vortice.DXGI;

using D3DBox = Vortice.Mathematics.Box;

namespace ScreenPin.Services;

public static class GpuImageCopyService
{
    public static unsafe BitmapSource CopyRegion(
        ID3D11Texture2D source,
        Int32Rect region)
    {
        ArgumentNullException.ThrowIfNull(source);

        var description = source.Description;

        if (description.Format !=
            Format.B8G8R8A8_UNorm)
        {
            throw new NotSupportedException(
                "Unsupported texture format.");
        }

        if (region.X < 0 ||
            region.Y < 0 ||
            region.Width <= 0 ||
            region.Height <= 0 ||
            (long)region.X + region.Width >
                description.Width ||
            (long)region.Y + region.Height >
                description.Height)
        {
            throw new ArgumentOutOfRangeException(
                nameof(region));
        }

        using var device = source.Device;

        using var context = device.ImmediateContext;

        var stagingDescription =
            new Texture2DDescription
            {
                Width = (uint)region.Width,

                Height = (uint)region.Height,

                MipLevels = 1,

                ArraySize = 1,

                Format = Format.B8G8R8A8_UNorm,

                SampleDescription =
                    new SampleDescription(1, 0),

                Usage = ResourceUsage.Staging,

                BindFlags = BindFlags.None,

                CPUAccessFlags = CpuAccessFlags.Read,

                MiscFlags = ResourceOptionFlags.None
            };

        using var stagingTexture =
            device.CreateTexture2D(
                stagingDescription);

        var sourceBox = new D3DBox(
            region.X,
            region.Y,
            0,
            region.X + region.Width,
            region.Y + region.Height,
            1);

        context.CopySubresourceRegion(
            stagingTexture,
            0,
            0,
            0,
            0,
            source,
            0,
            sourceBox);

        int stride = checked(region.Width * 4);

        int bufferSize = checked(
            stride * region.Height);

        byte[] pixels = new byte[bufferSize];

        var mapped = context.Map(
            stagingTexture,
            0,
            MapMode.Read,
            Vortice.Direct3D11.MapFlags.None);

        try
        {
            byte* sourcePointer =
                (byte*)mapped.DataPointer;

            fixed (byte* destination = pixels)
            {
                for (int y = 0;
                     y < region.Height;
                     y++)
                {
                    System.Buffer.MemoryCopy(
                        sourcePointer +
                            (long)y * mapped.RowPitch,

                        destination +
                            (long)y * stride,

                        stride,

                        stride);
                }
            }
        }
        finally
        {
            context.Unmap(
                stagingTexture,
                0);
        }

        var bitmap = BitmapSource.Create(
            region.Width,
            region.Height,
            96,
            96,
            PixelFormats.Bgr32,
            null,
            pixels,
            stride);

        bitmap.Freeze();

        System.Diagnostics.Debug.WriteLine(
            $"[GPU Copy] Copied region: " +
            $"{region.Width}x{region.Height}");

        return bitmap;
    }
}