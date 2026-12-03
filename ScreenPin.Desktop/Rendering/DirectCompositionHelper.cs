using System;
using System.Runtime.InteropServices;

using Vortice.DXGI;

using ScreenPin.Native;

namespace ScreenPin.Rendering;

public static unsafe class DirectCompositionHelper
{
    private static readonly Guid CompositionDeviceGuid =
        new("C37EA93A-E7AA-450D-B16F-9746CB0407F3");

    [StructLayout(LayoutKind.Sequential)]
    private struct Matrix3x2
    {
        public float M11;
        public float M12;
        public float M21;
        public float M22;
        public float M31;
        public float M32;
    }

    [DllImport("dcomp.dll", ExactSpelling = true)]
    private static extern int DCompositionCreateDevice(
        IntPtr renderingDevice,
        ref Guid iid,
        out IntPtr compositionDevice);

    public static IntPtr CreateDevice(
        IDXGIDevice dxgiDevice)
    {
        Guid iid = CompositionDeviceGuid;

        int result = DCompositionCreateDevice(
            dxgiDevice.NativePointer,
            ref iid,
            out IntPtr pointer);

        Marshal.ThrowExceptionForHR(result);

        return pointer;
    }

    private static void* GetMethod(
        IntPtr instance,
        int index)
    {
        if (instance == IntPtr.Zero)
            throw new ArgumentNullException(
                nameof(instance));

        return (*(void***)instance)[index];
    }

    public static IntPtr CreateTarget(
        IntPtr device,
        IntPtr hwnd)
    {
        IntPtr target = IntPtr.Zero;

        var method =
            (delegate* unmanaged[Stdcall]<
                IntPtr,
                IntPtr,
                int,
                IntPtr*,
                int>)GetMethod(device, 6);

        int result = method(
            device,
            hwnd,
            1,
            &target);

        Marshal.ThrowExceptionForHR(result);

        return target;
    }

    public static IntPtr CreateVisual(
        IntPtr device)
    {
        IntPtr visual = IntPtr.Zero;

        var method =
            (delegate* unmanaged[Stdcall]<
                IntPtr,
                IntPtr*,
                int>)GetMethod(device, 7);

        int result = method(
            device,
            &visual);

        Marshal.ThrowExceptionForHR(result);

        return visual;
    }

    public static void SetContent(
        IntPtr visual,
        IntPtr content)
    {
        var method =
            (delegate* unmanaged[Stdcall]<
                IntPtr,
                IntPtr,
                int>)GetMethod(visual, 15);

        Marshal.ThrowExceptionForHR(
            method(visual, content));
    }

    public static void SetRoot(
        IntPtr target,
        IntPtr visual)
    {
        var method =
            (delegate* unmanaged[Stdcall]<
                IntPtr,
                IntPtr,
                int>)GetMethod(target, 3);

        Marshal.ThrowExceptionForHR(
            method(target, visual));
    }

    public static void Commit(
        IntPtr device)
    {
        var method =
            (delegate* unmanaged[Stdcall]<
                IntPtr,
                int>)GetMethod(device, 3);

        Marshal.ThrowExceptionForHR(
            method(device));
    }

    public static void Release(
        ref IntPtr pointer)
    {
        if (pointer == IntPtr.Zero)
            return;

        Marshal.Release(pointer);

        pointer = IntPtr.Zero;
    }

    public static void SetScale(
    IntPtr visual,
    float scaleX,
    float scaleY,
    float offsetX = 0,
    float offsetY = 0)
    {
        var matrix = new Matrix3x2
        {
            M11 = scaleX,
            M12 = 0,

            M21 = 0,
            M22 = scaleY,

            M31 = offsetX,
            M32 = offsetY
        };

        var method =
            (delegate* unmanaged[Stdcall]<
                IntPtr,
                Matrix3x2*,
                int>)GetMethod(visual, 8);

        Marshal.ThrowExceptionForHR(
            method(visual, &matrix));
    }
}
