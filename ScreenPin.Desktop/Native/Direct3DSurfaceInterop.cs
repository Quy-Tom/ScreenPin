using System;
using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace ScreenPin.Native;

public static class Direct3DSurfaceInterop
{
    [ComImport]
    [Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDirect3DDxgiInterfaceAccess
    {
        [PreserveSig]
        int GetInterface(
            ref Guid iid,
            out IntPtr pointer);
    }

    public static ID3D11Texture2D GetTexture(
        IDirect3DSurface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);

        var access =
            surface.As<IDirect3DDxgiInterfaceAccess>();

        Guid iid = typeof(ID3D11Texture2D).GUID;

        int result = access.GetInterface(
            ref iid,
            out IntPtr pointer);

        Marshal.ThrowExceptionForHR(result);

        if (pointer == IntPtr.Zero)
        {
            throw new InvalidOperationException(
                "Cannot access Direct3D texture.");
        }

        try
        {
            return new ID3D11Texture2D(pointer);
        }
        catch
        {
            Marshal.Release(pointer);

            throw;
        }
    }

    public static ID3D11Device GetDevice(
    IDirect3DDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        var access =
            device.As<IDirect3DDxgiInterfaceAccess>();

        Guid iid = typeof(ID3D11Device).GUID;

        int result = access.GetInterface(
            ref iid,
            out IntPtr pointer);

        Marshal.ThrowExceptionForHR(result);

        if (pointer == IntPtr.Zero)
        {
            throw new InvalidOperationException(
                "Cannot access native Direct3D device.");
        }

        try
        {
            return new ID3D11Device(pointer);
        }
        catch
        {
            Marshal.Release(pointer);

            throw;
        }
    }
}