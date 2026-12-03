using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

using ScreenPin.Native;

using Vortice.Direct3D11;

using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

using WinRT.Interop;

using Buffer = Windows.Storage.Streams.Buffer;

namespace ScreenPin.Services;

public sealed class LiveCaptureService : IDisposable
{
    private SharedDirect3DDevice.DeviceLease? _deviceLease;

    private Direct3D11CaptureFramePool? _framePool;

    private GraphicsCaptureSession? _session;

    private GraphicsCaptureItem? _source;



    private readonly Dispatcher _dispatcher =
        Dispatcher.CurrentDispatcher;

    private readonly List<CaptureRegionSubscription>
        _regions = new();

    private CaptureRegionSubscription[] _regionSnapshot = [];

    private SizeInt32 _lastSize;

    private Buffer? _pixelBuffer;

    private byte[]? _pixels;

    private bool _isProcessing;

    private bool _disposed;

    private bool _resourcesReleased;

    private int _previewCount;

    private string? _lastCaptureMode;

    private const double FULL_FRAME_THRESHOLD = 0.65;



    public int CurrentFps => _targetFps; // Configured limit, not measured FPS.

    public event Action<BitmapSource>? FrameReceived;

    public event Action? SourceClosed;

    public event Action<Exception>? CaptureFailed;

    private int _targetFps = SettingsService.Instance.Current.TargetFps;

    public int TargetFps => _targetFps;

    private FrameScheduler? _frameScheduler;

    private DispatcherTimer? _readbackTimer;

    private int _hasFrameDemand;

    public int ActiveCpuRegionCount =>
        _regions.Count(region => region.IsActive);

    public int ActiveGpuRegionCount =>
        _gpuRegions.Count(region => region.IsActive);

    public bool HasActiveConsumers =>
        _previewCount > 0 ||
        ActiveCpuRegionCount > 0 ||
        ActiveGpuRegionCount > 0;

    public BitmapSource? LatestFullFrame
    {
        get;
        private set;
    }

    private readonly List<GpuRegionSubscription> _gpuRegions = new();

    private GpuRegionSubscription[] _gpuRegionSnapshot = [];

    public int GpuRegionCount => _gpuRegions.Count;

    #region Source Selection

    public static bool IsSupported()
    {
        return GraphicsCaptureSession.IsSupported();
    }

    public static async Task<GraphicsCaptureItem?>
        PickSourceAsync(Window owner)
    {
        if (!IsSupported())
        {
            throw new NotSupportedException(
                "Windows Graphics Capture is not supported.");
        }

        var handle =
            new WindowInteropHelper(owner).EnsureHandle();

        var picker = new GraphicsCapturePicker();

        InitializeWithWindow.Initialize(
            picker,
            handle);

        return await picker.PickSingleItemAsync();
    }

    #endregion

    #region Preview Management

    public void BeginPreview()
    {
        _dispatcher.VerifyAccess();

        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        _previewCount++;
        RefreshFrameDemand();
        WakeUp();
    }

    public void EndPreview()
    {
        _dispatcher.VerifyAccess();

        if (_previewCount > 0)
        {
            _previewCount--;
        }

        if (_previewCount == 0)
        {
            LatestFullFrame = null;

            _pixelBuffer = null;

            _pixels = null;
        }
        RefreshFrameDemand();
    }

    #endregion

    #region Region Management

    public IPausableSubscription SubscribeRegion(
        Int32Rect region,
        Action<BitmapSource> callback)
    {
        _dispatcher.VerifyAccess();

        ObjectDisposedException.ThrowIf(
            _disposed, this);

        ArgumentNullException.ThrowIfNull(callback);

        if (region.X < 0 ||
            region.Y < 0 ||
            region.Width <= 0 ||
            region.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(region));
        }

        var subscription =
            new CaptureRegionSubscription(
                region,
                callback);

        _regions.Add(subscription);
        _regionSnapshot = _regions.ToArray();
        RefreshFrameDemand();

        WakeUp();

        System.Diagnostics.Debug.WriteLine(
            $"[GPU Crop] Region added: " +
            $"{region.Width}x{region.Height}, " +
            $"Total: {_regions.Count}");

