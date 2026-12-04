using System;
using System.Runtime.InteropServices;

namespace ScreenPin.Native;

internal static class MediaFoundationNative
{
    internal const int MF_VERSION = 0x00020070;

    internal const uint MFSTARTUP_FULL = 0;

    internal const uint MFT_ENUM_FLAG_SYNCMFT = 0x01;

    internal const uint MFT_ENUM_FLAG_ASYNCMFT = 0x02;

    internal const uint MFT_ENUM_FLAG_HARDWARE = 0x04;

    internal const uint MFT_ENUM_FLAG_SORTANDFILTER = 0x40;

    internal static readonly Guid VideoDecoderCategory =
        new("D6C02D4B-6833-45B4-971A-05A4B04BAB91");

    internal static readonly Guid VideoMajorType =
        new("73646976-0000-0010-8000-00AA00389B71");

    internal static readonly Guid H264Subtype =
        new("34363248-0000-0010-8000-00AA00389B71");

    internal static readonly Guid NV12Subtype =
        new("3231564E-0000-0010-8000-00AA00389B71");

    [StructLayout(LayoutKind.Sequential)]
    internal struct MFTRegisterTypeInfo
    {
        public Guid MajorType;

        public Guid Subtype;
    }

    [DllImport("mfplat.dll", ExactSpelling = true)]
    internal static extern int MFStartup(
        int version,
        uint flags);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    internal static extern int MFShutdown();

    [DllImport("mfplat.dll", ExactSpelling = true)]
    internal static extern int MFTEnumEx(
        Guid category,
        uint flags,
        ref MFTRegisterTypeInfo inputType,
        IntPtr outputType,
        out IntPtr activates,
        out uint count);
}