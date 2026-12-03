using ScreenPin.Models;
using ScreenPin.Rendering;
using ScreenPin.Services;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MessageBox = System.Windows.MessageBox;
using MouseButtonEventArgs =
    System.Windows.Input.MouseButtonEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;

namespace ScreenPin.Views;

public partial class LivePreviewWindow : Window
{
    private readonly CaptureSource _source;

    private CaptureSessionManager.CaptureLease? _captureLease;

    private LiveCaptureService? _captureService;

    private BitmapSource? _currentFrame;

    private Point _startPoint;

    private bool _isSelecting;

    private bool _previewRegistered;

    public LivePreviewWindow(CaptureSource source)
    {
        InitializeComponent();

        _source = source;

        Title = $"Select Live Region - {source.Title}";

        Loaded += LivePreviewWindow_Loaded;

        Closed += LivePreviewWindow_Closed;
    }

    #region Capture

    private void LivePreviewWindow_Loaded(
    object sender,
    RoutedEventArgs e)
    {
        Loaded -= LivePreviewWindow_Loaded;

        try
        {
            _captureLease =
                CaptureSessionManager.Instance
                    .Acquire(_source);

            _captureService =
                _captureLease.Service;

            _captureService.FrameReceived +=
                OnFrameReceived;

            _captureService.SourceClosed +=
                OnSourceClosed;

            _captureService.CaptureFailed +=
                OnCaptureFailed;

            _captureService.BeginPreview();

            _previewRegistered = true;

            if (_captureLease.LatestFrame is BitmapSource frame)
            {
                OnFrameReceived(frame);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message);

            Close();
        }
    }

    private void OnFrameReceived(BitmapSource bitmap)
    {
        // Hủy vùng đang chọn nếu kích thước nguồn thay đổi.
        if (_isSelecting &&
            _currentFrame != null &&
            (_currentFrame.PixelWidth != bitmap.PixelWidth ||
             _currentFrame.PixelHeight != bitmap.PixelHeight))
        {
            _isSelecting = false;

            SelectionCanvas.ReleaseMouseCapture();

            SelectionRectangle.Visibility =
                Visibility.Collapsed;
        }

        _currentFrame = bitmap;

        LiveImage.Source = bitmap;
    }

    private void OnSourceClosed()
    {
        Close();
    }

    private void OnCaptureFailed(Exception ex)
    {
        System.Diagnostics.Debug.WriteLine(ex);

        Close();
    }

    #endregion

    #region Region Selection

    private Rect GetImageBounds()
    {
        if (_currentFrame == null)
            return Rect.Empty;

        double canvasWidth =
            SelectionCanvas.ActualWidth;

        double canvasHeight =
            SelectionCanvas.ActualHeight;

        if (canvasWidth <= 0 || canvasHeight <= 0)
            return Rect.Empty;

        double scale = Math.Min(
            canvasWidth / _currentFrame.PixelWidth,
            canvasHeight / _currentFrame.PixelHeight);

        double width =
            _currentFrame.PixelWidth * scale;

        double height =
            _currentFrame.PixelHeight * scale;

        return new Rect(
            (canvasWidth - width) / 2,
            (canvasHeight - height) / 2,
            width,
            height);
    }

    private Point ClampPoint(Point point)
    {
        var bounds = GetImageBounds();

        if (bounds.IsEmpty)
            return point;

        return new Point(
            Math.Clamp(
                point.X,
                bounds.Left,
                bounds.Right),

            Math.Clamp(
                point.Y,
                bounds.Top,
                bounds.Bottom));
    }

    private void Selection_MouseDown(
        object sender,
        MouseButtonEventArgs e)
    {
        if (_currentFrame == null)
            return;

        var point =
            e.GetPosition(SelectionCanvas);

        if (!GetImageBounds().Contains(point))
            return;

        _startPoint = point;

        _isSelecting = true;

        SelectionCanvas.CaptureMouse();

        SelectionRectangle.Visibility =
            Visibility.Visible;

        DrawSelection(_startPoint);
    }

    private void Selection_MouseMove(
        object sender,
        MouseEventArgs e)
    {
        if (!_isSelecting)
            return;

        DrawSelection(
            ClampPoint(
                e.GetPosition(SelectionCanvas)));
    }

