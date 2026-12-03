using System;
using System.Windows;

using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using ScreenPin.Native;
using ScreenPin.Services;
using Vortice.DirectComposition;
using System.Runtime.InteropServices;

namespace ScreenPin.Rendering;

public sealed class GpuSwapChainRenderer : IDisposable
{
    private SharedDirect3DDevice.DeviceLease?
        _deviceLease;

    private ID3D11Device? _device;

    private ID3D11DeviceContext? _context;

    private IDXGISwapChain1? _swapChain;

    private ID3D11Texture2D? _backBuffer;

    private ID3D11RenderTargetView? _renderTarget;

    private IntPtr _compositionDevice;

    private IntPtr _compositionTarget;

    private IntPtr _compositionVisual;

    private bool _disposed;

    public int Width { get; }

    public int Height { get; }

    private IDCompositionEffectGroup? _opacityEffect;

    private float _opacity = 1.0f;

    public float Opacity => _opacity;

    private int _lastWindowWidth;

    private int _lastWindowHeight;

    private const int DXGI_ERROR_WAS_STILL_DRAWING = unchecked((int)0x887A000A);

    public long PresentedFrames
    {
        get;
        private set;
    }

    public long DroppedFrames
    {
        get;
        private set;
    }

    public long TotalPresentAttempts =>
        PresentedFrames + DroppedFrames;

    public double DroppedFrameRate =>
        TotalPresentAttempts == 0
            ? 0
            : (double)DroppedFrames /
                TotalPresentAttempts * 100;

    public GpuSwapChainRenderer(
        IntPtr hwnd,
        int width,
        int height)
    {
        if (hwnd == IntPtr.Zero)
            throw new ArgumentException(
                "Invalid window handle.",
                nameof(hwnd));

        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(width));

        Width = width;

        Height = height;

