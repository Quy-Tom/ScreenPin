using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using ScreenPin.Models;
using ScreenPin.Native;
using ScreenPin.Rendering;
using Vortice.Direct3D11;
using Vortice.MediaFoundation;

namespace ScreenPin.Services;

public sealed class BrowserVideoDecoder : IAsyncDisposable
{
    private const int MfNotAccepting =
        unchecked((int)0xC00D36B5);

    private const int MfNeedMoreInput =
        unchecked((int)0xC00D6D72);

    private const int MfStreamChange =
        unchecked((int)0xC00D6D61);

    private readonly Dispatcher _dispatcher;

    private readonly SemaphoreSlim _gate = new(1, 1);

    private readonly Stopwatch _statistics = new();

    private SharedDirect3DDevice.DeviceLease? _lease;

    private IDisposable? _runtime;

    private ID3D11Device? _device;

    private MediaFoundationDeviceManager? _manager;

    private IMFTransform? _transform;

    private D3D11VideoConverter? _converter;

    public Action<ID3D11Texture2D, int, int>?
    FrameReady
    { get; set; }

    private int _inputStreamId;
    private int _outputStreamId;
    private int _outputFlags;

    private bool _firstTextureLogged;
    private bool _firstConvertedTextureLogged;

    private bool _started;
    private bool _parameterSetsSeen;
    private bool _disposed;

    private int _decodedInPeriod;
    private int _convertedInPeriod;

    private double _conversionMilliseconds;

