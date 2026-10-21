using MiniGameKit.Core;
#if UNITY_WEBGL && ROTATION_WECHAT && !UNITY_EDITOR
using System;
using UnityEngine;
using WeChatWASM;
#endif

namespace MiniGameKit.Wechat
{
    /// <summary>Shared, throttled WeChat metrics reader. Owns no SDK callbacks or Unity objects.</summary>
    public sealed class WechatScreenSafeAreaSource : IScreenSafeAreaSource
    {
#if UNITY_WEBGL && ROTATION_WECHAT && !UNITY_EDITOR
        private const float RefreshIntervalSeconds = 1f;
        private int screenWidth;
        private int screenHeight;
        private float nextRefresh;
        private bool hasAttempt;
        private bool hasInsets;
        private bool warned;
        private SafeAreaInsets cachedInsets;
#endif

        public bool TryGetSafeArea(bool forceRefresh, out SafeAreaInsets insets)
        {
#if UNITY_WEBGL && ROTATION_WECHAT && !UNITY_EDITOR
            if (!forceRefresh && hasAttempt && screenWidth == Screen.width && screenHeight == Screen.height
                && Time.unscaledTime < nextRefresh)
            {
                insets = cachedInsets;
                return hasInsets;
            }

            hasAttempt = true;
            screenWidth = Screen.width;
            screenHeight = Screen.height;
            nextRefresh = Time.unscaledTime + RefreshIntervalSeconds;
            hasInsets = false;
            try
            {
                var info = WX.GetWindowInfo();
                var safe = info?.safeArea;
                if (safe == null)
                    throw new InvalidOperationException("GetWindowInfo returned no safe area.");

                float capsuleBottom = 0f;
                try
                {
                    var capsule = WX.GetMenuButtonBoundingClientRect();
                    if (capsule != null) capsuleBottom = Convert.ToSingle(capsule.bottom);
                }
                catch (Exception)
                {
                    // Capsule availability is optional. The periodic refresh retries it independently.
                }

                // safeArea and the capsule use top-left screen coordinates, not Unity render pixels.
                hasInsets = SafeAreaInsets.TryCreate(Convert.ToSingle(info.screenWidth), Convert.ToSingle(info.screenHeight),
                    Convert.ToSingle(safe.left), Convert.ToSingle(safe.right), Convert.ToSingle(safe.top),
                    Convert.ToSingle(safe.bottom), capsuleBottom, out cachedInsets);
                if (!hasInsets) throw new InvalidOperationException("GetWindowInfo returned invalid safe-area bounds.");
                warned = false;
            }
            catch (Exception exception)
            {
                if (!warned)
                    Debug.LogWarning("[WechatScreenSafeAreaSource] Using Unity safe area until the next retry: " + exception.Message);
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
