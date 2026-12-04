using System;
using Vortice.Direct3D11;
using Vortice.MediaFoundation;

namespace ScreenPin.Models;

/// <summary>Owns the sample and its GPU texture for the lifetime of a consumer.</summary>
public sealed class DecodedVideoFrame : IDisposable
{
    private IMFSample? _sample;
    private ID3D11Texture2D? _texture;

    public ID3D11Texture2D Texture =>
        _texture ?? throw new ObjectDisposedException(nameof(DecodedVideoFrame));

    public uint SubresourceIndex { get; }
    public long Timestamp100Nanoseconds { get; }
    public int VisibleWidth { get; }
    public int VisibleHeight { get; }

    internal DecodedVideoFrame(
        IMFSample sample,
        ID3D11Texture2D texture,
        uint subresourceIndex,
        long timestamp100Nanoseconds,
        int visibleWidth,
        int visibleHeight)
    {
        _sample = sample;
        _texture = texture;
        SubresourceIndex = subresourceIndex;
        Timestamp100Nanoseconds = timestamp100Nanoseconds;
        VisibleWidth = visibleWidth;
        VisibleHeight = visibleHeight;
    }

    public void Dispose()
    {
        var texture = _texture;
        _texture = null;
        var sample = _sample;
        _sample = null;
        try { texture?.Dispose(); }
        finally { sample?.Dispose(); }
    }
}
