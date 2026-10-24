using UnityEngine;

namespace MiniGameKit.Core.Input
{
    /// <summary>Authoritative gesture/device configuration. CreateSettings fails fast on invalid assets.</summary>
    [CreateAssetMenu(fileName = "GestureSettings", menuName = "MiniGameKit/Input/Gesture Settings")]
    public sealed class GestureSettingsAsset : ScriptableObject
    {
        [SerializeField] private bool enableTouch = true;
        [SerializeField] private bool enableMouse = true;
        [SerializeField] private float tapMaxMovementPixels = 12f;
        [SerializeField] private float tapMaxSeconds = .3f;
        [SerializeField] private float swipeMinDistancePixels = 54f;
        [SerializeField] private float swipeMaxSeconds = .58f;
        [SerializeField] private float directionToleranceDegrees = 30f;

        /// <summary>Whether physical touches are forwarded for gesture recognition.</summary>
        public bool EnableTouch => enableTouch;
        /// <summary>Whether mouse gestures are enabled when no physical touch is present.</summary>
        public bool EnableMouse => enableMouse;

        /// <summary>Validates all serialized numeric settings before gameplay begins.</summary>
        public GestureSettings CreateSettings(float pixelScale = 1)
        {
            return new GestureSettings(tapMaxMovementPixels * pixelScale, tapMaxSeconds, swipeMinDistancePixels * pixelScale,
                swipeMaxSeconds, directionToleranceDegrees);
        }
    }
}
