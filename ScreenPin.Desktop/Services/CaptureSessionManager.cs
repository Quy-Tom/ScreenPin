using System;
using System.Collections.Generic;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

using ScreenPin.Models;
using ScreenPin.Native;

namespace ScreenPin.Services;

public sealed class CaptureSessionManager
{
    public static CaptureSessionManager Instance { get; }
        = new();

    private readonly Dispatcher _dispatcher =
        Dispatcher.CurrentDispatcher;

    private readonly Dictionary<IntPtr, CaptureEntry>
        _sessions = new();

    private CaptureSessionManager()
    {
    }

    public int ActiveSessionCount => _sessions.Count;

    internal sealed class CaptureEntry
    {
        public required CaptureSource Source { get; init; }

        public required LiveCaptureService Service { get; init; }

        public int ReferenceCount { get; set; }

        public bool IsClosed { get; set; }
    }

    public CaptureLease Acquire(CaptureSource source)
    {
        _dispatcher.VerifyAccess();

        if (_sessions.TryGetValue(
            source.Handle,
            out var existing))
        {
            if (!existing.IsClosed &&
                existing.Source.ProcessId == source.ProcessId)
            {
                existing.ReferenceCount++;

                System.Diagnostics.Debug.WriteLine(
                    $"[Capture] Reuse HWND: {source.Handle}, " +
                    $"References: {existing.ReferenceCount}");

                return new CaptureLease(this, existing);
            }

            RemoveSession(existing);
        }

        var captureItem =
            WindowCaptureInterop.CreateForWindow(
                source.Handle);

        var service = new LiveCaptureService();

        var entry = new CaptureEntry
        {
            Source = source,

            Service = service,

            ReferenceCount = 1
        };

        service.SourceClosed += () =>
        {
            RemoveSession(entry);
        };

        service.CaptureFailed += _ =>
        {
            RemoveSession(entry);
        };

        _sessions.Add(source.Handle, entry);

        try
        {
            service.Start(captureItem);

            System.Diagnostics.Debug.WriteLine(
                $"[Capture] New HWND: {source.Handle}, " +
                $"Sessions: {_sessions.Count}");

            return new CaptureLease(this, entry);
        }
        catch
        {
            RemoveSession(entry);

            throw;
        }
    }

    private void Release(CaptureEntry entry)
    {
        _dispatcher.VerifyAccess();

        if (entry.IsClosed)
            return;

        entry.ReferenceCount--;

        System.Diagnostics.Debug.WriteLine(
            $"[Capture] Release HWND: {entry.Source.Handle}, " +
            $"References: {entry.ReferenceCount}");

        if (entry.ReferenceCount <= 0)
        {
            RemoveSession(entry);
        }
    }

    private void RemoveSession(CaptureEntry entry)
    {
        if (entry.IsClosed)
            return;

        entry.IsClosed = true;

        if (_sessions.TryGetValue(
            entry.Source.Handle,
            out var current) &&
            ReferenceEquals(current, entry))
        {
            _sessions.Remove(entry.Source.Handle);
        }

        entry.ReferenceCount = 0;

        entry.Service.Dispose();

        System.Diagnostics.Debug.WriteLine(
            $"[Capture] Removed HWND: {entry.Source.Handle}, " +
            $"Sessions: {_sessions.Count}");
    }

    public sealed class CaptureLease : IDisposable
    {
        private readonly CaptureSessionManager _manager;

        private CaptureEntry? _entry;

        internal CaptureLease(
            CaptureSessionManager manager,
            CaptureEntry entry)
        {
            _manager = manager;

            _entry = entry;
        }

        public LiveCaptureService Service =>
            _entry?.Service
            ?? throw new ObjectDisposedException(
                nameof(CaptureLease));

        public BitmapSource? LatestFrame =>
            _entry?.Service.LatestFullFrame;

        public int ReferenceCount =>
            _entry?.ReferenceCount ?? 0;

        public bool IsClosed =>
            _entry == null || _entry.IsClosed;

        public void Dispose()
        {
            if (_entry == null)
                return;

            _manager._dispatcher.VerifyAccess();

            var entry = _entry;

            _entry = null;

            _manager.Release(entry);
        }
    }

    public void SetTargetFps(int fps)
    {
        _dispatcher.VerifyAccess();

        if (fps < 1 || fps > 60)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fps));
        }

        foreach (var entry in _sessions.Values.ToArray())
        {
            if (entry.IsClosed)
                continue;

            entry.Service.SetTargetFps(fps);
        }

        System.Diagnostics.Debug.WriteLine(
            $"[Capture Manager] Target FPS updated: {fps}");
    }
}