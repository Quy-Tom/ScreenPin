
using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using ScreenPin.Native;

using Point = System.Windows.Point;
using Rect = System.Windows.Rect;
using Size = System.Windows.Size;

using MouseEventArgs =
    System.Windows.Input.MouseEventArgs;

using MouseButtonEventArgs =
    System.Windows.Input.MouseButtonEventArgs;

using KeyEventArgs =
    System.Windows.Input.KeyEventArgs;

namespace ScreenPin.Views;

public partial class SelectionWindow : Window
{
    private Point _startPixel;

    private bool _isSelecting;

    public Int32Rect SelectedRegion
    {
        get;
        private set;
    }

    public SelectionWindow()
    {
        InitializeComponent();

        SourceInitialized +=
            SelectionWindow_SourceInitialized;

        Loaded += SelectionWindow_Loaded;
    }

    #region Window initialization

    private void SelectionWindow_SourceInitialized(
        object? sender,
        EventArgs e)
    {
        ApplyVirtualDesktopBounds();
    }

    private void SelectionWindow_Loaded(
        object sender,
        RoutedEventArgs e)
    {
        ApplyVirtualDesktopBounds();

        UpdateDesktopGeometry();

        Activate();

        Focus();
    }

    private void ApplyVirtualDesktopBounds()
    {
        IntPtr hwnd =
            new WindowInteropHelper(this).Handle;

        if (hwnd == IntPtr.Zero)
            return;

        Int32Rect bounds =
            VirtualDesktopHelper.GetBounds();

        NativeWindowHelper.SetBounds(
            hwnd,
            bounds.X,
            bounds.Y,
            bounds.Width,
            bounds.Height);

        Debug.WriteLine(
            $"[Desktop] Monitors: " +
            $"{VirtualDesktopHelper.MonitorCount}");

        Debug.WriteLine(
            $"[Desktop] Bounds: {bounds}");
    }

    private void Canvas_SizeChanged(
        object sender,
        SizeChangedEventArgs e)
    {
        UpdateDesktopGeometry();

        if (_isSelecting)
        {
            UpdateSelectionRectangle(
                CursorHelper.GetPosition());
        }
    }

    private void UpdateDesktopGeometry()
    {
        if (DesktopGeometry == null ||
            SelectionCanvas == null)
        {
            return;
        }

        DesktopGeometry.Rect = new Rect(
            0,
            0,
            SelectionCanvas.ActualWidth,
            SelectionCanvas.ActualHeight);
    }

    #endregion

    #region Mouse selection

    private void Canvas_MouseLeftButtonDown(
        object sender,
        MouseButtonEventArgs e)
    {
        if (_isSelecting)
            return;

        _startPixel =
            CursorHelper.GetPosition();

        _isSelecting =
            SelectionCanvas.CaptureMouse();

        if (!_isSelecting)
            return;

        InstructionPanel.Visibility =
            Visibility.Collapsed;

        SelectionRectangle.Visibility =
            Visibility.Visible;

        UpdateSelectionRectangle(
            _startPixel);

        e.Handled = true;
    }

    private void Canvas_MouseMove(
        object sender,
        MouseEventArgs e)
    {
        if (!_isSelecting)
            return;

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            ResetSelection();

            return;
        }

        Point currentPixel =
            CursorHelper.GetPosition();

