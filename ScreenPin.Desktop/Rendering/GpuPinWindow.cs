using ScreenPin.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Vortice.Direct3D11;
using ScreenPin.Native;
using System.Windows.Threading;

using Clipboard = System.Windows.Clipboard;

namespace ScreenPin.Rendering;

public sealed class GpuPinWindow : IDisposable
{
    private const int WS_POPUP =
        unchecked((int)0x80000000);

    private const int WS_VISIBLE =
        0x10000000;

    private const int WS_EX_TOPMOST =
        0x00000008;

    private const int WS_EX_TOOLWINDOW =
        0x00000080;

    private const int WM_CLOSE = 0x0010;

    private const int WM_NCHITTEST = 0x0084;

    private const int WM_RBUTTONUP = 0x0205;

    private const int WS_THICKFRAME = 0x00040000;

    private const int WM_SIZE = 0x0005;

    private const int WM_GETMINMAXINFO = 0x0024;

    private const int WM_NCCALCSIZE = 0x0083;

    private const int WM_NCRBUTTONUP = 0x00A5;

    private const int WM_CONTEXTMENU = 0x007B;

    private const int HTLEFT = 10;

    private const int HTRIGHT = 11;

    private const int HTTOP = 12;

    private const int HTTOPLEFT = 13;

    private const int HTTOPRIGHT = 14;

    private const int HTBOTTOM = 15;

    private const int HTBOTTOMLEFT = 16;

    private const int HTBOTTOMRIGHT = 17;

    private const int RESIZE_BORDER = 8;

    private bool _isTopmost = true;

    private bool _isMenuOpen;

    public bool IsTopmost => _isTopmost;

    private const int WM_DPICHANGED = 0x02E0;

    private const int HTCAPTION = 2;
    public float Opacity =>
    _renderer?.Opacity ?? 1.0f;

    private bool _copyImageRequested;
        
    public bool IsHidden { get; private set; }

    public event Action? Closed;
    public event Action? VisibilityChanged;

    private DispatcherTimer? _copyTimeoutTimer;

    public bool IsClickThrough
    {
        get;
        private set;
    }

    public static GpuPinWindow[] GetActivePins()
    {
        return _activePins.ToArray();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public NativeWindowHelper.POINT Reserved;

        public NativeWindowHelper.POINT MaxSize;

        public NativeWindowHelper.POINT MaxPosition;

        public NativeWindowHelper.POINT MinTrackSize;

        public NativeWindowHelper.POINT MaxTrackSize;
    }

    private static readonly HashSet<GpuPinWindow>
        _activePins = new();

    private HwndSource? _source;

    private GpuSwapChainRenderer? _renderer;

    private CaptureSessionManager.CaptureLease?
        _captureLease;

    private LiveCaptureService? _captureService;

    private IPausableSubscription? _regionSubscription;

    private bool _disposed;

    private bool _firstFrameReceived;

    public static int ActivePinCount =>
        _activePins.Count;

    public bool IsDisposed => _disposed;

    public Int32Rect Region { get; }

    public bool IsAspectRatioLocked { get; private set; } = true;

    public double AspectRatio =>
        (double)Region.Width / Region.Height;

    public GpuPinWindow(Int32Rect region)
    {
        if (region.Width <= 0 ||
            region.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(region));
        }

        Region = region;

