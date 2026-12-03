using System;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace ScreenPin.Native;

public static class Direct3DHelper
{
    [DllImport("d3d11.dll")]
    private static extern int
        CreateDirect3D11DeviceFromDXGIDevice(
            IntPtr dxgiDevice,
            out IntPtr graphicsDevice);

    public static IDirect3DDevice CreateDevice()
    {
        using var d3dDevice = D3D11.D3D11CreateDevice(
            DriverType.Hardware,
            DeviceCreationFlags.BgraSupport,
            FeatureLevel.Level_11_0);

        using var dxgiDevice =
            d3dDevice.QueryInterface<IDXGIDevice>();

        int result = CreateDirect3D11DeviceFromDXGIDevice(
            dxgiDevice.NativePointer,
            out IntPtr graphicsDevice);

        Marshal.ThrowExceptionForHR(result);

        try
        {
            return MarshalInterface<IDirect3DDevice>
                .FromAbi(graphicsDevice);
        }
        finally
        {
            Marshal.Release(graphicsDevice);
        }
    }
}