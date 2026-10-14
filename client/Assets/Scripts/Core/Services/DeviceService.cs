using System;
using MiniGameKit.Core;
using UnityEngine;

namespace MiniGameKit.Core
{
    internal interface IDeviceInfoSource
    {
        RuntimePlatform Platform { get; }
        bool IsMobile { get; }
        bool IsWebGL { get; }
        Rect SafeArea { get; }
        int ScreenWidth { get; }
        int ScreenHeight { get; }
        void SetTargetFrameRate(int value);
    }

    public sealed class DeviceService : IDeviceService
    {
        private readonly IDeviceInfoSource source;
        private readonly IScreenSafeAreaSource safeAreaSource;

        public DeviceService(int targetFrameRate = 60, IScreenSafeAreaSource safeAreaSource = null)
            : this(new UnityDeviceInfoSource(), targetFrameRate, safeAreaSource)
        {
        }

        internal DeviceService(IDeviceInfoSource source, int targetFrameRate, IScreenSafeAreaSource safeAreaSource = null)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
            this.safeAreaSource = safeAreaSource;
            if (targetFrameRate <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(targetFrameRate));
            }

            TargetFrameRate = targetFrameRate;
        }

        public RuntimePlatform Platform => source.Platform;
        public bool IsMobile => source.IsMobile;
        public bool IsWebGL => source.IsWebGL;
        public Rect SafeArea => source.SafeArea;
        public int TargetFrameRate { get; }

        public SafeAreaInsets GetSafeArea(bool forceRefresh = false)
        {
            if (safeAreaSource != null && safeAreaSource.TryGetSafeArea(forceRefresh, out SafeAreaInsets platformInsets))
                return platformInsets;

            Rect safe = source.SafeArea;
            SafeAreaInsets.TryCreate(source.ScreenWidth, source.ScreenHeight,
                safe.xMin, safe.xMax, source.ScreenHeight - safe.yMax, source.ScreenHeight - safe.yMin,
                0f, out SafeAreaInsets unityInsets);
            return unityInsets;
        }

        public void ApplyFrameRatePolicy()
        {
            source.SetTargetFrameRate(TargetFrameRate);
        }

        private sealed class UnityDeviceInfoSource : IDeviceInfoSource
        {
            public RuntimePlatform Platform => UnityEngine.Application.platform;
            public bool IsMobile => UnityEngine.Application.isMobilePlatform;

            public bool IsWebGL
            {
                get
                {
#if UNITY_WEBGL && !UNITY_EDITOR
                    return true;
#else
                    return false;
#endif
                }
            }

            public Rect SafeArea => Screen.safeArea;
            public int ScreenWidth => Screen.width;
            public int ScreenHeight => Screen.height;

            public void SetTargetFrameRate(int value)
            {
                UnityEngine.Application.targetFrameRate = value;
            }
        }
    }
}
