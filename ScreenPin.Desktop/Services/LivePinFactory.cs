using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media.Imaging;

using ScreenPin.Models;
using ScreenPin.Rendering;
using ScreenPin.Views;

namespace ScreenPin.Services;

public static class LivePinFactory
{
    public static RendererMode DefaultMode =>
    SettingsService.Instance.Current.RendererMode;

    public static RendererMode Create(
        CaptureSource source,
        BitmapSource previewFrame,
        Int32Rect region,
        RendererMode mode)
    {
        ArgumentNullException.ThrowIfNull(source);

        ArgumentNullException.ThrowIfNull(
            previewFrame);

        if (mode == RendererMode.Cpu)
        {
            CreateCpuPin(
                source,
                previewFrame,
                region);

            return RendererMode.Cpu;
        }

        if (mode == RendererMode.Gpu)
        {
            CreateGpuPin(source, region);

            return RendererMode.Gpu;
        }

        if (mode != RendererMode.Auto)
        {
            throw new ArgumentOutOfRangeException(
                nameof(mode));
        }

        try
        {
            CreateGpuPin(source, region);

            return RendererMode.Gpu;
        }
        catch (Exception gpuException)
        {
            Debug.WriteLine(
                $"[Renderer] GPU initialization failed: " +
                $"{gpuException}");

            Debug.WriteLine(
                "[Renderer] Falling back to CPU.");

            try
            {
                CreateCpuPin(
                    source,
                    previewFrame,
                    region);

                return RendererMode.Cpu;
            }
            catch (Exception cpuException)
            {
                throw new AggregateException(
                    "Both GPU and CPU renderers failed.",
                    gpuException,
                    cpuException);
            }
        }
    }

    private static void CreateGpuPin(
        CaptureSource source,
        Int32Rect region)
    {
        var lease =
            CaptureSessionManager.Instance
                .Acquire(source);

        try
        {
            _ = new GpuPinWindow(
                lease,
                region);

            Debug.WriteLine(
                "[Renderer] GPU renderer selected.");
        }
        catch
        {
            lease.Dispose();

            throw;
        }
    }

    private static void CreateCpuPin(
        CaptureSource source,
        BitmapSource previewFrame,
        Int32Rect region)
    {
        var lease =
            CaptureSessionManager.Instance
                .Acquire(source);

        PinWindow? pinWindow = null;

        try
        {
            var image = new CroppedBitmap(
                previewFrame,
                region);

            image.Freeze();

            var windowRegion = new Int32Rect(
                100,
                100,
                region.Width,
                region.Height);

            pinWindow = new PinWindow(
                image,
                windowRegion);

            pinWindow.AttachLiveCapture(
                lease,
                region);

            pinWindow.Show();

            Debug.WriteLine(
                "[Renderer] CPU renderer selected.");
        }
        catch
        {
            try
            {
                pinWindow?.Close();
            }
            finally
            {
                lease.Dispose();
            }

            throw;
        }
    }
}