        return new RegionLease(
            this,
            subscription);
    }

    private void UnsubscribeRegion(
        CaptureRegionSubscription subscription)
    {
        _dispatcher.VerifyAccess();

        _regions.Remove(subscription);
        _regionSnapshot = _regions.ToArray();

        subscription.Dispose();
        RefreshFrameDemand();

        System.Diagnostics.Debug.WriteLine(
            $"[GPU Crop] Region removed. " +
            $"Remaining: {_regions.Count}");
    }

    private sealed class RegionLease : IPausableSubscription
    {
        private LiveCaptureService? _owner;

        private CaptureRegionSubscription? _subscription;

        public RegionLease(
            LiveCaptureService owner,
            CaptureRegionSubscription subscription)
        {
            _owner = owner;

            _subscription = subscription;
        }

        public bool IsPaused => _subscription?.IsPaused ?? true;

        public void Pause()
        {
            if (_owner == null || _subscription == null) return;
            _owner._dispatcher.VerifyAccess();
            _subscription.Pause();
            _owner.RefreshFrameDemand();
        }

        public void Resume()
        {
            if (_owner == null || _subscription == null) return;
            _owner._dispatcher.VerifyAccess();
            _subscription.Resume();
            _owner.RefreshFrameDemand();
            _owner.WakeUp();
        }

        public void Dispose()
        {
            if (_owner == null ||
                _subscription == null)
            {
                return;
            }

            _owner.UnsubscribeRegion(_subscription);

            _owner = null;

            _subscription = null;
        }
    }

    #endregion

    #region Start Capture

    public void Start(GraphicsCaptureItem source)
    {
        _dispatcher.VerifyAccess();

        ObjectDisposedException.ThrowIf(
            _disposed, this);

        if (_session != null)
        {
            throw new InvalidOperationException(
                "Capture has already started.");
        }

        try
        {
            _source = source;

            _lastSize = source.Size;

            _deviceLease =
                SharedDirect3DDevice.Acquire();

            _framePool =
                Direct3D11CaptureFramePool.CreateFreeThreaded(
                    _deviceLease.Device,
                    DirectXPixelFormat.B8G8R8A8UIntNormalized,
                    2,
                    _lastSize);

            _session =
                _framePool.CreateCaptureSession(source);

            _session.IsCursorCaptureEnabled = false;

            _frameScheduler = new FrameScheduler(
                _dispatcher, _targetFps,
                ProcessScheduledFrameAsync, OnSchedulerError);
            _framePool.FrameArrived += OnFrameArrived;
            _source.Closed += OnSourceClosed;
            _session.StartCapture();
            RefreshFrameDemand();
        }
        catch (Exception ex)
        {
            AppLogger.Error("LiveCaptureService.Start", ex);
            Dispose();

            throw;
        }
    }

    #endregion

    #region Frame Processing

    private async Task ProcessScheduledFrameAsync()
    {
        if (_disposed || _isProcessing || _framePool == null || !HasActiveConsumers)
            return;
        _isProcessing = true;
        try
        {
            await ProcessFrameAsync();
            if (!_disposed) UpdateReadbackTimer();
        }
        finally
        {
            _isProcessing = false;
            if (_disposed) ReleaseResources();
        }
    }

    private void OnSchedulerError(Exception ex)
    {
        if (_disposed) return;
        AppLogger.Error("LiveCaptureService.Scheduler", ex);
        Dispose();
        CaptureFailed?.Invoke(ex);
    }

    private Direct3D11CaptureFrame? GetLatestFrame()
    {
        var latest = _framePool?.TryGetNextFrame();
        if (latest == null) return null;
        try
        {
            for (int i = 0; i < 2; i++)
            {
                var next = _framePool?.TryGetNextFrame();
                if (next == null) break;
                latest.Dispose();
                latest = next;
            }
            return latest;
        }
        catch
        {
            latest.Dispose();
            throw;
        }
    }

    private void UpdateReadbackTimer()
    {
        if (_disposed || !HasActiveConsumers ||
            _lastCaptureMode != "GPU Region Crop" || !HasPendingRegionReadbacks())
        {
            _readbackTimer?.Stop();
            return;
        }
        if (_readbackTimer == null)
        {
            _readbackTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
            { Interval = TimeSpan.FromMilliseconds(16) };
            _readbackTimer.Tick += ReadbackTimer_Tick;
        }
        _readbackTimer.Start();
    }

    private void ReadbackTimer_Tick(object? sender, EventArgs e)
    {
        if (_disposed || !HasActiveConsumers)
        {
            _readbackTimer?.Stop();
            return;
        }
        if (_isProcessing) return;
        _isProcessing = true;
        try
        {
            ProcessPendingReadbacks();
            UpdateReadbackTimer();
        }
        catch (Exception ex) { OnSchedulerError(ex); }
        finally
        {
            _isProcessing = false;
            if (_disposed) ReleaseResources();
        }
    }

    private async Task ProcessFrameAsync()
    {
        SizeInt32 currentSize;

        using (var frame =
            GetLatestFrame())
        {
            if (frame == null)
            {
                ProcessPendingReadbacks();

                if (_disposed)
                    return;

                return;
            }

            currentSize = frame.ContentSize;

            if (currentSize.Width <= 0 ||
                currentSize.Height <= 0)
            {
                return;
            }

            bool sizeChanged =
                currentSize.Width != _lastSize.Width ||
                currentSize.Height != _lastSize.Height;

            if (!sizeChanged)
            {
                if (ActiveGpuRegionCount > 0)
                {
                    ProcessGpuSubscriptions(
                        frame,
                        currentSize);
                }

                if (_disposed)
                    return;

                if (_previewCount > 0 ||
                    ShouldReadFullFrame(currentSize))
                {
                    LogCaptureMode("Full Frame");

                    await ProcessFullFrameAsync(frame);
                }
                else if (ActiveCpuRegionCount > 0)
                {
                    LogCaptureMode("GPU Region Crop");

                    ProcessRegionsOnGpu(
                        frame,
                        currentSize);
                }
                else if (ActiveGpuRegionCount > 0)
                {
                    LogCaptureMode(
                        "GPU Direct Rendering");
                }
            }
        }

        if (_disposed)
            return;

        if (currentSize.Width != _lastSize.Width ||
            currentSize.Height != _lastSize.Height)
        {
            ResetRegionReaders();

            _lastSize = currentSize;

            LatestFullFrame = null;

            _framePool?.Recreate(
                _deviceLease!.Device,
                DirectXPixelFormat.B8G8R8A8UIntNormalized,
                2,
                _lastSize);
        }
    }

    private void LogCaptureMode(string mode)
    {
        if (_lastCaptureMode == mode)
            return;

        if (_lastCaptureMode == "GPU Region Crop")
        {
            ResetRegionReaders();
        }

        _lastCaptureMode = mode;

        System.Diagnostics.Debug.WriteLine(
            $"[Capture] Mode: {mode}");
    }

    #endregion

    #region Capture Strategy

    private bool ShouldReadFullFrame(SizeInt32 size)
    {
        long fullArea =
            (long)size.Width * size.Height;

        if (fullArea <= 0)
            return false;

        long totalRegionArea = 0;

        foreach (var subscription in _regions)
        {
            if (!subscription.IsActive)
                continue;

            var region = ClampRegion(
                subscription.Region,
                size.Width,
                size.Height);

            if (region.HasValue)
            {
                totalRegionArea +=
                    (long)region.Value.Width *
                    region.Value.Height;
            }
        }

        return totalRegionArea >=
            fullArea * FULL_FRAME_THRESHOLD;
    }

    private static Int32Rect? ClampRegion(
        Int32Rect region,
        int frameWidth,
        int frameHeight)
    {
        int width = Math.Min(
            region.Width,
            frameWidth - region.X);

        int height = Math.Min(
            region.Height,
            frameHeight - region.Y);

        if (width <= 0 || height <= 0)
            return null;

        return new Int32Rect(
            region.X,
            region.Y,
            width,
            height);
    }

    #endregion

    #region Full Frame Processing

    private async Task ProcessFullFrameAsync(
        Direct3D11CaptureFrame frame)
    {
        using var softwareBitmap =
            await SoftwareBitmap
                .CreateCopyFromSurfaceAsync(
                    frame.Surface,
                    BitmapAlphaMode.Ignore);

        if (_disposed || (_previewCount == 0 && ActiveCpuRegionCount == 0))
            return;

        var bitmap =
            ConvertToBitmapSource(softwareBitmap);

        if (_previewCount > 0)
        {
            LatestFullFrame = bitmap;

            FrameReceived?.Invoke(bitmap);
        }

        foreach (var subscription in _regionSnapshot)
        {
            if (!subscription.IsActive)
                continue;

            var region = ClampRegion(
                subscription.Region,
                bitmap.PixelWidth,
                bitmap.PixelHeight);

            if (!region.HasValue)
                continue;

            var cropped = new CroppedBitmap(
                bitmap,
                region.Value);

            cropped.Freeze();

            subscription.Callback(cropped);
        }
    }

    #endregion

    #region GPU Region Processing

    private void ProcessRegionsOnGpu(
    Direct3D11CaptureFrame frame,
    SizeInt32 size)
    {
        using var texture =
            Direct3DSurfaceInterop.GetTexture(
                frame.Surface);

        using var device = texture.Device;

        using var context = device.ImmediateContext;

        foreach (var subscription in _regionSnapshot)
        {
            if (!subscription.IsActive)
                continue;

            var region = ClampRegion(
                subscription.Region,
                size.Width,
                size.Height);

            if (!region.HasValue)
                continue;

            var bitmap =
                subscription.Reader.ReadRegion(
                    device,
                    context,
                    texture,
                    region.Value);

            if (bitmap != null)
            {
                subscription.Callback(bitmap);
            }
        }
    }

    #endregion

    #region Bitmap Conversion

    private void EnsurePixelBuffer(int size)
    {
        if (_pixels != null &&
            _pixels.Length == size &&
            _pixelBuffer != null)
        {
            return;
        }

        _pixels = new byte[size];

        _pixelBuffer = new Buffer((uint)size);
    }

    private BitmapSource ConvertToBitmapSource(
        SoftwareBitmap bitmap)
    {
        int width = bitmap.PixelWidth;

        int height = bitmap.PixelHeight;

        int stride = checked(width * 4);

        int size = checked(stride * height);

        EnsurePixelBuffer(size);

        bitmap.CopyToBuffer(_pixelBuffer!);

        using (var reader =
            DataReader.FromBuffer(_pixelBuffer!))
        {
            reader.ReadBytes(_pixels!);
        }

        var bitmapSource = BitmapSource.Create(
            width,
            height,
            96,
            96,
            PixelFormats.Bgr32,
            null,
            _pixels!,
            stride);

        bitmapSource.Freeze();

        return bitmapSource;
    }

    #endregion

    #region Source Lifecycle

    private void OnSourceClosed(
        GraphicsCaptureItem sender,
        object args)
    {
        _dispatcher.BeginInvoke(new Action(() =>
        {
            if (_disposed)
                return;

            Dispose();

            SourceClosed?.Invoke();
        }));
    }

    #endregion

    #region Resource Management

    public void Dispose()
    {
        _dispatcher.VerifyAccess();

        if (_disposed)
            return;

        _disposed = true;

        Interlocked.Exchange(ref _hasFrameDemand, 0);
        if (_framePool != null) _framePool.FrameArrived -= OnFrameArrived;
        _frameScheduler?.Dispose();
        _frameScheduler = null;
        if (_readbackTimer != null)
        {
            _readbackTimer.Stop();
            _readbackTimer.Tick -= ReadbackTimer_Tick;
            _readbackTimer = null;
        }

        if (_source != null)
        {
            _source.Closed -= OnSourceClosed;

            _source = null;
        }

        if (!_isProcessing)
        {
            ReleaseResources();
        }
    }

    private void ReleaseResources()
    {
        if (_resourcesReleased)
            return;

        _resourcesReleased = true;

        foreach (var subscription in _regions)
        {
            subscription.Dispose();
        }

        _regions.Clear();
        _regionSnapshot = [];

        foreach (var subscription in _gpuRegions)
        {
            subscription.Dispose();
        }

        _gpuRegions.Clear();
        _gpuRegionSnapshot = [];

        _session?.Dispose();

        _session = null;

        _framePool?.Dispose();

        _framePool = null;

        _deviceLease?.Dispose();

        _deviceLease = null;

        LatestFullFrame = null;

        _pixelBuffer = null;

        _pixels = null;
    }

    #endregion
    private void ResetRegionReaders()
    {
        foreach (var subscription in _regions)
        {
            if (!subscription.IsDisposed)
            {
                subscription.Reader.Reset();
            }
        }
    }

    private void ProcessPendingReadbacks()
    {
        if (_disposed ||
            _deviceLease == null ||
            _lastCaptureMode != "GPU Region Crop")
        {
            return;
        }

        bool hasPendingFrames = false;

        foreach (var subscription in _regions)
        {
            if (subscription.IsActive &&
                subscription.Reader.HasPendingFrames)
            {
                hasPendingFrames = true;

                break;
            }
        }

        if (!hasPendingFrames)
            return;

        using var device =
            Direct3DSurfaceInterop.GetDevice(
                _deviceLease.Device);

        using var context =
            device.ImmediateContext;

        foreach (var subscription in _regionSnapshot)
        {
            if (_disposed)
                break;

            if (!subscription.IsActive ||
                !subscription.Reader.HasPendingFrames)
            {
                continue;
            }

            var bitmap =
                subscription.Reader.TryReadPendingFrame(
                    context);

            if (bitmap != null)
            {
                subscription.Callback(bitmap);
            }
        }
    }
    public IPausableSubscription SubscribeGpuRegion(
    Int32Rect region,
    Action<ID3D11Texture2D, Int32Rect> callback)
    {
        _dispatcher.VerifyAccess();

        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        ArgumentNullException.ThrowIfNull(callback);

        if (region.X < 0 ||
            region.Y < 0 ||
            region.Width <= 0 ||
            region.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(region));
        }

        var subscription =
            new GpuRegionSubscription(
                region,
                callback);

        _gpuRegions.Add(subscription);
        _gpuRegionSnapshot = _gpuRegions.ToArray();
        RefreshFrameDemand();

        WakeUp();

        System.Diagnostics.Debug.WriteLine(
            $"[GPU Subscription] Added: " +
            $"{region.Width}x{region.Height}, " +
            $"Total: {_gpuRegions.Count}");

        return new GpuRegionLease(
            this,
            subscription);
    }
    private void UnsubscribeGpuRegion(
    GpuRegionSubscription subscription)
    {
        _dispatcher.VerifyAccess();

        if (_gpuRegions.Remove(subscription))
        {
            _gpuRegionSnapshot = _gpuRegions.ToArray();
            subscription.Dispose();
            RefreshFrameDemand();

            System.Diagnostics.Debug.WriteLine(
                $"[GPU Subscription] Removed. " +
                $"Remaining: {_gpuRegions.Count}");
        }
    }
    private sealed class GpuRegionLease : IPausableSubscription
    {
        private LiveCaptureService? _owner;

        private GpuRegionSubscription? _subscription;

        public GpuRegionLease(
            LiveCaptureService owner,
            GpuRegionSubscription subscription)
        {
            _owner = owner;

            _subscription = subscription;
        }

        public bool IsPaused => _subscription?.IsPaused ?? true;

        public void Pause()
        {
            if (_owner == null || _subscription == null) return;
            _owner._dispatcher.VerifyAccess();
            _subscription.Pause();
            _owner.RefreshFrameDemand();
        }

        public void Resume()
        {
            if (_owner == null || _subscription == null) return;
            _owner._dispatcher.VerifyAccess();
            _subscription.Resume();
            _owner.RefreshFrameDemand();
            _owner.WakeUp();
        }

        public void Dispose()
        {
            if (_owner == null ||
                _subscription == null)
            {
                return;
            }

            _owner.UnsubscribeGpuRegion(
                _subscription);

            _owner = null;

            _subscription = null;
        }
    }
    private void ProcessGpuSubscriptions(
    Direct3D11CaptureFrame frame,
    SizeInt32 size)
    {
        if (_disposed ||
            ActiveGpuRegionCount == 0)
        {
            return;
        }

        using var texture =
            Direct3DSurfaceInterop.GetTexture(
                frame.Surface);

        foreach (var subscription in _gpuRegionSnapshot)
        {
            if (_disposed)
                break;

            if (!subscription.IsActive)
                continue;

            var region = ClampRegion(
                subscription.Region,
                size.Width,
                size.Height);

            if (!region.HasValue)
                continue;

            // Renderer hiện tại yêu cầu kích thước
            // vùng crop khớp với Swap Chain.
            if (region.Value.Width !=
                    subscription.Region.Width ||
                region.Value.Height !=
                    subscription.Region.Height)
            {
                continue;
            }

            subscription.Callback(
                texture,
                region.Value);
        }
    }



    private bool HasPendingRegionReadbacks()
    {
        foreach (var subscription in _regions)
        {
            if (subscription.IsActive &&
                subscription.Reader.HasPendingFrames)
            {
                return true;
            }
        }

        return false;
    }

    public void WakeUp()
    {
        _dispatcher.VerifyAccess();
        if (_disposed || !HasActiveConsumers) return;
        _frameScheduler?.RequestFrame();
    }

    public void SetTargetFps(int fps)
    {
        _dispatcher.VerifyAccess();

        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        if (fps < 1 || fps > 60)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fps));
        }

        _targetFps = fps;

        _frameScheduler?.SetTargetFps(fps);
    }

    private void RefreshFrameDemand()
    {
        _dispatcher.VerifyAccess();

        bool hasDemand =
            !_disposed && HasActiveConsumers;

        int previous = Interlocked.Exchange(
            ref _hasFrameDemand,
            hasDemand ? 1 : 0);

        if (!hasDemand)
        {
            _readbackTimer?.Stop();
        }
        else if (previous == 0)
        {
            WakeUp();
        }

        if (previous != (hasDemand ? 1 : 0))
        {
            System.Diagnostics.Debug.WriteLine(
                $"[Capture] Frame demand: {hasDemand}");
        }
    }

    private void OnFrameArrived(
    Direct3D11CaptureFramePool sender,
    object args)
    {
        if (Volatile.Read(ref _hasFrameDemand) == 0)
            return;

        _frameScheduler?.RequestFrame();
    }
}
