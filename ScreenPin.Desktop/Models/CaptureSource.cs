using System;

namespace ScreenPin.Models;

public sealed class CaptureSource
{
    public IntPtr Handle { get; }

    public string Title { get; }

    public uint ProcessId { get; }

    public string ProcessName { get; }

    public CaptureSource(
        IntPtr handle,
        string title,
        uint processId,
        string processName)
    {
        Handle = handle;
        Title = title;
        ProcessId = processId;
        ProcessName = processName;
    }
}