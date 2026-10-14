using UnityEngine;

namespace MiniGameKit.Core.Input
{
    /// <summary>One recognized gesture in screen pixels and unscaled seconds.</summary>
    public readonly struct InputGesture
    {
        /// <summary>Recognized tap or swipe; valid when InputFrame.HasGesture is true.</summary>
        public InputGestureKind Kind { get; }
        /// <summary>Fixed screen axis for swipes; None for taps.</summary>
        public InputDirection Direction { get; }
        /// <summary>Originating touch ID or -1 for mouse.</summary>
        public int PointerId { get; }
        /// <summary>Initial press position in screen pixels.</summary>
        public Vector2 StartPosition { get; }
        /// <summary>Position when the gesture was emitted, in screen pixels.</summary>
        public Vector2 Position { get; }
        /// <summary>Screen displacement from press to emission.</summary>
        public Vector2 Delta => Position - StartPosition;
        /// <summary>Unscaled elapsed seconds from press to emission.</summary>
        public float Duration { get; }

        /// <summary>Creates a value snapshot; direction mapping remains the caller's responsibility.</summary>
        public InputGesture(InputGestureKind kind, InputDirection direction, int pointerId,
            Vector2 startPosition, Vector2 position, float duration)
        {
            Kind = kind;
            Direction = direction;
            PointerId = pointerId;
            StartPosition = startPosition;
            Position = position;
            Duration = duration;
        }
    }
}
