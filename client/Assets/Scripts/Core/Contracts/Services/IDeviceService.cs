using UnityEngine;

namespace MiniGameKit.Core
{
    public interface IDeviceService
    {
        RuntimePlatform Platform { get; }
        bool IsMobile { get; }
        bool IsWebGL { get; }
        Rect SafeArea { get; }
        int TargetFrameRate { get; }

        /// <summary>Gets normalized display insets; force refresh after returning from the background.</summary>
        SafeAreaInsets GetSafeArea(bool forceRefresh = false);

        void ApplyFrameRatePolicy();
    }
}