        try
        {
            InitializeWindow();

            InitializeRenderer();

            _activePins.Add(this);
        }
        catch (Exception ex)
        {
            AppLogger.Error(
                "GpuPinWindow.BrowserInitialize", ex);

            Dispose();

            throw;
        }
    }

    public GpuPinWindow(
        CaptureSessionManager.CaptureLease lease,
        Int32Rect region)
    {
        ArgumentNullException.ThrowIfNull(lease);

        if (lease.IsClosed)
        {
            throw new InvalidOperationException(
                "Capture session is closed.");
        }

        if (region.Width <= 0 ||
            region.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(region));
        }

        Region = region;

        try
        {
            InitializeWindow();

            InitializeRenderer();

            AttachCapture(lease);

            _activePins.Add(this);

            System.Diagnostics.Debug.WriteLine(
                $"[GPU Pin] Created. " +
                $"Active pins: {ActivePinCount}");
        }
        catch (Exception ex)
        {
            AppLogger.Error("GpuPinWindow.Initialize", ex);
            Dispose();

            throw;
        }
    }

    #region Window Initialization

    private void InitializeWindow()
    {
        var parameters = new HwndSourceParameters(
            "ScreenPin - GPU Live Pin")
        {
            Width = Region.Width,
            Height = Region.Height,

            PositionX = 100,
            PositionY = 100,

            WindowStyle =
                WS_POPUP |
                WS_VISIBLE |
                WS_THICKFRAME,

            ExtendedWindowStyle =
                WS_EX_TOPMOST |
                WS_EX_TOOLWINDOW |
                NativeWindowHelper.WS_EX_LAYERED,

            UsesPerPixelOpacity = true
        };

        _source = new HwndSource(parameters);

        _source.AddHook(WindowProc);

        var hitTestBrush = new System.Windows.Media.SolidColorBrush(
        System.Windows.Media.Color.FromArgb(
            1, 0, 0, 0));

        hitTestBrush.Freeze();

        _source.RootVisual =
            new System.Windows.Controls.Border
            {
                Background = hitTestBrush
            };

        NativeWindowHelper.SetClickThrough(
            _source.Handle,
            false);

        IsClickThrough = false;
    }

    private void InitializeRenderer()
    {
        _renderer = new GpuSwapChainRenderer(
            _source!.Handle,
            Region.Width,
            Region.Height);

        // Temporary background before
        // receiving the first capture frame.
        _renderer.Clear(
            0.08f,
            0.08f,
            0.08f);

        ResizeRenderer(_source!.Handle);
    }

    #endregion

    #region Capture Subscription

    private void AttachCapture(
        CaptureSessionManager.CaptureLease lease)
    {
        var service = lease.Service;

        _regionSubscription =
            service.SubscribeGpuRegion(
                Region,
                OnGpuFrameReceived);

        _captureService = service;

        _captureService.SourceClosed +=
            OnSourceClosed;

        _captureService.CaptureFailed +=
            OnCaptureFailed;

        // Transfer lease ownership only
        // after successful subscription.
        _captureLease = lease;
    }

    private void OnGpuFrameReceived(
    ID3D11Texture2D texture,
    Int32Rect region)
    {
        if (_disposed || IsHidden || _renderer == null )
            return;

        try
        {
            bool presented =
                _renderer.RenderRegion(
                    texture,
                    region);

            if (presented && !_firstFrameReceived)
            {
                _firstFrameReceived = true;

                System.Diagnostics.Debug.WriteLine(
                    "[GPU Pin] First GPU frame rendered.");
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("GpuPinWindow.RenderFrame", ex);
            System.Diagnostics.Debug.WriteLine(
                $"[GPU Pin] Render error: {ex}");

            Dispose();

            return;
        }

        if (_copyImageRequested)
        {
            ProcessCopyImage(
                texture,
                region);
        }
    }

    private void OnSourceClosed()
    {
        Dispose();
    }

    private void OnCaptureFailed(Exception ex)
    {
        AppLogger.Error("GpuPinWindow.Capture", ex);
        System.Diagnostics.Debug.WriteLine(
            $"[GPU Pin] Capture error: {ex}");

        Dispose();
    }

    #endregion

    #region Window Messages

    private IntPtr WindowProc(
    IntPtr hwnd,
    int message,
    IntPtr wParam,
    IntPtr lParam,
    ref bool handled)
    {
        try
        {
            switch (message)
            {
                case WM_NCCALCSIZE:

                    // Remove the standard window frame.
                    handled = true;

                    return IntPtr.Zero;

                case AspectRatioHelper.WM_SIZING:
                    {
                        if (IsAspectRatioLocked)
                        {
                            double scale = DpiHelper.GetScale(hwnd);

                            handled = AspectRatioHelper.Apply(
                                wParam,
                                lParam,
                                AspectRatio,
                                (int)Math.Ceiling(80 * scale),
                                (int)Math.Ceiling(60 * scale));

                            if (handled)
                                return new IntPtr(1);
                        }

                        break;
                    }

                case WM_DPICHANGED:

                    OnDpiChanged(hwnd, wParam);

                    break;

                case WM_NCHITTEST:

                    handled = true;

                    return HitTest(hwnd, lParam);

                case WM_GETMINMAXINFO:
                    {
                        var info =
                            Marshal.PtrToStructure<MINMAXINFO>(
                                lParam);

                        double scale = DpiHelper.GetScale(hwnd);

                        info.MinTrackSize.X =
                            (int)Math.Ceiling(80 * scale);

                        info.MinTrackSize.Y =
                            (int)Math.Ceiling(60 * scale);

                        Marshal.StructureToPtr(
                            info,
                            lParam,
                            false);

                        handled = true;

                        return IntPtr.Zero;
                    }

                case WM_SIZE:

                    ResizeRenderer(hwnd);

                    break;

                case WM_NCRBUTTONUP:

                case WM_RBUTTONUP:

                case WM_CONTEXTMENU:

                    handled = true;

                    ShowContextMenu();

                    return IntPtr.Zero;

                case WM_CLOSE:

                    handled = true;

                    Dispose();

                    return IntPtr.Zero;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("GpuPinWindow.WindowProc", ex);
            System.Diagnostics.Debug.WriteLine(
                $"[GPU Pin] Window error: {ex}");
        }

        return IntPtr.Zero;
    }

    #endregion

    #region Pin Management

    public static void CloseAll()
    {
        foreach (var pin in _activePins.ToArray())
        {
            pin.Dispose();
        }
    }
    public static void UnlockAll()
    {
        foreach (var pin in _activePins.ToArray())
        {
            if (pin.IsClickThrough)
            {
                pin.SetClickThrough(false);
            }
        }
    }

    #endregion

    #region Dispose

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        _copyImageRequested = false;

        StopCopyTimeout();

        _copyTimeoutTimer = null;

        _activePins.Remove(this);

        if (_captureService != null)
        {
            _captureService.SourceClosed -=
                OnSourceClosed;

            _captureService.CaptureFailed -=
                OnCaptureFailed;

            _captureService = null;
        }

        _regionSubscription?.Dispose();

        _regionSubscription = null;

        _renderer?.Dispose();

        _renderer = null;

        _captureLease?.Dispose();

        _captureLease = null;

        if (_source != null)
        {
            _source.RemoveHook(WindowProc);

            _source.Dispose();

            _source = null;
        }

        Closed?.Invoke();

        Closed = null;
        VisibilityChanged = null;

        System.Diagnostics.Debug.WriteLine(
            $"[GPU Pin] Disposed. " +
            $"Active pins: {ActivePinCount}");
    }

    #endregion
    private IntPtr HitTest(
    IntPtr hwnd,
    IntPtr lParam)
    {
        if (!NativeWindowHelper.GetWindowRect(
                hwnd,
                out var rect))
        {
            return new IntPtr(HTCAPTION);
        }

        long position = lParam.ToInt64();

        int x = unchecked(
            (short)(position & 0xFFFF));

        int y = unchecked(
            (short)((position >> 16) & 0xFFFF));

        int border = GetResizeBorder(hwnd);

        bool left = x < rect.Left + border;

        bool right = x >= rect.Right - border;

        bool top = y < rect.Top + border;

        bool bottom = y >= rect.Bottom - border;

        if (top && left)
            return new IntPtr(HTTOPLEFT);

        if (top && right)
            return new IntPtr(HTTOPRIGHT);

        if (bottom && left)
            return new IntPtr(HTBOTTOMLEFT);

        if (bottom && right)
            return new IntPtr(HTBOTTOMRIGHT);

        if (left)
            return new IntPtr(HTLEFT);

        if (right)
            return new IntPtr(HTRIGHT);

        if (top)
            return new IntPtr(HTTOP);

        if (bottom)
            return new IntPtr(HTBOTTOM);

        return new IntPtr(HTCAPTION);
    }

    private void ResizeRenderer(IntPtr hwnd)
    {
        if (_disposed || _renderer == null)
            return;

        if (!NativeWindowHelper.GetClientRect(
                hwnd,
                out var rect))
        {
            return;
        }

        if (rect.Width <= 0 ||
            rect.Height <= 0)
        {
            return;
        }

        _renderer.Resize(
            rect.Width,
            rect.Height);
    }
    public void SetTopmost(bool enabled)
    {
        if (_disposed || _source == null)
            return;

        NativeWindowHelper.SetTopmost(
            _source.Handle,
            enabled);

        _isTopmost = enabled;
    }

    public void ResetSize()
    {
        if (_disposed || _source == null)
            return;

        NativeWindowHelper.Resize(
            _source.Handle,
            Region.Width,
            Region.Height);
    }

    private void ShowContextMenu()
    {
        if (_disposed ||
            _source == null ||
            _isMenuOpen)
        {
            return;
        }

        _isMenuOpen = true;

        try
        {
            uint command =
                NativeContextMenu.Show(
                    _source.Handle,
                    _isTopmost,
                    IsClickThrough,
                    Opacity,
                    IsAspectRatioLocked);

            if (_disposed)
                return;

            switch (command)
            {
                case NativeContextMenu.CMD_TOPMOST:

                    SetTopmost(!_isTopmost);
                    break;

                case NativeContextMenu.CMD_LOCK_ASPECT_RATIO:
                    {
                        SetAspectRatioLocked(
                            !IsAspectRatioLocked);

                        break;
                    }

                case NativeContextMenu.CMD_COPY_IMAGE:

                    RequestCopyImage();

                    break;

                case NativeContextMenu.CMD_CLICK_THROUGH:

                    SetClickThrough(!IsClickThrough);
                    break;

                case NativeContextMenu.CMD_OPACITY_100:

                    SetOpacity(1.0f);
                    break;

                case NativeContextMenu.CMD_OPACITY_80:

                    SetOpacity(0.8f);
                    break;

                case NativeContextMenu.CMD_OPACITY_60:

                    SetOpacity(0.6f);
                    break;

                case NativeContextMenu.CMD_OPACITY_40:

                    SetOpacity(0.4f);
                    break;

                case NativeContextMenu.CMD_OPACITY_20:

                    SetOpacity(0.2f);
                    break;

                case NativeContextMenu.CMD_RESET_SIZE:

                    ResetSize();
                    break;

                case NativeContextMenu.CMD_CLOSE:

                    Dispose();
                    break;
            }
        }
        finally
        {
            _isMenuOpen = false;
        }
    }

    public void SetClickThrough(bool enabled)
    {
        if (_disposed || _source == null)
            return;

        NativeWindowHelper.SetClickThrough(
            _source.Handle,
            enabled);

        IsClickThrough = enabled;

    }

    public void SetOpacity(float opacity)
    {
        if (_disposed || _renderer == null)
            return;

        _renderer.SetOpacity(opacity);
    }
    public void RequestCopyImage()
    {
        if (_disposed || _renderer == null)
            return;

        if (_copyImageRequested)
            return;

        _copyImageRequested = true;

        _captureService?.WakeUp();

        _copyTimeoutTimer ??= new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };

        _copyTimeoutTimer.Tick -= CopyTimeout_Tick;

        _copyTimeoutTimer.Tick += CopyTimeout_Tick;

        _copyTimeoutTimer.Start();

        System.Diagnostics.Debug.WriteLine(
            "[GPU Copy] Waiting for capture frame.");
    }

    private void StopCopyTimeout()
    {
        if (_copyTimeoutTimer == null)
            return;

        _copyTimeoutTimer.Stop();

        _copyTimeoutTimer.Tick -= CopyTimeout_Tick;
    }

    private void CopyTimeout_Tick(
    object? sender,
    EventArgs e)
    {
        StopCopyTimeout();

        if (_disposed || !_copyImageRequested)
            return;

        _copyImageRequested = false;

        System.Diagnostics.Debug.WriteLine(
            "[GPU Copy] No new capture frame.");

        System.Windows.MessageBox.Show(
            "No new capture frame is available. " +
            "Please update the source window and try again.",
            "ScreenPin");
    }

    private void ProcessCopyImage(
    ID3D11Texture2D texture,
    Int32Rect region)
    {
        if (!_copyImageRequested)
            return;

        _copyImageRequested = false;

        StopCopyTimeout();

        try
        {
            var bitmap =
                GpuImageCopyService.CopyRegion(
                    texture,
                    region);

            Clipboard.SetImage(bitmap);

            System.Diagnostics.Debug.WriteLine(
                "[GPU Copy] Image copied to clipboard.");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"[GPU Copy] Error: {ex}");

            System.Windows.MessageBox.Show(
                ex.Message,
                "Copy Image Error");
        }
    }

    private int GetResizeBorder(IntPtr hwnd)
    {
        double scale = DpiHelper.GetScale(hwnd);

        return Math.Max(
            1,
            (int)Math.Round(RESIZE_BORDER * scale));
    }

    private void OnDpiChanged(
    IntPtr hwnd,
    IntPtr wParam)
    {
        int dpi = (int)(
            wParam.ToInt64() & 0xFFFF);

        System.Diagnostics.Debug.WriteLine(
            $"[DPI] GPU Pin DPI changed: {dpi}");

        _source?.Dispatcher.BeginInvoke(
            DispatcherPriority.Loaded,
            new Action(() =>
            {
                if (_disposed || _source == null)
                    return;

                if (_source.Handle != hwnd)
                    return;

                ResizeRenderer(hwnd);
            }));
    }

    public void SetVisibility(bool visible)
    {
        if (_disposed || _source == null)
            return;

        if (IsHidden == !visible)
            return;

        if (visible)
        {
            NativeWindowHelper
                .ShowWindowWithoutActivation(
                    _source.Handle);

            IsHidden = false;

            _regionSubscription?.Resume();
        }
        else
        {
            _regionSubscription?.Pause();

            NativeWindowHelper.HideWindow(
                _source.Handle);

            IsHidden = true;
        }

        VisibilityChanged?.Invoke();

    }

    public void SetAspectRatioLocked(bool locked)
    {
        if (_disposed)
            return;

        IsAspectRatioLocked = locked;

    }
    public void SubmitFrame(
    ID3D11Texture2D texture)
    {
        if (_disposed ||
            IsHidden ||
            _renderer == null)
        {
            return;
        }

        _source!.Dispatcher.VerifyAccess();

        OnGpuFrameReceived(
            texture,
            Region);
    }
}
