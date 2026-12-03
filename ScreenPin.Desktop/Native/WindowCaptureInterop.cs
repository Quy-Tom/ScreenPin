using System;
using System.Runtime.InteropServices;
using Windows.Graphics.Capture;
using WinRT;

namespace ScreenPin.Native;

public static class WindowCaptureInterop
{
    [ComImport]
    [Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IGraphicsCaptureItemInterop
    {
        IntPtr CreateForWindow(
            IntPtr window,
            ref Guid iid);

        IntPtr CreateForMonitor(
            IntPtr monitor,
            ref Guid iid);
    }

    private static readonly Guid CaptureItemGuid =
        new("79C3F95B-31F7-4EC2-A464-632EF5D30760");

    [DllImport("user32.dll")]
    private static extern bool IsWindow(
        IntPtr hWnd);

    public static GraphicsCaptureItem CreateForWindow(
        IntPtr handle)
    {
        if (handle == IntPtr.Zero ||
            !IsWindow(handle))
        {
            throw new InvalidOperationException(
                "The selected window is no longer available.");
        }

        if (!GraphicsCaptureSession.IsSupported())
        {
            throw new NotSupportedException(
                "Windows Graphics Capture is not supported.");
        }

        var interop = GraphicsCaptureItem.As<
            IGraphicsCaptureItemInterop>();

        Guid iid = CaptureItemGuid;

        IntPtr pointer = interop.CreateForWindow(
            handle,
            ref iid);

        try
        {
            return MarshalInterface<GraphicsCaptureItem>
                .FromAbi(pointer);
        }
        finally
        {
            if (pointer != IntPtr.Zero)
            {
                Marshal.Release(pointer);
            }
        }
    }
}