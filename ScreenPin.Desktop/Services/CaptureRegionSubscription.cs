using System;
using System.Windows;
using System.Windows.Media.Imaging;
using ScreenPin.Native;

namespace ScreenPin.Services;

internal sealed class CaptureRegionSubscription
    : IDisposable
{
    public Int32Rect Region { get; }

    public Action<BitmapSource> Callback { get; }

    public GpuRegionReader Reader { get; } = new();

    public bool IsDisposed { get; private set; }

    public bool IsPaused { get; private set; }

    public bool IsActive =>
        !IsDisposed && !IsPaused;

    public CaptureRegionSubscription(
        Int32Rect region,
        Action<BitmapSource> callback)
    {
        Region = region;

        Callback = callback;
    }

    public void Pause()
    {
        if (IsDisposed || IsPaused)
            return;

        IsPaused = true;

        Reader.Reset();
    }

    public void Resume()
    {
        if (IsDisposed || !IsPaused)
            return;

        IsPaused = false;
    }

    public void Dispose()
    {
        if (IsDisposed)
            return;

        IsDisposed = true;

        Reader.Dispose();
    }
}