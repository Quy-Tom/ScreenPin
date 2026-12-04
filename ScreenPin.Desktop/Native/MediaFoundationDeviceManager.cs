using System;
using System.Runtime.InteropServices;
using Vortice.Direct3D11;

namespace ScreenPin.Native;

public sealed class MediaFoundationDeviceManager
    : IDisposable
{
    private IntPtr _manager;

    private uint _resetToken;

    private bool _disposed;

    [DllImport("mfplat.dll", ExactSpelling = true)]
    private static extern int MFCreateDXGIDeviceManager(
        out uint resetToken,
        out IntPtr deviceManager);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ResetDeviceDelegate(
        IntPtr self,
        IntPtr device,
        uint resetToken);

    public IntPtr NativePointer
    {
        get
        {
            ObjectDisposedException.ThrowIf(
                _disposed,
                this);

            return _manager;
        }
    }

    public MediaFoundationDeviceManager(
        ID3D11Device device)
    {
        ArgumentNullException.ThrowIfNull(device);

        try
        {
            int hr = MFCreateDXGIDeviceManager(
                out _resetToken,
                out _manager);

            Marshal.ThrowExceptionForHR(hr);

            if (_manager == IntPtr.Zero)
            {
                throw new InvalidOperationException(
                    "Cannot create DXGI Device Manager.");
            }

            ResetDevice(device);

            System.Diagnostics.Debug.WriteLine(
                "[MediaFoundation] " +
                "DXGI Device Manager initialized.");
        }
        catch
        {
            Dispose();

            throw;
        }
    }

    private void ResetDevice(ID3D11Device device)
    {
        IntPtr vtable =
            Marshal.ReadIntPtr(_manager);

        // IMFDXGIDeviceManager::ResetDevice
        // IUnknown: slots 0 - 2
        // ResetDevice: slot 7
        IntPtr methodPointer =
            Marshal.ReadIntPtr(
                vtable,
                7 * IntPtr.Size);

        var resetDevice =
            Marshal.GetDelegateForFunctionPointer
                <ResetDeviceDelegate>(
                    methodPointer);

        int hr = resetDevice(
            _manager,
            device.NativePointer,
            _resetToken);

        Marshal.ThrowExceptionForHR(hr);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        if (_manager != IntPtr.Zero)
        {
            Marshal.Release(_manager);

            _manager = IntPtr.Zero;
        }
    }
}