using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace ScreenPin.Services;

public sealed class BrowserCaptureSessionManager
{
    private readonly ConcurrentDictionary<Guid, BrowserCaptureSession>
        _sessions = new();

    public int ActiveSessionCount => _sessions.Count;

    public Guid[] GetActiveSessionIds() => _sessions.Keys.ToArray();

    internal BrowserCaptureSession Create(
        Dispatcher dispatcher, CancellationToken cancellationToken, BrowserSelection selection = default)
    {
        var session = new BrowserCaptureSession(dispatcher, cancellationToken, selection);
        // Session IDs are generated internally and never reused.
        _sessions[session.Id] = session;
        return session;
    }

    public Task<bool> AddPinAsync(Guid sessionId)
    {
        return _sessions.TryGetValue(sessionId, out var session)
            ? session.AddPinAsync()
            : Task.FromResult(false);
    }

    public Task<bool> AddPinAsync(Guid sessionId, Int32Rect region)
    {
        return _sessions.TryGetValue(sessionId, out var session)
            ? session.AddPinAsync(region)
            : Task.FromResult(false);
    }

    public bool RequestStop(Guid sessionId)
    {
        if (!_sessions.TryGetValue(sessionId, out var session))
            return false;

        session.RequestStop();
        return true;
    }

    public void RequestStopAll()
    {
        foreach (var session in _sessions.Values)
            session.RequestStop();
    }

    // Only the owning receive loop calls this after packet processing ends.
    internal async ValueTask ReleaseAsync(BrowserCaptureSession session)
    {
        try
        {
            await session.DisposeAsync();
        }
        finally
        {
            _sessions.TryRemove(session.Id, out _);
        }
    }
}