        try
        {
            Initialize(hwnd);
        }
        catch (Exception ex)
        {
            AppLogger.Error("GpuSwapChainRenderer.Initialize", ex);
            Dispose();

            throw;
        }
    }

    #region Initialization

    private void Initialize(IntPtr hwnd)
    {
        _deviceLease =
            SharedDirect3DDevice.Acquire();

        _device =
            Direct3DSurfaceInterop.GetDevice(
                _deviceLease.Device);

        _context =
            _device.ImmediateContext;

        using var dxgiDevice =
            _device.QueryInterface<IDXGIDevice>();

        using var adapter =
            dxgiDevice.GetAdapter();

        using var factory =
            adapter.GetParent<IDXGIFactory2>();

        CreateSwapChain(factory);

        CreateComposition(dxgiDevice, hwnd);

        InitializeOpacityEffect();

        CreateRenderTarget();

        System.Diagnostics.Debug.WriteLine(
            $"[GPU Render] Renderer created: " +
            $"{Width}x{Height}");
    }

    private void CreateSwapChain(
        IDXGIFactory2 factory)
    {
        var description = new SwapChainDescription1
        {
            Width = (uint)Width,

            Height = (uint)Height,

            Format = Format.B8G8R8A8_UNorm,

            Stereo = false,

            SampleDescription =
                new SampleDescription(1, 0),

            BufferUsage =
                Usage.RenderTargetOutput,

            BufferCount = 2,

            Scaling = Scaling.Stretch,

            SwapEffect = SwapEffect.FlipSequential,

            AlphaMode = AlphaMode.Premultiplied,

            Flags = SwapChainFlags.None
        };

        _swapChain =
            factory.CreateSwapChainForComposition(
                _device!,
                description);
    }

    private void CreateComposition(
        IDXGIDevice dxgiDevice,
        IntPtr hwnd)
    {
        _compositionDevice =
            DirectCompositionHelper.CreateDevice(
                dxgiDevice);

        _compositionTarget =
            DirectCompositionHelper.CreateTarget(
                _compositionDevice,
                hwnd);

        _compositionVisual =
            DirectCompositionHelper.CreateVisual(
                _compositionDevice);

        DirectCompositionHelper.SetContent(
            _compositionVisual,
            _swapChain!.NativePointer);

        DirectCompositionHelper.SetRoot(
            _compositionTarget,
            _compositionVisual);

        DirectCompositionHelper.Commit(
            _compositionDevice);
    }

    private void CreateRenderTarget()
    {
        _backBuffer =
            _swapChain!.GetBuffer<ID3D11Texture2D>(0);

        _renderTarget =
            _device!.CreateRenderTargetView(
                _backBuffer);
    }

    #endregion

    #region Rendering

    public void Clear(
        float red,
        float green,
        float blue,
        float alpha = 1.0f)
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        var color = new Color4(
            red * alpha,
            green * alpha,
            blue * alpha,
            alpha);

        _context!.ClearRenderTargetView(
            _renderTarget!,
            color);

        Present();
    }

    public bool RenderRegion(
    ID3D11Texture2D source,
    Int32Rect region)
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        ValidateRegion(source, region);

        var sourceBox =
            new Vortice.Mathematics.Box(
                region.X,
                region.Y,
                0,
                region.X + region.Width,
                region.Y + region.Height,
                1);

        _context!.CopySubresourceRegion(
            _backBuffer!,
            0,
            0,
            0,
            0,
            source,
            0,
            sourceBox);

        return Present();
    }

    private bool Present()
    {
        var result = _swapChain!.Present(
            0,
            PresentFlags.DoNotWait);

        if (result.Code == DXGI_ERROR_WAS_STILL_DRAWING)
        {
            DroppedFrames++;

            return false;
        }

        result.CheckError();

        PresentedFrames++;

        return true;
    }

    public void Resize(
    int windowWidth,
    int windowHeight)
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        if (windowWidth <= 0 ||
            windowHeight <= 0)
        {
            return;
        }

        if (_lastWindowWidth == windowWidth &&
            _lastWindowHeight == windowHeight)
        {
            return;
        }

        float scaleX =
            (float)windowWidth / Width;

        float scaleY =
            (float)windowHeight / Height;

        DirectCompositionHelper.SetScale(
            _compositionVisual,
            scaleX,
            scaleY,
            0,
            0);

        DirectCompositionHelper.Commit(
            _compositionDevice);

        _lastWindowWidth = windowWidth;

        _lastWindowHeight = windowHeight;
    }

    #endregion

    #region Validation

    private void ValidateRegion(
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

        if (region.Width != Width ||
            region.Height != Height)
        {
            throw new ArgumentException(
                "Region size must match " +
                "the swap chain size.");
        }

        if (region.X < 0 ||
            region.Y < 0 ||
            (long)region.X + region.Width >
                description.Width ||
            (long)region.Y + region.Height >
                description.Height)
        {
            throw new ArgumentOutOfRangeException(
                nameof(region));
        }
    }

    #endregion

    #region Dispose

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        System.Diagnostics.Debug.WriteLine(
            $"[GPU Render] Statistics: " +
            $"Presented={PresentedFrames}, " +
            $"Dropped={DroppedFrames}, " +
            $"DropRate={DroppedFrameRate:F2}%");

        Cleanup("OpacityEffect", () => { var resource = _opacityEffect; _opacityEffect = null; resource?.Dispose(); });
        Cleanup("ClearVisualContent", () =>
        {
            if (_compositionVisual != IntPtr.Zero)
                DirectCompositionHelper.SetContent(_compositionVisual, IntPtr.Zero);
        });
        Cleanup("ClearCompositionRoot", () =>
        {
            if (_compositionTarget != IntPtr.Zero)
                DirectCompositionHelper.SetRoot(_compositionTarget, IntPtr.Zero);
        });
        Cleanup("CommitComposition", () =>
        {
            if (_compositionDevice != IntPtr.Zero)
                DirectCompositionHelper.Commit(_compositionDevice);
        });
        Cleanup("ReleaseVisual", () =>
        {
            var pointer = _compositionVisual;
            _compositionVisual = IntPtr.Zero;
            DirectCompositionHelper.Release(ref pointer);
        });
        Cleanup("ReleaseTarget", () =>
        {
            var pointer = _compositionTarget;
            _compositionTarget = IntPtr.Zero;
            DirectCompositionHelper.Release(ref pointer);
        });
        Cleanup("ReleaseCompositionDevice", () =>
        {
            var pointer = _compositionDevice;
            _compositionDevice = IntPtr.Zero;
            DirectCompositionHelper.Release(ref pointer);
        });
        Cleanup("RenderTarget", () => { var resource = _renderTarget; _renderTarget = null; resource?.Dispose(); });
        Cleanup("BackBuffer", () => { var resource = _backBuffer; _backBuffer = null; resource?.Dispose(); });
        Cleanup("SwapChain", () => { var resource = _swapChain; _swapChain = null; resource?.Dispose(); });
        Cleanup("Context", () => { var resource = _context; _context = null; resource?.Dispose(); });
        Cleanup("Device", () => { var resource = _device; _device = null; resource?.Dispose(); });
        Cleanup("SharedDeviceLease", () => { var resource = _deviceLease; _deviceLease = null; resource?.Dispose(); });

        System.Diagnostics.Debug.WriteLine("[GPU Render] Renderer disposed.");
    }

    private static void Cleanup(string step, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            AppLogger.Error($"GpuSwapChainRenderer.Dispose.{step}", ex);
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    #endregion
    private void InitializeOpacityEffect()
    {
        Marshal.AddRef(_compositionDevice);

        using var compositionDevice =
            new IDCompositionDevice(
                _compositionDevice);

        Marshal.AddRef(_compositionVisual);

        using var compositionVisual =
            new IDCompositionVisual(
                _compositionVisual);

        _opacityEffect =
            compositionDevice.CreateEffectGroup();

        _opacityEffect.SetOpacity(1.0f);

        compositionVisual.SetEffect(
            _opacityEffect);

        DirectCompositionHelper.Commit(
            _compositionDevice);
    }
    public void SetOpacity(float opacity)
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        if (!float.IsFinite(opacity))
            throw new ArgumentOutOfRangeException(
                nameof(opacity));

        opacity = Math.Clamp(
            opacity,
            0.2f,
            1.0f);

        if (Math.Abs(_opacity - opacity) < 0.001f)
            return;

        _opacityEffect!.SetOpacity(opacity);

        DirectCompositionHelper.Commit(
            _compositionDevice);

        _opacity = opacity;

    }
}
