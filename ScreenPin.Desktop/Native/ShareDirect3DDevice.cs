using System;
using System.Windows.Threading;
using Windows.Graphics.DirectX.Direct3D11;

namespace ScreenPin.Native;

public static class SharedDirect3DDevice
{
    private static readonly Dispatcher _dispatcher =
        Dispatcher.CurrentDispatcher;

    private static IDirect3DDevice? _device;

    private static int _referenceCount;

    public static int ReferenceCount => _referenceCount;

    public static DeviceLease Acquire()
    {
        _dispatcher.VerifyAccess();

        if (_device == null)
        {
            _device = Direct3DHelper.CreateDevice();

            System.Diagnostics.Debug.WriteLine(
                "[GPU] Shared Direct3D Device created.");
        }

        _referenceCount++;

        System.Diagnostics.Debug.WriteLine(
            $"[GPU] Acquire device. References: {_referenceCount}");

        return new DeviceLease(_device);
    }

    private static void Release()
    {
        _dispatcher.VerifyAccess();

        if (_referenceCount <= 0)
            return;

        _referenceCount--;

        System.Diagnostics.Debug.WriteLine(
            $"[GPU] Release device. References: {_referenceCount}");

        if (_referenceCount == 0)
        {
            _device?.Dispose();

            _device = null;

            System.Diagnostics.Debug.WriteLine(
                "[GPU] Shared Direct3D Device disposed.");
        }
    }

    public sealed class DeviceLease : IDisposable
    {
        private IDirect3DDevice? _device;

        internal DeviceLease(IDirect3DDevice device)
        {
            _device = device;
        }

        public IDirect3DDevice Device =>
            _device ?? throw new ObjectDisposedException(
                nameof(DeviceLease));

        public void Dispose()
        {
            _dispatcher.VerifyAccess();

            if (_device == null)
                return;

            _device = null;

            Release();
        }
    }
}