        UpdateSelectionRectangle(
            currentPixel);
    }

    private void Canvas_MouseLeftButtonUp(
        object sender,
        MouseButtonEventArgs e)
    {
        if (!_isSelecting)
            return;

        Point endPixel =
            CursorHelper.GetPosition();

        _isSelecting = false;

        SelectionCanvas.ReleaseMouseCapture();

        Int32Rect region =
            CreateCaptureRegion(
                _startPixel,
                endPixel);

        region =
            VirtualDesktopHelper.ClampRegion(
                region);

        if (region.Width < 5 ||
            region.Height < 5)
        {
            ResetSelection();

            return;
        }

        SelectedRegion = region;

        Debug.WriteLine(
            $"[Capture] Selected region: " +
            $"{SelectedRegion}");

        e.Handled = true;

        DialogResult = true;
    }

    private void Canvas_LostMouseCapture(
        object sender,
        MouseEventArgs e)
    {
        if (_isSelecting)
        {
            ResetSelection();
        }
    }

    #endregion

    #region Selection rendering

    private void UpdateSelectionRectangle(
        Point currentPixel)
    {
        // Calculate the actual capture region
        // using physical screen coordinates.

        Int32Rect region =
            CreateCaptureRegion(
                _startPixel,
                currentPixel);

        region =
            VirtualDesktopHelper.ClampRegion(
                region);

        // Convert physical pixels to WPF DIPs.

        Point startDip =
            SelectionCanvas.PointFromScreen(
                new Point(
                    region.X,
                    region.Y));

        Point endDip =
            SelectionCanvas.PointFromScreen(
                new Point(
                    region.X + region.Width,
                    region.Y + region.Height));

        double x = Math.Min(
            startDip.X,
            endDip.X);

        double y = Math.Min(
            startDip.Y,
            endDip.Y);

        double width = Math.Abs(
            endDip.X - startDip.X);

        double height = Math.Abs(
            endDip.Y - startDip.Y);

        Rect selection = new Rect(
            x,
            y,
            width,
            height);

        // Cut a transparent hole in the overlay.

        SelectionGeometry.Rect = selection;

        // Draw the selection border.

        Canvas.SetLeft(
            SelectionRectangle,
            x);

        Canvas.SetTop(
            SelectionRectangle,
            y);

        SelectionRectangle.Width = width;

        SelectionRectangle.Height = height;

        SelectionRectangle.Visibility =
            Visibility.Visible;

        // Display actual physical pixel dimensions.

        UpdateSizeBadge(
            region,
            selection);
    }

    private void UpdateSizeBadge(
        Int32Rect region,
        Rect selection)
    {
        if (region.Width <= 0 ||
            region.Height <= 0)
        {
            SizeBadge.Visibility =
                Visibility.Collapsed;

            return;
        }

        SizeText.Text =
            $"{region.Width} × {region.Height} px";

        SizeBadge.Visibility =
            Visibility.Visible;

        SizeBadge.Measure(
            new Size(
                double.PositiveInfinity,
                double.PositiveInfinity));

        double badgeWidth =
            SizeBadge.DesiredSize.Width;

        double badgeHeight =
            SizeBadge.DesiredSize.Height;

        const double spacing = 8;

        double x = selection.Left;

        double y =
            selection.Bottom + spacing;

        // Move the badge above the selection
        // if there is not enough space below.

        if (y + badgeHeight >
            SelectionCanvas.ActualHeight)
        {
            y = selection.Top
                - badgeHeight
                - spacing;
        }

        // Keep the badge inside the overlay.

        x = Math.Clamp(
            x,
            0,
            Math.Max(
                0,
                SelectionCanvas.ActualWidth
                    - badgeWidth));

        y = Math.Clamp(
            y,
            0,
            Math.Max(
                0,
                SelectionCanvas.ActualHeight
                    - badgeHeight));

        Canvas.SetLeft(SizeBadge, x);

        Canvas.SetTop(SizeBadge, y);
    }

    private void ResetSelection()
    {
        _isSelecting = false;

        if (SelectionCanvas.IsMouseCaptured)
        {
            SelectionCanvas.ReleaseMouseCapture();
        }

        SelectionGeometry.Rect =
            new Rect(0, 0, 0, 0);

        SelectionRectangle.Visibility =
            Visibility.Collapsed;

        SizeBadge.Visibility =
            Visibility.Collapsed;

        InstructionPanel.Visibility =
            Visibility.Visible;
    }

    #endregion

    #region Capture region

    private static Int32Rect CreateCaptureRegion(
        Point start,
        Point end)
    {
        int left = (int)Math.Floor(
            Math.Min(start.X, end.X));

        int top = (int)Math.Floor(
            Math.Min(start.Y, end.Y));

        int right = (int)Math.Ceiling(
            Math.Max(start.X, end.X));

        int bottom = (int)Math.Ceiling(
            Math.Max(start.Y, end.Y));

        return new Int32Rect(
            left,
            top,
            right - left,
            bottom - top);
    }

    #endregion

    #region Keyboard

    private void Window_KeyDown(
        object sender,
        KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;

        _isSelecting = false;

        if (SelectionCanvas.IsMouseCaptured)
        {
            SelectionCanvas.ReleaseMouseCapture();
        }

        e.Handled = true;

        DialogResult = false;
    }

    #endregion
}
