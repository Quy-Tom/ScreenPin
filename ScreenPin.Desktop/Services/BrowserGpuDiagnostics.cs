using System;
using System.Diagnostics;
using ScreenPin.Native;

namespace ScreenPin.Services;

public static class BrowserGpuDiagnostics
{
    public static void Run()
    {
        try
        {
            using var runtime =
                MediaFoundationRuntime.Acquire();

            using var lease =
                SharedDirect3DDevice.Acquire();

            using var device =
                Direct3DSurfaceInterop.GetDevice(
                    lease.Device);

            using var manager =
                new MediaFoundationDeviceManager(
                    device);

            Debug.WriteLine(
                "[BrowserGPU] Shared device acquired.");

            Debug.WriteLine(
                "[BrowserGPU] Device Manager ready.");

            Debug.WriteLine(
                "[BrowserGPU] Diagnostics successful.");
        }
        catch (Exception ex)
        {
            Debug.WriteLine(
                $"[BrowserGPU] Error: {ex}");

            System.Windows.MessageBox.Show(
                ex.ToString(),
                "Browser GPU Diagnostics");
        }
    }
}