using System;

namespace ScreenPin.Services;

public interface IPausableSubscription : IDisposable
{
    bool IsPaused { get; }

    void Pause();

    void Resume();
}