    private BrowserVideoDecoder(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    public static async Task<BrowserVideoDecoder> CreateAsync(
        Dispatcher dispatcher)
    {
        var decoder = new BrowserVideoDecoder(dispatcher);

        try
        {
            decoder._lease = await dispatcher.InvokeAsync(
                SharedDirect3DDevice.Acquire);

            await Task.Run(decoder.Initialize);

            return decoder;
        }
        catch (Exception ex)
        {
            AppLogger.Error(
                "BrowserVideoDecoder.Initialize", ex);

            try
            {
                await decoder.DisposeAsync();
            }
            catch (Exception cleanupError)
            {
                AppLogger.Error(
                    "BrowserVideoDecoder.InitializeCleanup",
                    cleanupError);
            }

            throw;
        }
    }

    private void Initialize()
    {
        _runtime = MediaFoundationRuntime.Acquire();

        _device = Direct3DSurfaceInterop.GetDevice(
            _lease!.Device);

        _manager = new MediaFoundationDeviceManager(
            _device);

        var input = new RegisterTypeInfo
        {
            GuidMajorType = MediaTypeGuids.Video,
            GuidSubtype = VideoFormatGuids.H264
        };

        using var hardware = MediaFactory.MFTEnumEx(
            MediaFoundationNative.VideoDecoderCategory,
            MediaFoundationNative.MFT_ENUM_FLAG_SYNCMFT |
            MediaFoundationNative.MFT_ENUM_FLAG_HARDWARE |
            MediaFoundationNative.MFT_ENUM_FLAG_SORTANDFILTER,
            input,
            null);

        _transform = FindD3D11Decoder(hardware);

        if (_transform == null)
        {
            using var synchronous = MediaFactory.MFTEnumEx(
                MediaFoundationNative.VideoDecoderCategory,
                MediaFoundationNative.MFT_ENUM_FLAG_SYNCMFT |
                MediaFoundationNative.MFT_ENUM_FLAG_SORTANDFILTER,
                input,
                null);

            _transform = FindD3D11Decoder(synchronous);
        }

        if (_transform == null)
        {
            throw new NotSupportedException(
                "No synchronous D3D11-aware H.264 decoder.");
        }

        _transform.GetStreamCount(
            out int inputs,
            out int outputs);

        if (inputs != 1 || outputs != 1)
        {
            throw new NotSupportedException(
                "Unsupported decoder stream count.");
        }

        try
        {
            int[] inputIds = new int[1];
            int[] outputIds = new int[1];

            _transform.GetStreamIDs(
                1, inputIds, 1, outputIds);

            _inputStreamId = inputIds[0];
            _outputStreamId = outputIds[0];
        }
        catch (Exception ex)
            when (ex.HResult == unchecked((int)0x80004001))
        {
            _inputStreamId = 0;
            _outputStreamId = 0;
        }

        _transform.ProcessMessage(
            TMessageType.MessageSetD3DManager,
            unchecked((nuint)_manager.NativePointer.ToInt64()));

        using (var attributes = _transform.Attributes)
        {
            var lowLatency = attributes.Set(
                SinkWriterAttributeKeys.LowLatency,
                1u);

            AppLogger.Info(
                "BrowserVideoDecoder.LowLatency",
                $"RequestHRESULT=0x{lowLatency.Code:X8}");
        }

        using var inputType =
            MediaFactory.MFCreateMediaType();

        inputType.Set(
            MediaTypeAttributeKeys.MajorType,
            MediaTypeGuids.Video).CheckError();

        inputType.Set(
            MediaTypeAttributeKeys.Subtype,
            VideoFormatGuids.H264).CheckError();

        _transform.SetInputType(
            _inputStreamId,
            inputType,
            0);

        NegotiateNv12();

        _converter = new D3D11VideoConverter(_device);

        _transform.ProcessMessage(
            TMessageType.MessageNotifyBeginStreaming,
            0);

        _transform.ProcessMessage(
            TMessageType.MessageNotifyStartOfStream,
            0);

        _started = true;
    }

    private static IMFTransform? FindD3D11Decoder(
        IMFActivateCollection collection)
    {
        foreach (var activate in collection)
        {
            using (activate)
            {
                string name = activate.GetAllocatedString(
                    TransformAttributeKeys
                        .MftFriendlyNameAttribute)
                    ?? string.Empty;

                if (!name.Contains(
                        "Microsoft",
                        StringComparison.OrdinalIgnoreCase) ||
                    !name.Contains(
                        "H264",
                        StringComparison.OrdinalIgnoreCase) ||
                    !name.Contains(
                        "Video Decoder",
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var transform =
                    activate.ActivateObject<IMFTransform>();

                try
                {
                    using var attributes =
                        transform.Attributes;

                    var awareResult = attributes.GetUInt32(
                        TransformAttributeKeys.D3D11Aware,
                        out uint value);

                    var asyncResult = attributes.GetUInt32(
                        TransformAttributeKeys.TransformAsync,
                        out uint asyncValue);

                    bool aware =
                        awareResult.Success && value != 0;

                    bool asynchronous =
                        asyncResult.Success && asyncValue != 0;

                    AppLogger.Info(
                        "BrowserVideoDecoder.Capabilities",
                        $"Decoder={name}; " +
                        $"D3D11Aware={aware} " +
                        $"(0x{awareResult.Code:X8}); " +
                        $"Async={asynchronous} " +
                        $"(0x{asyncResult.Code:X8})");

                    if (aware && !asynchronous)
                        return transform;
                }
                catch (Exception ex)
                {
                    AppLogger.Error(
                        "BrowserVideoDecoder.Capabilities",
                        ex);
                }

                transform.Dispose();
            }
        }

        return null;
    }

    private void NegotiateNv12()
    {
        for (int index = 0; index < 32; index++)
        {
            IMFMediaType candidate;

            try
            {
                candidate =
                    _transform!.GetOutputAvailableType(
                        _outputStreamId,
                        index);
            }
            catch (Exception ex)
                when (ex.HResult ==
                    unchecked((int)0xC00D36B9))
            {
                break;
            }

            using (candidate)
            {
                if (candidate.GetGUID(
                        MediaTypeAttributeKeys.Subtype)
                    != VideoFormatGuids.NV12)
                {
                    continue;
                }

                _transform!.SetOutputType(
                    _outputStreamId,
                    candidate,
                    0);

                var info = _transform.GetOutputStreamInfo(
                    _outputStreamId);

                _outputFlags = info.Flags;

                var flags =
                    (OutputStreamInfoFlags)_outputFlags;

                if ((flags &
                    (OutputStreamInfoFlags
                        .OutputStreamProvidesSamples |
                     OutputStreamInfoFlags
                        .OutputStreamCanProvideSamples)) == 0)
                {
                    throw new NotSupportedException(
                        "Decoder requires caller allocated samples.");
                }

                AppLogger.Info(
                    "BrowserVideoDecoder.Output",
                    $"Format=NV12; " +
                    $"Stream={_outputStreamId}; " +
                    $"Flags=0x{_outputFlags:X}");

                return;
            }
        }

        throw new NotSupportedException(
            "Decoder does not offer NV12 output.");
    }

    public async Task ProcessPacketAsync(
        BrowserCapturePacket packet)
    {
        await _gate.WaitAsync();

        try
        {
            ObjectDisposedException.ThrowIf(
                _disposed, this);

            await Task.Run(() => ProcessPacket(packet));
        }
        finally
        {
            _gate.Release();
        }
    }

    private unsafe void ProcessPacket(
        BrowserCapturePacket packet)
    {
        if (!_started ||
            _transform == null ||
            _converter == null)
        {
            throw new InvalidOperationException(
                "Decoder is not ready.");
        }

        if (!_parameterSetsSeen)
        {
            if (!packet.IsKeyFrame ||
                !ContainsParameterSets(packet.Payload.Span))
            {
                throw new InvalidOperationException(
                    "First keyframe lacks SPS, PPS or IDR.");
            }

            _parameterSetsSeen = true;
        }

        using var sample = MediaFactory.MFCreateSample();

        using var buffer =
            MediaFactory.MFCreateMemoryBuffer(
                packet.Payload.Length);

        buffer.Lock(
            out nint destination,
            out _,
            out _);

        try
        {
            packet.Payload.Span.CopyTo(
                new Span<byte>(
                    (void*)destination,
                    packet.Payload.Length));
        }
        finally
        {
            buffer.Unlock();
        }

        buffer.CurrentLength = packet.Payload.Length;

        sample.AddBuffer(buffer);

        sample.SampleTime =
            checked(packet.Timestamp * 10);

        if (packet.IsKeyFrame)
        {
            sample.Set(
                SampleAttributeKeys.CleanPoint,
                1u).CheckError();
        }

        bool accepted = false;

        for (int attempt = 0;
             attempt < 16 && !accepted;
             attempt++)
        {
            try
            {
                _transform.ProcessInput(
                    _inputStreamId,
                    sample,
                    0);

                accepted = true;
            }
            catch (Exception ex)
                when (ex.HResult == MfNotAccepting)
            {
                if (DrainOutput(
                    packet.Width,
                    packet.Height) == 0)
                {
                    throw new InvalidOperationException(
                        "MFT rejected input without output.",
                        ex);
                }
            }
        }

        if (!accepted)
        {
            throw new InvalidOperationException(
                "MFT did not accept input.");
        }

        DrainOutput(packet.Width, packet.Height);

        PrintStatistics();
    }

    private int DrainOutput(
        int visibleWidth,
        int visibleHeight)
    {
        int decoded = 0;

        for (int attempts = 0;
             attempts < 64;
             attempts++)
        {
            var output = new OutputDataBuffer
            {
                StreamID = _outputStreamId
            };

            var result = _transform!.ProcessOutput(
                ProcessOutputFlags.None,
                1,
                ref output,
                out _);

            try
            {
                if (result.Code == MfNeedMoreInput)
                    return decoded;

                if (result.Code == MfStreamChange)
                {
                    NegotiateNv12();
                    continue;
                }

                result.CheckError();

                if (output.Sample == null)
                {
                    throw new InvalidOperationException(
                        "MFT returned no output sample.");
                }

                using var frame = ExtractGpuFrame(
                    output.Sample,
                    visibleWidth,
                    visibleHeight);

                // Frame now owns the sample.
                output.Sample = null;

                var description =
                    frame.Texture.Description;

                if (description.Format !=
                        Vortice.DXGI.Format.NV12 ||
                    frame.SubresourceIndex >=
                        description.ArraySize)
                {
                    throw new InvalidOperationException(
                        "Invalid NV12 GPU surface.");
                }

                if (!_firstTextureLogged)
                {
                    _firstTextureLogged = true;

                    AppLogger.Info(
                        "BrowserVideoDecoder.FirstTexture",
                        $"Texture={description.Width}x" +
                        $"{description.Height}; " +
                        $"Array={description.ArraySize}; " +
                        $"Subresource={frame.SubresourceIndex}; " +
                        $"Format={description.Format}; " +
                        $"Visible={visibleWidth}x{visibleHeight}");
                }

                if (!_statistics.IsRunning)
                    _statistics.Start();

                decoded++;
                _decodedInPeriod++;

                // Phase 23C - GPU color conversion.
                ConvertFrame(frame);
            }
            finally
            {
                output.Events?.Dispose();
                output.Sample?.Dispose();
            }
        }

        throw new InvalidOperationException(
            "MFT output did not quiesce.");
    }

    private void ConvertFrame(DecodedVideoFrame frame)
    {
        long start = Stopwatch.GetTimestamp();

        ID3D11Texture2D bgraTexture =
            _converter!.Convert(frame);

        _conversionMilliseconds +=
            Stopwatch.GetElapsedTime(start)
                .TotalMilliseconds;

        _convertedInPeriod++;

        if (!_firstConvertedTextureLogged)
        {
            var description = bgraTexture.Description;

            if (description.Format !=
                    Vortice.DXGI.Format.B8G8R8A8_UNorm ||
                description.Width != frame.VisibleWidth ||
                description.Height != frame.VisibleHeight)
            {
                throw new InvalidOperationException(
                    "Invalid BGRA output texture.");
            }

            _firstConvertedTextureLogged = true;

            AppLogger.Info(
                "BrowserVideoDecoder.FirstConvertedTexture",
                $"Texture={description.Width}x" +
                $"{description.Height}; " +
                $"Format={description.Format}");
        }

        FrameReady?.Invoke(
            bgraTexture,
            frame.VisibleWidth,
            frame.VisibleHeight);
    }

    private void PrintStatistics()
    {
        double seconds =
            _statistics.Elapsed.TotalSeconds;

        if (seconds < 5)
            return;

        double decodedFps =
            _decodedInPeriod / seconds;

        double convertedFps =
            _convertedInPeriod / seconds;

        double averageSubmissionTime =
            _convertedInPeriod == 0
                ? 0
                : _conversionMilliseconds /
                  _convertedInPeriod;

        AppLogger.Info(
            "BrowserVideoDecoder.Statistics",
            $"DecodedFPS={decodedFps:F1}; " +
            $"ConvertedFPS={convertedFps:F1}; " +
            $"Decoded={_decodedInPeriod}; " +
            $"Converted={_convertedInPeriod}; " +
            $"AvgConversionSubmitMs=" +
            $"{averageSubmissionTime:F3}");

        _decodedInPeriod = 0;
        _convertedInPeriod = 0;
        _conversionMilliseconds = 0;

        _statistics.Restart();
    }

    private static DecodedVideoFrame ExtractGpuFrame(
        IMFSample sample,
        int width,
        int height)
    {
        using var mediaBuffer =
            sample.GetBufferByIndex(0);

        using var dxgiBuffer =
            mediaBuffer.QueryInterface<IMFDXGIBuffer>();

        long timestamp = sample.SampleTime;

        uint subresource =
            dxgiBuffer.SubresourceIndex;

        nint pointer = dxgiBuffer.GetResource(
            typeof(ID3D11Texture2D).GUID);

        if (pointer == 0)
        {
            throw new InvalidOperationException(
                "Output sample has no D3D11 texture.");
        }

        ID3D11Texture2D texture;

        try
        {
            texture = new ID3D11Texture2D(pointer);
        }
        catch
        {
            Marshal.Release(pointer);
            throw;
        }

        return new DecodedVideoFrame(
            sample,
            texture,
            subresource,
            timestamp,
            width,
            height);
    }

    private static bool ContainsParameterSets(
        ReadOnlySpan<byte> data)
    {
        bool sps = false;
        bool pps = false;
        bool idr = false;

        for (int i = 0; i + 3 < data.Length; i++)
        {
            int length =
                data[i] == 0 &&
                data[i + 1] == 0 &&
                data[i + 2] == 1
                    ? 3
                    : i + 4 < data.Length &&
                      data[i] == 0 &&
                      data[i + 1] == 0 &&
                      data[i + 2] == 0 &&
                      data[i + 3] == 1
                        ? 4
                        : 0;

            if (length == 0)
                continue;

            switch (data[i + length] & 0x1F)
            {
                case 7:
                    sps = true;
                    break;

                case 8:
                    pps = true;
                    break;

                case 5:
                    idr = true;
                    break;
            }
        }

        return sps && pps && idr;
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync();

        try
        {
            if (_disposed)
                return;

            _disposed = true;

            await Task.Run(() =>
            {
                try
                {
                    if (_started)
                    {
                        _transform?.ProcessMessage(
                            TMessageType
                                .MessageNotifyEndStreaming,
                            0);
                    }
                }
                catch (Exception ex)
                {
                    AppLogger.Error(
                        "BrowserVideoDecoder.EndStreaming",
                        ex);
                }

                Cleanup(
                    "Converter",
                    () => _converter?.Dispose());

                _converter = null;

                Cleanup(
                    "Transform",
                    () => _transform?.Dispose());

                Cleanup(
                    "DeviceManager",
                    () => _manager?.Dispose());

                Cleanup(
                    "D3DDevice",
                    () => _device?.Dispose());

                Cleanup(
                    "MediaFoundationRuntime",
                    () => _runtime?.Dispose());
            });

            if (_lease != null)
            {
                await _dispatcher.InvokeAsync(
                    _lease.Dispose);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private static void Cleanup(
        string step,
        Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            AppLogger.Error(
                "BrowserVideoDecoder.Dispose." + step,
                ex);
        }
    }
}