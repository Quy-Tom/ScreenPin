using System;
using System.Windows;
using Vortice.Direct3D11;

namespace ScreenPin.Services;

internal sealed class GpuRegionSubscription
    : IDisposable
{
    public Int32Rect Region { get; }

    public Action<ID3D11Texture2D, Int32Rect>
        Callback
    { get; }

    public bool IsDisposed { get; private set; }

    public bool IsPaused { get; private set; }

    public bool IsActive =>
        !IsDisposed && !IsPaused;

    public GpuRegionSubscription(
        Int32Rect region,
        Action<ID3D11Texture2D, Int32Rect> callback)
    {
        Region = region;

        Callback = callback;
    }

    public void Pause()
    {
        if (IsDisposed)
            return;

        IsPaused = true;
    }

    public void Resume()
    {
        if (IsDisposed)
            return;

        IsPaused = false;
    }

    public void Dispose()
    {
        IsDisposed = true;
    }
}