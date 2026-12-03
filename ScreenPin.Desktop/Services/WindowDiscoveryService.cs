using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using ScreenPin.Models;

namespace ScreenPin.Services;

public static class WindowDiscoveryService
{
    private const int GWL_EXSTYLE = -20;

    private const int WS_EX_TOOLWINDOW = 0x00000080;

    private const int DWMWA_CLOAKED = 14;

    private delegate bool EnumWindowsProc(
        IntPtr hWnd,
        IntPtr lParam);

    #region Native Methods

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(
        EnumWindowsProc callback,
        IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(
        IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(
        IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(
        IntPtr hWnd,
        StringBuilder text,
        int maxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(
        IntPtr hWnd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(
        IntPtr hWnd,
        int index);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(
        IntPtr hWnd,
        out uint processId);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(
        IntPtr hWnd,
        int attribute,
        out int value,
        int size);

    #endregion

    public static List<CaptureSource> GetWindows()
    {
        var windows = new List<CaptureSource>();

        uint currentProcessId =
            (uint)Environment.ProcessId;

        EnumWindows((handle, _) =>
        {
            if (!IsWindowVisible(handle))
                return true;

            if (IsIconic(handle))
                return true;

            if (IsCloaked(handle))
                return true;

            int style = GetWindowLong(
                handle,
                GWL_EXSTYLE);

            if ((style & WS_EX_TOOLWINDOW) != 0)
                return true;

            GetWindowThreadProcessId(
                handle,
                out uint processId);

            if (processId == 0 ||
                processId == currentProcessId)
            {
                return true;
            }

            int length =
                GetWindowTextLength(handle);

            if (length <= 0)
                return true;

            var builder =
                new StringBuilder(length + 1);

            GetWindowText(
                handle,
                builder,
                builder.Capacity);

            string title = builder.ToString();

            if (string.IsNullOrWhiteSpace(title))
                return true;

            string processName = "Unknown";

            try
            {
                using var process =
                    Process.GetProcessById(
                        (int)processId);

                processName = process.ProcessName;
            }
            catch
            {
                // Process may have already exited.
            }

            windows.Add(
                new CaptureSource(
                    handle,
                    title,
                    processId,
                    processName));

            return true;

        }, IntPtr.Zero);

        return windows;
    }

    private static bool IsCloaked(IntPtr handle)
    {
        int result = DwmGetWindowAttribute(
            handle,
            DWMWA_CLOAKED,
            out int cloaked,
            sizeof(int));

        return result == 0 && cloaked != 0;
    }
}