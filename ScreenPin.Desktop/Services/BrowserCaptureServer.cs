using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using ScreenPin.Models;
using System;
using System.Buffers;
using System.IO;
using System.Diagnostics;
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Threading.Channels;

namespace ScreenPin.Services;

public sealed class BrowserCaptureServer : IAsyncDisposable
{
    public const int Port = 18765;

    private const int InitialBufferSize = 64 * 1024;

    private const int MaxMessageSize =
        BrowserCapturePacket.HeaderSize +
        BrowserCapturePacket.MaxPayloadSize;

    private readonly string _allowedOrigin;

    private readonly SemaphoreSlim _sessionSlots =
        new(8, 8);

    private readonly CancellationTokenSource _shutdown =
        new();

    public BrowserCaptureSessionManager Sessions { get; } = new();

    private WebApplication? _app;

    private bool _disposed;

    public string PairingToken { get; } =
        LoadOrCreatePairingToken();

    private static string LoadOrCreatePairingToken()
    {
        string directory = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "ScreenPin");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "browser-pairing.key");
        if (File.Exists(path))
        {
            string saved = File.ReadAllText(path).Trim();
            if (saved.Length == 64 && Array.TrueForAll(saved.ToCharArray(), Uri.IsHexDigit))
                return saved;
        }
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, token);
            File.Move(temp, path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        return token;
    }

    public BrowserCaptureServer(string extensionId)
    {
        if (string.IsNullOrWhiteSpace(extensionId))
        {
            throw new ArgumentException(
                "Extension ID is required.",
                nameof(extensionId));
        }

        _allowedOrigin =
            $"chrome-extension://{extensionId}";
    }

    public async Task StartAsync()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        if (_app != null)
            return;

        var builder =
            WebApplication.CreateSlimBuilder();

        builder.Logging.ClearProviders();

        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Listen(
                IPAddress.Loopback,
                Port);
        });

        var app = builder.Build();

        app.UseWebSockets(new WebSocketOptions
        {
            KeepAliveInterval =
                TimeSpan.FromSeconds(20)
        });

        app.MapGet("/capture", HandleConnectionAsync);

        try
        {
            await app.StartAsync();

            _app = app;

            Debug.WriteLine(
                $"[BrowserCapture] Listening on port {Port}");
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }

    private async Task HandleConnectionAsync(
        HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = 400;
            return;
        }

        var origin =
            context.Request.Headers.Origin.ToString();

        if (!string.Equals(
                origin,
                _allowedOrigin,
                StringComparison.Ordinal))
        {
            context.Response.StatusCode = 403;
            return;
        }

        if (!_sessionSlots.Wait(0))
        {
            context.Response.StatusCode = 503;
            return;
        }

        try
        {
            using var socket =
                await context.WebSockets
                    .AcceptWebSocketAsync();

            using var linkedCts =
                CancellationTokenSource
                    .CreateLinkedTokenSource(
                        context.RequestAborted,
                        _shutdown.Token);

            var cancellationToken =
                linkedCts.Token;

            var selection = await AuthenticateAsync(socket, cancellationToken);
            if (selection == null)
            {
                await socket.SendAsync(Encoding.UTF8.GetBytes("AUTH_FAILED").AsMemory(),
                    WebSocketMessageType.Text, true, cancellationToken);
                using var closeCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                closeCts.CancelAfter(TimeSpan.FromSeconds(2));
                await socket.CloseOutputAsync(WebSocketCloseStatus.PolicyViolation, "Authentication failed", closeCts.Token);
                return;
            }

            await socket.SendAsync(
                Encoding.UTF8.GetBytes("OK").AsMemory(),
                WebSocketMessageType.Text,
                true,
                cancellationToken);

            await ReceiveFramesAsync(socket, cancellationToken, selection.Value);
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
        catch (WebSocketException ex)
        {
            Debug.WriteLine(
                $"[BrowserCapture] {ex.Message}");
        }
        catch (Exception ex)
        {
            AppLogger.Error("BrowserCaptureServer.Session", ex);
            Debug.WriteLine(
                $"[BrowserCapture] {ex}");
        }
        finally
        {
            _sessionSlots.Release();
        }
    }

    private async Task<BrowserSelection?> AuthenticateAsync(
        WebSocket socket,
        CancellationToken cancellationToken)
    {
        using var authCts =
            CancellationTokenSource
                .CreateLinkedTokenSource(
                    cancellationToken);

        authCts.CancelAfter(
            TimeSpan.FromSeconds(5));

        var buffer = new byte[128];
        int count = 0;
        while (count < buffer.Length)
        {
            var result = await socket.ReceiveAsync(buffer.AsMemory(count), authCts.Token);
            if (result.MessageType != WebSocketMessageType.Text) return null;
            count += result.Count;
            if (!result.EndOfMessage) continue;
            var expected = Encoding.UTF8.GetBytes(PairingToken);
            if (count < expected.Length || !CryptographicOperations.FixedTimeEquals(
                buffer.AsSpan(0, expected.Length), expected)) return null;
            if (count == expected.Length) return default(BrowserSelection);
            if (buffer[expected.Length] != (byte)'|') return null;
            return BrowserSelection.TryParse(Encoding.ASCII.GetString(
                buffer, expected.Length + 1, count - expected.Length - 1), out var selection)
                ? selection : null;
        }
        return null;
    }

    private async Task ReceiveFramesAsync(WebSocket socket,
        CancellationToken cancellationToken, BrowserSelection selection)
    {
        var session = Sessions.Create(System.Windows.Application.Current.Dispatcher,
            cancellationToken, selection);

        cancellationToken = session.Token;
        var sessionId = session.Id;
        using var controlCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var controls = Channel.CreateBounded<string>(new BoundedChannelOptions(32)
        {
            SingleReader = true,
            FullMode = BoundedChannelFullMode.Wait
        });
        void OnPauseChanged(bool paused)
        {
            if (!controls.Writer.TryWrite(paused ? "PAUSE" : "RESUME")) session.RequestStop();
        }
        session.PauseChanged += OnPauseChanged;
        var controlTask = SendControlsAsync(socket, session, controls.Reader, controlCts.Token);

        byte[] buffer = ArrayPool<byte>.Shared.Rent(InitialBufferSize);
        long totalBytes = 0;
        int frameCount = 0;
        int keyFrameCount = 0;

        var stopwatch = Stopwatch.StartNew();

        Debug.WriteLine(
            $"[BrowserCapture] Connected: {sessionId}");

        try
        {
            while (
                socket.State == WebSocketState.Open &&
                !cancellationToken.IsCancellationRequested)
            {
                int received = 0;
                WebSocketMessageType messageType = WebSocketMessageType.Binary;

                while (true)
                {
                    if (received >= MaxMessageSize)
                    {
                        socket.Abort();
                        return;
                    }

                    if (received == buffer.Length)
                    {
                        int newSize = Math.Min(
                            buffer.Length * 2,
                            MaxMessageSize);

                        var newBuffer =
                            ArrayPool<byte>.Shared.Rent(
                                newSize);

                        Buffer.BlockCopy(
                            buffer,
                            0,
                            newBuffer,
                            0,
                            received);

                        ArrayPool<byte>.Shared.Return(
                            buffer);

                        buffer = newBuffer;
                    }

                    int available = Math.Min(
                        buffer.Length - received,
                        MaxMessageSize - received);

                    var result =
                        await socket.ReceiveAsync(
                            buffer.AsMemory(
                                received,
                                available),
                            cancellationToken);

                    if (result.MessageType ==
                        WebSocketMessageType.Close)
                    {
                        return;
                    }

                    if (result.MessageType != WebSocketMessageType.Binary &&
                        result.MessageType != WebSocketMessageType.Text)
                    {
                        socket.Abort();
                        return;
                    }

                    messageType = result.MessageType;
                    received += result.Count;
                    if (messageType == WebSocketMessageType.Text && received > 128)
                    { socket.Abort(); return; }

                    if (result.EndOfMessage)
                        break;
                }

                if (messageType == WebSocketMessageType.Text)
                {
                    string command = Encoding.ASCII.GetString(buffer, 0, received);
                    bool added = false;
                    if (command.StartsWith("ADD_PIN|", StringComparison.Ordinal) &&
                        BrowserSelection.TryParse(command.Substring(8), out var region))
                        added = await session.AddSelectionAsync(region);
                    if (!controls.Writer.TryWrite(added ? "PIN_ADDED" : "PIN_REJECTED"))
                    { session.RequestStop(); return; }
                    continue;
                }

                if (!BrowserCapturePacket.TryParse(
                        buffer.AsMemory(0, received),
                        out var packet))
                {
                    Debug.WriteLine(
                        "[BrowserCapture] Invalid packet");

                    socket.Abort();
                    return;
                }

                // Await before reusing the pooled receive buffer.
                if (!await session.ProcessPacketAsync(packet))
                    continue;

                if (packet.IsKeyFrame)
                    keyFrameCount++;

                frameCount++;
                totalBytes += packet.Payload.Length;

                if (stopwatch.Elapsed.TotalSeconds >= 5)
                {
                    double elapsed =
                        stopwatch.Elapsed.TotalSeconds;

                    double fps =
                        frameCount / elapsed;

                    double bitrate =
                        totalBytes * 8.0 /
                        elapsed /
                        1_000_000;

                    Debug.WriteLine(
                        $"[BrowserCapture] " +
                        $"{packet.Width}x{packet.Height} | " +
                        $"FPS: {fps:F1} | " +
                        $"Bitrate: {bitrate:F2} Mbps | " +
                        $"Keyframes: {keyFrameCount} | " +
                        $"Sequence: {packet.Sequence}");

                    frameCount = 0;
                    totalBytes = 0;
                    keyFrameCount = 0;

                    stopwatch.Restart();
                }
            }
        }
        catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
        {
            // Normal browser session shutdown.
        }
        finally
        {
            try
            {
                session.PauseChanged -= OnPauseChanged;
                controls.Writer.TryComplete();
                controlCts.Cancel();
                try { await controlTask; }
                finally { await Sessions.ReleaseAsync(session); }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
                Debug.WriteLine(
                    $"[BrowserCapture] Disconnected: {sessionId}");
            }
        }
    }

    private static async Task SendControlsAsync(WebSocket socket,
        BrowserCaptureSession session, ChannelReader<string> controls, CancellationToken token)
    {
        try
        {
            await foreach (string command in controls.ReadAllAsync(token))
            {
                await socket.SendAsync(Encoding.UTF8.GetBytes(command).AsMemory(),
                    WebSocketMessageType.Text, true, token);
                Debug.WriteLine($"[BrowserCapture] {command}: {session.Id}");
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            AppLogger.Error("BrowserCaptureServer.Control", ex);
            session.RequestStop();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;

        _shutdown.Cancel();
        Sessions.RequestStopAll();

        if (_app != null)
        {
            try
            {
                using var timeout =
                    new CancellationTokenSource(
                        TimeSpan.FromSeconds(5));

                await _app.StopAsync(timeout.Token);
            }
            finally
            {
                await _app.DisposeAsync();
                _app = null;
            }
        }

        _shutdown.Dispose();
    }
}
