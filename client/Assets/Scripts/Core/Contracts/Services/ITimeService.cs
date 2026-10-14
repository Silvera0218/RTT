using System;

namespace MiniGameKit.Core
{
    public interface ITimeService : IDisposable
    {
        float DeltaTime { get; }
        float UnscaledDeltaTime { get; }
        float FixedDeltaTime { get; }
        float Time { get; }
        float UnscaledTime { get; }
        float TimeScale { get; }
        bool IsPaused { get; }

        void SetTimeScale(float scale);
        void Pause();
        void Resume();
        void Reset();
    }
}
