using System;
using MiniGameKit.Core;
using UnityEngine;

namespace MiniGameKit.Core
{
    internal interface ITimeSource
    {
        float DeltaTime { get; }
        float UnscaledDeltaTime { get; }
        float FixedDeltaTime { get; }
        float Time { get; }
        float UnscaledTime { get; }
        float TimeScale { get; set; }
    }

    public sealed class TimeService : ITimeService
    {
        private readonly ITimeSource source;
        private float scaleBeforePause = 1f;
        private bool isDisposed;

        public TimeService()
            : this(new UnityTimeSource())
        {
        }

        internal TimeService(ITimeSource source)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
        }

        public float DeltaTime => source.DeltaTime;
        public float UnscaledDeltaTime => source.UnscaledDeltaTime;
        public float FixedDeltaTime => source.FixedDeltaTime;
        public float Time => source.Time;
        public float UnscaledTime => source.UnscaledTime;
        public float TimeScale => source.TimeScale;
        public bool IsPaused { get; private set; }

        public void SetTimeScale(float scale)
        {
            ThrowIfDisposed();
            if (scale < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(scale));
            }

            source.TimeScale = scale;
            IsPaused = scale == 0f;
            if (!IsPaused)
            {
                scaleBeforePause = scale;
            }
        }

        public void Pause()
        {
            ThrowIfDisposed();
            if (IsPaused)
            {
                return;
            }

            scaleBeforePause = source.TimeScale > 0f ? source.TimeScale : 1f;
            source.TimeScale = 0f;
            IsPaused = true;
        }

        public void Resume()
        {
            ThrowIfDisposed();
            if (!IsPaused)
            {
                return;
            }

            source.TimeScale = scaleBeforePause > 0f ? scaleBeforePause : 1f;
            IsPaused = false;
        }

        public void Reset()
        {
            ThrowIfDisposed();
            source.TimeScale = 1f;
            scaleBeforePause = 1f;
            IsPaused = false;
        }

        public void Dispose()
        {
            if (isDisposed)
            {
                return;
            }

            source.TimeScale = 1f;
            scaleBeforePause = 1f;
            IsPaused = false;
            isDisposed = true;
        }

        private void ThrowIfDisposed()
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException(nameof(TimeService));
            }
        }

        private sealed class UnityTimeSource : ITimeSource
        {
            public float DeltaTime => UnityEngine.Time.deltaTime;
            public float UnscaledDeltaTime => UnityEngine.Time.unscaledDeltaTime;
            public float FixedDeltaTime => UnityEngine.Time.fixedDeltaTime;
            public float Time => UnityEngine.Time.time;
            public float UnscaledTime => UnityEngine.Time.unscaledTime;

            public float TimeScale
            {
                get => UnityEngine.Time.timeScale;
                set => UnityEngine.Time.timeScale = value;
            }
        }
    }
}
