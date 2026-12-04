using System;
using ScreenPin.Models;
using Vortice;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace ScreenPin.Rendering;

public sealed class D3D11VideoConverter : IDisposable
{
    private readonly ID3D11Device _device;

    private ID3D11VideoDevice? _videoDevice;
    private ID3D11VideoContext? _videoContext;

    private ID3D11VideoProcessorEnumerator? _enumerator;
    private ID3D11VideoProcessor? _processor;

    private ID3D11Texture2D? _outputTexture;
    private ID3D11VideoProcessorOutputView? _outputView;

    private int _inputWidth;
    private int _inputHeight;
    private int _outputWidth;
    private int _outputHeight;

    private bool _disposed;

    public D3D11VideoConverter(ID3D11Device device)
    {
        ArgumentNullException.ThrowIfNull(device);

        _device = device;

        try
        {
            _videoDevice =
                device.QueryInterface<ID3D11VideoDevice>();

            using var context = device.ImmediateContext;

            _videoContext =
                context.QueryInterface<ID3D11VideoContext>();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public ID3D11Texture2D Convert(DecodedVideoFrame frame)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        ArgumentNullException.ThrowIfNull(frame);

        var description = frame.Texture.Description;

        if (description.Format != Format.NV12)
        {
            throw new NotSupportedException(
                "Only NV12 input is supported.");
        }

        if (description.MipLevels != 1 ||
            frame.SubresourceIndex >= description.ArraySize)
        {
            throw new InvalidOperationException(
                "Invalid decoder subresource.");
        }

        if (frame.VisibleWidth <= 0 ||
            frame.VisibleHeight <= 0 ||
            frame.VisibleWidth > description.Width ||
            frame.VisibleHeight > description.Height)
        {
            throw new InvalidOperationException(
                "Invalid visible frame dimensions.");
        }

        EnsureResources(
            (int)description.Width,
            (int)description.Height,
            frame.VisibleWidth,
            frame.VisibleHeight);

        var inputDescription =
            new VideoProcessorInputViewDescription
            {
                FourCC = 0,

                ViewDimension =
                    VideoProcessorInputViewDimension.Texture2D,

                Texture2D =
                    new Texture2DVideoProcessorInputView
                    {
                        MipSlice = 0,
                        ArraySlice = frame.SubresourceIndex
                    }
            };

        _videoDevice!.CreateVideoProcessorInputView(
            frame.Texture,
            _enumerator!,
            inputDescription,
            out var inputView).CheckError();

        using (inputView)
        {
            var stream = new VideoProcessorStream
            {
                Enable = true,
                OutputIndex = 0,
                InputFrameOrField = 0,
                PastFrames = 0,
                FutureFrames = 0,
                InputSurface = inputView
            };

            _videoContext!.VideoProcessorBlt(
                _processor!,
                _outputView!,
                0,
                1,
                new[] { stream }).CheckError();
        }

        // Borrowed texture.
        // The caller must not dispose or retain it
        // across subsequent Convert calls.
        return _outputTexture!;
    }

    private void EnsureResources(
        int inputWidth,
        int inputHeight,
        int outputWidth,
        int outputHeight)
    {
        if (_processor != null &&
            _outputTexture != null &&
            _outputView != null &&
            _inputWidth == inputWidth &&
            _inputHeight == inputHeight &&
            _outputWidth == outputWidth &&
            _outputHeight == outputHeight)
        {
            return;
        }

        ReleaseResources();

        try
        {
            var contentDescription =
                new VideoProcessorContentDescription
                {
                    InputFrameFormat =
                        VideoFrameFormat.Progressive,

                    InputWidth = (uint)inputWidth,
                    InputHeight = (uint)inputHeight,

                    OutputWidth = (uint)outputWidth,
                    OutputHeight = (uint)outputHeight,

                    InputFrameRate = new Rational(15, 1),
                    OutputFrameRate = new Rational(15, 1),

                    Usage = VideoUsage.PlaybackNormal
                };

            _videoDevice!.CreateVideoProcessorEnumerator(
                contentDescription,
                out _enumerator).CheckError();

            _videoDevice.CreateVideoProcessor(
                _enumerator!,
                0,
                out _processor).CheckError();

            var textureDescription =
                new Texture2DDescription
                {
                    Width = (uint)outputWidth,
                    Height = (uint)outputHeight,

                    MipLevels = 1,
                    ArraySize = 1,

                    Format = Format.B8G8R8A8_UNorm,

                    SampleDescription =
                        new SampleDescription(1, 0),

                    Usage = ResourceUsage.Default,

                    BindFlags =
                        BindFlags.RenderTarget |
                        BindFlags.ShaderResource,

                    CPUAccessFlags = CpuAccessFlags.None,

                    MiscFlags = ResourceOptionFlags.None
                };

            _outputTexture =
                _device.CreateTexture2D(textureDescription);

            var outputDescription =
                new VideoProcessorOutputViewDescription
                {
                    ViewDimension =
                        VideoProcessorOutputViewDimension.Texture2D,

                    Texture2D =
                        new Texture2DVideoProcessorOutputView
                        {
                            MipSlice = 0
                        }
                };

            _videoDevice.CreateVideoProcessorOutputView(
                _outputTexture,
                _enumerator!,
                outputDescription,
                out _outputView).CheckError();

            ConfigureProcessor(outputWidth, outputHeight);

            _inputWidth = inputWidth;
            _inputHeight = inputHeight;
            _outputWidth = outputWidth;
            _outputHeight = outputHeight;

            System.Diagnostics.Debug.WriteLine(
                $"[VideoConverter] Initialized: " +
                $"{inputWidth}x{inputHeight} NV12 -> " +
                $"{outputWidth}x{outputHeight} BGRA");
        }
        catch
        {
            ReleaseResources();
            throw;
        }
    }

    private void ConfigureProcessor(int width, int height)
    {
        var rect = new RawRect(0, 0, width, height);

        _videoContext!.VideoProcessorSetStreamFrameFormat(
            _processor!,
            0,
            VideoFrameFormat.Progressive);

        _videoContext.VideoProcessorSetStreamAutoProcessingMode(
            _processor!,
            0,
            false);

        _videoContext.VideoProcessorSetStreamSourceRect(
            _processor!,
            0,
            true,
            rect);

        _videoContext.VideoProcessorSetStreamDestRect(
            _processor!,
            0,
            true,
            rect);

        _videoContext.VideoProcessorSetOutputTargetRect(
            _processor!,
            true,
            rect);

        _videoContext.VideoProcessorSetOutputAlphaFillMode(
            _processor!,
            VideoProcessorAlphaFillMode.Opaque,
            0);
    }

    private void ReleaseResources()
    {
        _outputView?.Dispose();
        _outputView = null;

        _outputTexture?.Dispose();
        _outputTexture = null;

        _processor?.Dispose();
        _processor = null;

        _enumerator?.Dispose();
        _enumerator = null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        ReleaseResources();

        _videoContext?.Dispose();
        _videoContext = null;

        _videoDevice?.Dispose();
        _videoDevice = null;

        // The decoder owns _device.
    }
}