using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using ScreenPin.Models;
using ScreenPin.Rendering;
using Vortice.Direct3D11;

namespace ScreenPin.Services;

// Owned by one receive loop. ProcessPacketAsync and DisposeAsync
// must be awaited sequentially by that loop.
public sealed class BrowserCaptureSession : IAsyncDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly CancellationTokenSource _cts;
    private BrowserVideoDecoder? _decoder;
    private readonly List<GpuPinWindow> _pins = new();
    private int _width, _height;
    private readonly BrowserSelection _selection;
    private readonly object _stopLock = new();
    private bool _ctsDisposed;
    private bool _receivedKeyFrame;
    private bool _disposed;
    private bool _paused;
    internal event Action<bool>? PauseChanged;

    public Guid Id { get; } = Guid.NewGuid();
    public CancellationToken Token { get; }

    public BrowserCaptureSession(
        Dispatcher dispatcher,
        CancellationToken cancellationToken, BrowserSelection selection = default)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        _dispatcher = dispatcher;
        _selection = selection;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken);
        Token = _cts.Token;
    }

    public async Task<bool> ProcessPacketAsync(BrowserCapturePacket packet)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Token.IsCancellationRequested)
            return false;

        if (packet.IsKeyFrame)
            _receivedKeyFrame = true;

        if (!_receivedKeyFrame)
            return false;

        if (_decoder == null)
        {
            _decoder = await BrowserVideoDecoder.CreateAsync(_dispatcher);
            _decoder.FrameReady = OnFrameReady;
        }

        if (Token.IsCancellationRequested)
            return false;

        await _decoder.ProcessPacketAsync(packet);
        return true;
    }

    private void OnFrameReady(ID3D11Texture2D texture, int width, int height)
    {
        if (Token.IsCancellationRequested)
            return;

        // Borrowed texture: complete submission before returning to decoder.
        _dispatcher.Invoke(() =>
        {
            if (Token.IsCancellationRequested)
                return;

            if (_width == 0)
            {
                _width = width;
                _height = height;
                AddPinCore(_selection.ToPixels(width, height));
            }

            if (_width != width || _height != height)
                throw new InvalidOperationException("Browser resolution changed.");

            foreach (var pin in _pins.ToArray())
                if (!pin.IsDisposed)
                    pin.SubmitFrame(texture);
        }, DispatcherPriority.Normal);
    }

    public void RequestStop()
    {
        lock (_stopLock)
        {
            if (!_ctsDisposed)
                _cts.Cancel();
        }
    }

    private void AddPinCore(Int32Rect region)
    {
        _dispatcher.VerifyAccess();
        var pin = new GpuPinWindow(region);
        _pins.Add(pin);
        pin.Closed += OnPinClosed;
        pin.VisibilityChanged += UpdatePauseState;
        UpdatePauseState();
    }

    public Task<bool> AddPinAsync() => AddPinInternalAsync(null);

    public Task<bool> AddPinAsync(Int32Rect region) => AddPinInternalAsync(region);

    private async Task<bool> AddPinInternalAsync(Int32Rect? requestedRegion)
    {
        return await _dispatcher.InvokeAsync(() =>
        {
            if (Token.IsCancellationRequested || _pins.Count == 0 || _pins.Count >= 8)
                return false;

            var region = requestedRegion ?? new Int32Rect(0, 0, _width, _height);
            if (region.X < 0 || region.Y < 0 ||
                region.Width <= 0 || region.Height <= 0 ||
                (long)region.X + region.Width > _width ||
                (long)region.Y + region.Height > _height)
                return false;

            AddPinCore(region);
            return true;
        });
    }

    internal async Task<bool> AddSelectionAsync(BrowserSelection selection)
    {
        return await _dispatcher.InvokeAsync(() =>
        {
            if (Token.IsCancellationRequested || _width == 0 ||
                _pins.Count == 0 || _pins.Count >= 8)
                return false;
            AddPinCore(selection.ToPixels(_width, _height));
            return true;
        });
    }

    private void OnPinClosed()
    {
        _dispatcher.VerifyAccess();
        _pins.RemoveAll(pin => pin.IsDisposed);
        if (_pins.Count == 0)
            RequestStop();
        else
            UpdatePauseState();
    }

    private void UpdatePauseState()
    {
        _dispatcher.VerifyAccess();
        if (Token.IsCancellationRequested || _pins.Count == 0)
            return;
        bool paused = _pins.All(pin => pin.IsDisposed || pin.IsHidden);
        if (paused == _paused) return;
        _paused = paused;
        PauseChanged?.Invoke(paused);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;
        try
        {
            RequestStop();
        }
        finally
        {
            if (_decoder != null)
                _decoder.FrameReady = null;

            try
            {
                await _dispatcher.InvokeAsync(() =>
                {
                    var pins = _pins.ToArray();
                    _pins.Clear();
                    foreach (var pin in pins)
                    {
                        pin.Closed -= OnPinClosed;
                        pin.VisibilityChanged -= UpdatePauseState;
                        try { pin.Dispose(); }
                        catch (Exception ex)
                        {
                            AppLogger.Error("BrowserCaptureSession.PinCleanup", ex);
                        }
                    }
                });
            }
            finally
            {
                try
                {
                    if (_decoder != null)
                        await _decoder.DisposeAsync();
                }
                finally
                {
                    _decoder = null;
                    lock (_stopLock)
                    {
                        _ctsDisposed = true;
                        _cts.Dispose();
                    }
                }
            }
        }
    }
}
