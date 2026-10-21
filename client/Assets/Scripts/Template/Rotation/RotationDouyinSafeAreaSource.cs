using MiniGameKit.Core;
#if UNITY_WEBGL && ROTATION_DOUYIN && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using UnityEngine;
#endif

namespace Rotation
{
    /// <summary>抖音窗口与胶囊使用同一组逻辑像素，归一化后交给通用 UI 安全区组件。</summary>
    public sealed class RotationDouyinSafeAreaSource : IScreenSafeAreaSource
    {
#if UNITY_WEBGL && ROTATION_DOUYIN && !UNITY_EDITOR
        [Serializable]
        private sealed class WindowMetrics
        {
            public int ok;
            public float width, height, left, right, top, bottom, menuBottom;
        }

        private int screenWidth, screenHeight;
        private int lastRefreshFrame = -1;
        private float nextRefresh;
        private bool hasAttempt, hasInsets, warned;
        private SafeAreaInsets cachedInsets;

        [DllImport("__Internal")]
        private static extern string RotationDouyinGetWindowMetrics();
#endif

        public bool TryGetSafeArea(bool forceRefresh, out SafeAreaInsets insets)
        {
#if UNITY_WEBGL && ROTATION_DOUYIN && !UNITY_EDITOR
            bool resized = screenWidth != Screen.width || screenHeight != Screen.height;
            if (hasAttempt && !resized
                && (lastRefreshFrame == Time.frameCount || (!forceRefresh && Time.unscaledTime < nextRefresh)))
            {
                insets = cachedInsets;
                return hasInsets;
            }

            hasAttempt = true;
            screenWidth = Screen.width;
            screenHeight = Screen.height;
            lastRefreshFrame = Time.frameCount;
            nextRefresh = Time.unscaledTime + 1f;
            if (resized) hasInsets = false;
            try
            {
                var info = JsonUtility.FromJson<WindowMetrics>(RotationDouyinGetWindowMetrics());
                if (info == null || info.ok != 1)
                    throw new InvalidOperationException("Douyin returned no window metrics.");
                float menuBottom = info.menuBottom;
                if (menuBottom <= 0f && hasInsets)
                    menuBottom = cachedInsets.MenuButtonBottom * info.height;
                if (!SafeAreaInsets.TryCreate(info.width, info.height, info.left, info.right,
                        info.top, info.bottom, menuBottom, out SafeAreaInsets freshInsets))
                    throw new InvalidOperationException("Douyin returned invalid safe-area bounds.");
                cachedInsets = freshInsets;
                hasInsets = true;
                warned = false;
            }
            catch (Exception error)
            {
                if (!warned)
                    Debug.LogWarning("[RotationDouyinSafeAreaSource] Retrying with "
                        + (hasInsets ? "cached" : "Unity") + " safe area: " + error.Message);
                warned = true;
            }
            insets = cachedInsets;
            return hasInsets;
#else
            insets = default;
            return false;
#endif
        }
    }
}
