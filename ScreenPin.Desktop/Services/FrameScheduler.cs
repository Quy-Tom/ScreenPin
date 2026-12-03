using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace ScreenPin.Services;

public sealed class FrameScheduler : IDisposable
{
    private readonly Dispatcher _dispatcher;

    private readonly Func<Task> _processFrame;

    private readonly Action<Exception> _onError;

    private readonly DispatcherTimer _timer;

    private TimeSpan _minimumInterval;

    public int TargetFps { get; private set; }

    private int _frameRequested;

    private int _dispatchQueued;

    private int _disposed;

    private bool _isProcessing;

    private long _lastFrameTimestamp;

    public FrameScheduler(
        Dispatcher dispatcher,
        int targetFps,
        Func<Task> processFrame,
        Action<Exception> onError)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(processFrame);
        ArgumentNullException.ThrowIfNull(onError);

        if (targetFps <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(targetFps));
        }

        dispatcher.VerifyAccess();

        _dispatcher = dispatcher;

        _processFrame = processFrame;

        _onError = onError;

        TargetFps = targetFps;

        _minimumInterval =
            TimeSpan.FromMilliseconds(
                1000.0 / targetFps);

        _timer = new DispatcherTimer(
            DispatcherPriority.Background,
            dispatcher);

        _timer.Tick += Timer_Tick;
    }

    public void RequestFrame()
    {
        if (Volatile.Read(ref _disposed) != 0)
            return;

        Interlocked.Exchange(
            ref _frameRequested,
            1);

        QueueDispatcher();
    }

    private void QueueDispatcher()
    {
        if (Volatile.Read(ref _disposed) != 0)
            return;

        if (Interlocked.CompareExchange(
                ref _dispatchQueued,
                1,
                0) != 0)
        {
            return;
        }

        if (_dispatcher.HasShutdownStarted)
        {
            Interlocked.Exchange(
                ref _dispatchQueued,
                0);

            return;
        }

        _dispatcher.BeginInvoke(
            DispatcherPriority.Background,
            new Action(ProcessRequest));
    }

    private void ProcessRequest()
    {
        Interlocked.Exchange(
            ref _dispatchQueued,
            0);

        if (Volatile.Read(ref _disposed) != 0)
            return;

        if (_isProcessing ||
            _timer.IsEnabled)
        {
            return;
        }

        if (Volatile.Read(
                ref _frameRequested) == 0)
        {
            return;
        }

        TimeSpan elapsed =
            _lastFrameTimestamp == 0
                ? _minimumInterval
                : Stopwatch.GetElapsedTime(
                    _lastFrameTimestamp);

        TimeSpan remaining =
            _minimumInterval - elapsed;

        if (remaining > TimeSpan.Zero)
        {
            _timer.Interval =
                remaining < TimeSpan.FromMilliseconds(1)
                    ? TimeSpan.FromMilliseconds(1)
                    : remaining;

            _timer.Start();

            return;
        }

        ProcessFrameAsync();
    }

    private void Timer_Tick(
        object? sender,
        EventArgs e)
    {
        _timer.Stop();

        ProcessRequest();
    }

    private async void ProcessFrameAsync()
    {
        if (Volatile.Read(ref _disposed) != 0 ||
            _isProcessing)
        {
            return;
        }

        if (Interlocked.Exchange(
                ref _frameRequested,
                0) == 0)
        {
            return;
        }

        _isProcessing = true;

        _lastFrameTimestamp =
            Stopwatch.GetTimestamp();

        try
        {
            await _processFrame();
        }
        catch (Exception ex)
        {
            if (Volatile.Read(ref _disposed) == 0)
            {
                _onError(ex);
            }
        }
        finally
        {
            _isProcessing = false;

            if (Volatile.Read(ref _disposed) == 0 &&
                Volatile.Read(ref _frameRequested) != 0)
            {
                QueueDispatcher();
            }
        }
    }

    public void Dispose()
    {
        _dispatcher.VerifyAccess();

        if (Interlocked.Exchange(
                ref _disposed,
                1) != 0)
        {
            return;
        }

        _timer.Stop();

        _timer.Tick -= Timer_Tick;

        Interlocked.Exchange(
            ref _frameRequested,
            0);
    }

    public void SetTargetFps(int fps)
    {
        _dispatcher.VerifyAccess();

        ObjectDisposedException.ThrowIf(
            Volatile.Read(ref _disposed) != 0,
            this);

        if (fps < 1 || fps > 60)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fps));
        }

        if (TargetFps == fps)
            return;

        TargetFps = fps;

        _minimumInterval =
            TimeSpan.FromMilliseconds(1000.0 / fps);

        _timer.Stop();

        ProcessRequest();

    }
}