    private void DrawSelection(Point endPoint)
    {
        double x = Math.Min(
            _startPoint.X, endPoint.X);

        double y = Math.Min(
            _startPoint.Y, endPoint.Y);

        double width = Math.Abs(
            endPoint.X - _startPoint.X);

        double height = Math.Abs(
            endPoint.Y - _startPoint.Y);

        Canvas.SetLeft(SelectionRectangle, x);

        Canvas.SetTop(SelectionRectangle, y);

        SelectionRectangle.Width = width;

        SelectionRectangle.Height = height;
    }

    private void Selection_MouseUp(
        object sender,
        MouseButtonEventArgs e)
    {
        if (!_isSelecting ||
            _currentFrame == null)
        {
            return;
        }

        var endPoint = ClampPoint(
            e.GetPosition(SelectionCanvas));

        _isSelecting = false;

        SelectionCanvas.ReleaseMouseCapture();

        var bounds = GetImageBounds();

        if (bounds.IsEmpty)
            return;

        double left = Math.Min(
            _startPoint.X, endPoint.X);

        double top = Math.Min(
            _startPoint.Y, endPoint.Y);

        double right = Math.Max(
            _startPoint.X, endPoint.X);

        double bottom = Math.Max(
            _startPoint.Y, endPoint.Y);

        double scaleX =
            _currentFrame.PixelWidth / bounds.Width;

        double scaleY =
            _currentFrame.PixelHeight / bounds.Height;

        int x1 = Math.Clamp(
            (int)((left - bounds.Left) * scaleX),
            0,
            _currentFrame.PixelWidth);

        int y1 = Math.Clamp(
            (int)((top - bounds.Top) * scaleY),
            0,
            _currentFrame.PixelHeight);

        int x2 = Math.Clamp(
            (int)Math.Ceiling(
                (right - bounds.Left) * scaleX),
            0,
            _currentFrame.PixelWidth);

        int y2 = Math.Clamp(
            (int)Math.Ceiling(
                (bottom - bounds.Top) * scaleY),
            0,
            _currentFrame.PixelHeight);

        int width = x2 - x1;

        int height = y2 - y1;

        if (width < 10 || height < 10)
        {
            SelectionRectangle.Visibility =
                Visibility.Collapsed;

            return;
        }

        CreateLivePin(
            new Int32Rect(
                x1,
                y1,
                width,
                height));
    }

    #endregion

    #region Create Pin

    private void CreateLivePin(Int32Rect region)
    {
        if (_currentFrame == null ||
            _captureLease == null ||
            _captureLease.IsClosed)
        {
            return;
        }

        try
        {
            var rendererMode =
                LivePinFactory.Create(
                    _source,
                    _currentFrame,
                    region,
                    LivePinFactory.DefaultMode);

            System.Diagnostics.Debug.WriteLine(
                $"[Live Pin] Renderer: {rendererMode}");

            Close();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"[Live Pin] Creation failed: {ex}");

            System.Windows.MessageBox.Show(
                ex.ToString(),
                "Live Pin Error");

            Close();
        }
    }

    private void PinEntireWindow_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_currentFrame == null)
            return;

        CreateLivePin(
            new Int32Rect(
                0,
                0,
                _currentFrame.PixelWidth,
                _currentFrame.PixelHeight));
    }

    #endregion

    #region Window Lifecycle

    private void Cancel_Click(
        object sender,
        RoutedEventArgs e)
    {
        Close();
    }

    private void Window_KeyDown(
        object sender,
        KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }

    private void LivePreviewWindow_Closed(
    object? sender,
    EventArgs e)
    {
        if (_captureService != null)
        {
            _captureService.FrameReceived -=
                OnFrameReceived;

            _captureService.SourceClosed -=
                OnSourceClosed;

            _captureService.CaptureFailed -=
                OnCaptureFailed;

            if (_previewRegistered)
            {
                _captureService.EndPreview();

                _previewRegistered = false;
            }

            _captureService = null;
        }

        _captureLease?.Dispose();

        _captureLease = null;

        _currentFrame = null;

        LiveImage.Source = null;
    }

    #endregion
}