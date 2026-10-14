using System;

namespace MiniGameKit.Core.Input
{
    /// <summary>Validated immutable snapshot produced by GestureSettingsAsset at composition time.</summary>
    public sealed class GestureSettings
    {
        /// <summary>Inclusive maximum excursion from the press origin for a tap.</summary>
        public float TapMaxMovementPixels { get; }
        /// <summary>Inclusive maximum unscaled press duration for a tap.</summary>
        public float TapMaxSeconds { get; }
        /// <summary>Inclusive minimum displacement that can emit a swipe.</summary>
        public float SwipeMinDistancePixels { get; }
        /// <summary>Inclusive maximum unscaled elapsed time for swipe emission.</summary>
        public float SwipeMaxSeconds { get; }
        /// <summary>Inclusive half-angle around each fixed screen axis, at most 45 degrees.</summary>
        public float DirectionToleranceDegrees { get; }
        internal double TapMaxMovementSquared { get; }
        internal double SwipeMinDistanceSquared { get; }
        internal double DirectionCosineSquared { get; }

        /// <summary>Validates finite thresholds and precomputes squared distances and axis cosine once.</summary>
        public GestureSettings(float tapMaxMovementPixels, float tapMaxSeconds,
            float swipeMinDistancePixels, float swipeMaxSeconds, float directionToleranceDegrees)
        {
            RequirePositive(tapMaxMovementPixels, nameof(tapMaxMovementPixels), true);
            RequirePositive(tapMaxSeconds, nameof(tapMaxSeconds));
            RequirePositive(swipeMinDistancePixels, nameof(swipeMinDistancePixels));
            RequirePositive(swipeMaxSeconds, nameof(swipeMaxSeconds));
            RequirePositive(directionToleranceDegrees, nameof(directionToleranceDegrees));
            if (swipeMinDistancePixels <= tapMaxMovementPixels)
                throw new ArgumentOutOfRangeException(nameof(swipeMinDistancePixels), "Swipe distance must exceed tap movement.");
            if (directionToleranceDegrees > 45f)
                throw new ArgumentOutOfRangeException(nameof(directionToleranceDegrees), "Axis tolerance cannot exceed 45 degrees.");
            TapMaxMovementPixels = tapMaxMovementPixels;
            TapMaxSeconds = tapMaxSeconds;
            SwipeMinDistancePixels = swipeMinDistancePixels;
            SwipeMaxSeconds = swipeMaxSeconds;
            DirectionToleranceDegrees = directionToleranceDegrees;
            TapMaxMovementSquared = (double)tapMaxMovementPixels * tapMaxMovementPixels;
            SwipeMinDistanceSquared = (double)swipeMinDistancePixels * swipeMinDistancePixels;
            double cosine = Math.Cos(directionToleranceDegrees * Math.PI / 180.0);
            DirectionCosineSquared = cosine * cosine;
        }

        private static void RequirePositive(float value, string name, bool allowZero = false)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0 || (!allowZero && value == 0))
                throw new ArgumentOutOfRangeException(name, "Gesture settings must be finite and within their supported range.");
        }
    }
}
