using System;
using System.Runtime.InteropServices;
using System.Threading;

using ScreenPin.Native;

namespace ScreenPin.Services;

public static class MediaFoundationRuntime
{
    private static readonly object SyncRoot = new();

    private static int _referenceCount;

    public static IDisposable Acquire()
    {
        lock (SyncRoot)
        {
            if (_referenceCount == 0)
            {
                int hr =
                    MediaFoundationNative.MFStartup(
                        MediaFoundationNative.MF_VERSION,
                        MediaFoundationNative.MFSTARTUP_FULL);

                Marshal.ThrowExceptionForHR(hr);
            }

            _referenceCount++;

            return new RuntimeLease();
        }
    }

    private static void Release()
    {
        lock (SyncRoot)
        {
            if (_referenceCount <= 0)
                return;

            _referenceCount--;

            if (_referenceCount == 0)
            {
                int hr =
                    MediaFoundationNative.MFShutdown();

                Marshal.ThrowExceptionForHR(hr);
            }
        }
    }

    private sealed class RuntimeLease : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(
                    ref _disposed, 1) != 0)
            {
                return;
            }

            Release();
        }
    }
}