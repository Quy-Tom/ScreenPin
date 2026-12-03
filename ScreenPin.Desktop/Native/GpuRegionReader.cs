using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using Vortice.Direct3D11;
using Vortice.DXGI;

using D3DBox = Vortice.Mathematics.Box;

namespace ScreenPin.Native;

public sealed class GpuRegionReader : IDisposable
{
    private const int BUFFER_COUNT = 2;

    private const int DXGI_ERROR_WAS_STILL_DRAWING =
        unchecked((int)0x887A000A);

    private sealed class ReadbackSlot
    {
        public ID3D11Texture2D? Texture;

        public bool IsPending;

        public long Sequence;
    }

    private readonly ReadbackSlot[] _slots =
    {
        new(),
        new()
    };

    private byte[]? _pixels;

    private int _width;

    private int _height;

    private long _sequence;

    private bool _disposed;

    public long SubmittedFrames { get; private set; }

    public long CompletedFrames { get; private set; }

    public long DroppedFrames { get; private set; }

    public long BusyReadbacks { get; private set; }

    public bool HasPendingFrames
    {
        get
        {
            foreach (var slot in _slots)
            {
                if (slot.IsPending)
                    return true;
            }

            return false;
        }
    }

    #region Resource Management

    private void EnsureResources(
        ID3D11Device device,
        int width,
        int height)
    {
        if (_slots[0].Texture != null &&
            _slots[1].Texture != null &&
            _width == width &&
            _height == height)
        {
            return;
        }

        ReleaseTextures();

        var description = new Texture2DDescription
        {
            Width = (uint)width,

            Height = (uint)height,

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

        try
        {
            foreach (var slot in _slots)
            {
                slot.Texture =
                    device.CreateTexture2D(description);
            }

            _pixels = new byte[
                checked(width * height * 4)];

            _width = width;

            _height = height;

            System.Diagnostics.Debug.WriteLine(
                $"[GPU Readback] Created " +
                $"{BUFFER_COUNT} textures: " +
                $"{width}x{height}");
        }
        catch
        {
            ReleaseTextures();

            throw;
        }
    }

    #endregion

    #region Non-blocking Readback

    public BitmapSource? ReadRegion(
    ID3D11Device device,
    ID3D11DeviceContext context,
    ID3D11Texture2D source,
    Int32Rect region)
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        ValidateRegion(source, region);

        EnsureResources(
            device,
            region.Width,
            region.Height);

        BitmapSource? result =
            TryReadPendingFrame(context);

        var freeSlot = FindFreeSlot();

        if (freeSlot != null)
        {
            SubmitFrame(
                context,
                source,
                region,
                freeSlot);
        }
        else
        {
            DroppedFrames++;
        }

        return result;
    }

    private ReadbackSlot? FindOldestPendingSlot()
    {
        ReadbackSlot? oldest = null;

        foreach (var slot in _slots)
        {
            if (!slot.IsPending)
                continue;

            if (oldest == null ||
                slot.Sequence < oldest.Sequence)
            {
                oldest = slot;
            }
        }

        return oldest;
    }

    private ReadbackSlot? FindFreeSlot()
    {
        foreach (var slot in _slots)
        {
            if (!slot.IsPending)
            {
                return slot;
            }
        }

        return null;
    }

    #endregion

    #region Submit GPU Copy

    private void SubmitFrame(
        ID3D11DeviceContext context,
        ID3D11Texture2D source,
        Int32Rect region,
        ReadbackSlot slot)
    {
        var sourceBox = new D3DBox(
            region.X,
            region.Y,
            0,
            region.X + region.Width,
            region.Y + region.Height,
            1);

        context.CopySubresourceRegion(
            slot.Texture!,
            0,
            0,
            0,
            0,
            source,
            0,
            sourceBox);

        slot.IsPending = true;

        slot.Sequence = ++_sequence;

        SubmittedFrames++;
    }

    #endregion

    #region Read Completed Texture

    private BitmapSource? TryReadSlot(
        ID3D11DeviceContext context,
        ReadbackSlot slot)
    {
        MappedSubresource mapped;

        try
        {
            mapped = context.Map(
                slot.Texture!,
                0,
                MapMode.Read,
                Vortice.Direct3D11.MapFlags.DoNotWait);
        }
        catch (Exception ex)
            when (ex.HResult ==
                  DXGI_ERROR_WAS_STILL_DRAWING)
        {
            BusyReadbacks++;

            return null;
        }

        try
        {
            CopyPixels(mapped);
        }
        finally
        {
            context.Unmap(
                slot.Texture!,
                0);

            slot.IsPending = false;
        }

        int stride = checked(_width * 4);

        var bitmap = BitmapSource.Create(
            _width,
            _height,
            96,
            96,
            PixelFormats.Bgr32,
            null,
            _pixels!,
            stride);

        bitmap.Freeze();

        CompletedFrames++;

        return bitmap;
    }

    private unsafe void CopyPixels(
        MappedSubresource mapped)
    {
        int stride = checked(_width * 4);

        fixed (byte* destination = _pixels!)
        {
            byte* source =
                (byte*)mapped.DataPointer;

            for (int y = 0; y < _height; y++)
            {
                byte* sourceRow =
                    source +
                    (long)y * mapped.RowPitch;

                byte* destinationRow =
                    destination +
                    (long)y * stride;

                System.Buffer.MemoryCopy(
                    sourceRow,
                    destinationRow,
                    stride,
                    stride);
            }
        }
    }

    #endregion

    #region Validation

    private static void ValidateRegion(
        ID3D11Texture2D source,
        Int32Rect region)
    {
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
                nameof(region),
                "Region exceeds source texture bounds.");
        }
    }

    #endregion

    #region Reset and Dispose

    public void Reset()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        ReleaseTextures();
    }

    private void ReleaseTextures()
    {
        foreach (var slot in _slots)
        {
            slot.Texture?.Dispose();

            slot.Texture = null;

            slot.IsPending = false;

            slot.Sequence = 0;
        }

        _pixels = null;

        _width = 0;

        _height = 0;
    }
    public BitmapSource? TryReadPendingFrame(
    ID3D11DeviceContext context)
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        var pendingSlot = FindOldestPendingSlot();

        if (pendingSlot == null)
            return null;

        return TryReadSlot(
            context,
            pendingSlot);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        ReleaseTextures();

        System.Diagnostics.Debug.WriteLine(
            $"[GPU Readback] Disposed. " +
            $"Submitted: {SubmittedFrames}, " +
            $"Completed: {CompletedFrames}, " +
            $"Dropped: {DroppedFrames}, " +
            $"Busy: {BusyReadbacks}");
    }

    #endregion
}