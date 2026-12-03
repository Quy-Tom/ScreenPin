using ScreenPin.Native;
using ScreenPin.Services;
using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Clipboard = System.Windows.Clipboard;
using MenuItem = System.Windows.Controls.MenuItem;
using MouseButtonEventArgs =
    System.Windows.Input.MouseButtonEventArgs;

namespace ScreenPin.Views;

public partial class PinWindow : Window
{
    private BitmapSource _image;

    private readonly double _originalWidth;

    private readonly double _originalHeight;

    private CaptureSessionManager.CaptureLease? _captureLease;

    private LiveCaptureService? _liveCaptureService;

    private IPausableSubscription? _regionSubscription;

    public bool IsClickThrough { get; private set; }

    public bool IsLivePin => _captureLease != null;

    private HwndSource? _resizeSource;

    public bool IsAspectRatioLocked
    {
        get;
        private set;
    } = true;

    public double AspectRatio =>
        (double)_originalWidth /
        _originalHeight;

    public PinWindow(
    BitmapSource image,
    Int32Rect region)
    {
        InitializeComponent();

        _image = image;

        _originalWidth = region.Width;

        _originalHeight = region.Height;

        PinnedImage.Source = image;

        Width = _originalWidth;

        Height = _originalHeight;

        Left = region.X;

        Top = region.Y;

        SourceInitialized += PinWindow_SourceInitialized;

        IsVisibleChanged += PinWindow_IsVisibleChanged;

        Closed += PinWindow_Closed;
    }

    #region Live Pin

    public void AttachLiveCapture(
        CaptureSessionManager.CaptureLease lease,
        Int32Rect region)
    {
        if (_captureLease != null)
        {
            throw new InvalidOperationException(
                "Live capture is already attached.");
        }

        if (lease.IsClosed)
        {
            throw new InvalidOperationException(
                "Capture session is closed.");
        }

        var service = lease.Service;

        var subscription =
            service.SubscribeRegion(
                region,
                UpdateImage);

        _captureLease = lease;

        _liveCaptureService = service;

        _regionSubscription = subscription;

        if (!IsVisible)
        {
            _regionSubscription.Pause();
        }

        _liveCaptureService.SourceClosed +=
            OnLiveSourceClosed;

        _liveCaptureService.CaptureFailed +=
            OnLiveCaptureFailed;

        Title = "ScreenPin - Live Pin";
    }

    public void UpdateImage(BitmapSource image)
    {
        if (!IsVisible)
            return;

        _image = image;

        PinnedImage.Source = image;
    }

    private void OnLiveSourceClosed()
    {
        Close();
    }

    private void OnLiveCaptureFailed(Exception ex)
    {
        System.Diagnostics.Debug.WriteLine(ex);

        Close();
    }

    private void PinWindow_Closed(
    object? sender,
    EventArgs e)
    {
        SourceInitialized -= PinWindow_SourceInitialized;

        IsVisibleChanged -= PinWindow_IsVisibleChanged;

        if (_resizeSource != null)
        {
            if (!_resizeSource.IsDisposed)
            {
                _resizeSource.RemoveHook(ResizeWindowProc);
            }

            _resizeSource = null;
        }

        if (_liveCaptureService != null)
        {
            _liveCaptureService.SourceClosed -=
                OnLiveSourceClosed;

            _liveCaptureService.CaptureFailed -=
                OnLiveCaptureFailed;

            _liveCaptureService = null;
        }

        _regionSubscription?.Dispose();

        _regionSubscription = null;

        _captureLease?.Dispose();

        _captureLease = null;
    }

    #endregion

    private void PinWindow_IsVisibleChanged(
    object sender,
    DependencyPropertyChangedEventArgs e)
    {
        if (_regionSubscription == null)
            return;

        if (IsVisible)
        {
            _regionSubscription.Resume();
        }
        else
        {
            _regionSubscription.Pause();
        }

        System.Diagnostics.Debug.WriteLine(
            $"[CPU Pin] Suspended: {!IsVisible}");
    }

    #region Aspect Ratio

    private void PinWindow_SourceInitialized(
        object? sender,
        EventArgs e)
    {
        SourceInitialized -= PinWindow_SourceInitialized;

        var hwnd = new WindowInteropHelper(this).Handle;

        _resizeSource = HwndSource.FromHwnd(hwnd);

        _resizeSource?.AddHook(ResizeWindowProc);
    }

    private IntPtr ResizeWindowProc(
        IntPtr hwnd,
        int msg,
        IntPtr wParam,
        IntPtr lParam,
        ref bool handled)
    {
        if (msg == AspectRatioHelper.WM_SIZING &&
            IsAspectRatioLocked)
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

        return IntPtr.Zero;
    }

    public void SetAspectRatioLocked(bool locked)
    {
        IsAspectRatioLocked = locked;

        AspectRatioMenuItem.IsChecked = locked;

        System.Diagnostics.Debug.WriteLine(
            $"[CPU Pin] Aspect ratio locked: {locked}");
    }

    private void AspectRatio_Click(
        object sender,
        RoutedEventArgs e)
    {
        SetAspectRatioLocked(
            AspectRatioMenuItem.IsChecked);
    }

    #endregion

    #region Window Controls

    private void Window_MouseLeftButtonDown(
    object sender,
    MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed)
            return;

        var position = e.GetPosition(this);

        const double resizeBorder = 6;

        bool isResizeArea =
            position.X <= resizeBorder ||
            position.Y <= resizeBorder ||
            position.X >= ActualWidth - resizeBorder ||
            position.Y >= ActualHeight - resizeBorder;

        if (isResizeArea)
            return;

        DragMove();
    }

    private void Topmost_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is MenuItem menuItem)
        {
            Topmost = menuItem.IsChecked;
        }
    }

    private void Opacity_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is MenuItem menuItem &&
            double.TryParse(
                menuItem.Tag?.ToString(),
                out double value))
        {
            Opacity = value / 100;
        }
    }

    private void CopyImage_Click(
        object sender,
        RoutedEventArgs e)
    {
        Clipboard.SetImage(_image);
    }

    private void ResetSize_Click(
        object sender,
        RoutedEventArgs e)
    {
        Width = _originalWidth;

        Height = _originalHeight;
    }

    private void Close_Click(
        object sender,
        RoutedEventArgs e)
    {
        Close();
    }

    #endregion

    #region Click Through

    public void SetClickThrough(bool enabled)
    {
        WindowHelper.SetClickThrough(this, enabled);

        IsClickThrough = enabled;

        ClickThroughMenuItem.IsChecked = enabled;
    }

    private void ClickThrough_Click(
        object sender,
        RoutedEventArgs e)
    {
        SetClickThrough(
            ClickThroughMenuItem.IsChecked);
    }

    #endregion
}