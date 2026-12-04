using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

using ScreenPin.Native;

namespace ScreenPin.Services;

public static class HardwareDecoderDiscovery
{
    public static uint CountH264HardwareDecoders()
    {
        using var runtime =
            MediaFoundationRuntime.Acquire();

        var inputType =
            new MediaFoundationNative.MFTRegisterTypeInfo
            {
                MajorType =
                    MediaFoundationNative.VideoMajorType,

                Subtype =
                    MediaFoundationNative.H264Subtype
            };

        IntPtr activates = IntPtr.Zero;

        uint count = 0;

        try
        {
            int hr =
                MediaFoundationNative.MFTEnumEx(
                    MediaFoundationNative.VideoDecoderCategory,

                    MediaFoundationNative.MFT_ENUM_FLAG_SYNCMFT |
                    MediaFoundationNative.MFT_ENUM_FLAG_ASYNCMFT |
                    MediaFoundationNative.MFT_ENUM_FLAG_HARDWARE |
                    MediaFoundationNative.MFT_ENUM_FLAG_SORTANDFILTER,

                    ref inputType,

                    IntPtr.Zero,

                    out activates,

                    out count);

            Marshal.ThrowExceptionForHR(hr);

            return count;
        }
        finally
        {
            if (activates != IntPtr.Zero)
            {
                for (uint i = 0; i < count; i++)
                {
                    IntPtr activate =
                        Marshal.ReadIntPtr(
                            activates,
                            checked((int)i * IntPtr.Size));

                    if (activate != IntPtr.Zero)
                    {
                        Marshal.Release(activate);
                    }
                }

                Marshal.FreeCoTaskMem(activates);
            }
        }
    }

    public static void PrintDiagnostics()
    {
        try
        {
            uint count =
                CountH264HardwareDecoders();

            Debug.WriteLine(
                "[MediaFoundation] Startup successful");

            Debug.WriteLine(
                $"[MediaFoundation] " +
                $"H264 Hardware Decoders: {count}");

            Debug.WriteLine(
                count > 0
                    ? "[MediaFoundation] Hardware MFT found"
                    : "[MediaFoundation] No hardware MFT found");
        }
        catch (Exception ex)
        {
            Debug.WriteLine(
                $"[MediaFoundation] Error: {ex}");
        }
    }
}