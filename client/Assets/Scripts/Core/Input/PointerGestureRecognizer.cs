using System;
using UnityEngine;

namespace MiniGameKit.Core.Input
{
    /// <summary>Pure state machine; uses injected sample time and never polls Unity input/time.</summary>
    internal sealed class PointerGestureRecognizer
    {
        private readonly GestureSettings settings;
        private int pointerId;
        private Vector2 startPosition;
        private double startTime;
        private double maxMovementSquared;
        private bool consumed;
        internal bool IsConsumed => consumed;

        internal PointerGestureRecognizer(GestureSettings settings) { this.settings = settings; }

        internal void Begin(PointerSample pointer, double time)
        {
            pointerId = pointer.PointerId;
            startPosition = pointer.Position;
            startTime = time;
            maxMovementSquared = 0;
            consumed = false;
        }

        internal void Cancel() { consumed = true; }

        internal bool Advance(PointerSample pointer, double time, out InputGesture gesture)
        {
            gesture = default;
            if (consumed) return false;
            float duration = (float)(time - startTime);
            if (pointer.Phase == PointerPhase.Canceled || duration < 0)
            {
                Cancel();
                return false;
            }
            Vector2 delta = pointer.Position - startPosition;
            double xSquared = (double)delta.x * delta.x;
            double ySquared = (double)delta.y * delta.y;
            double distanceSquared = xSquared + ySquared;
            maxMovementSquared = Math.Max(maxMovementSquared, distanceSquared);
            bool down = delta.y < 0 && ySquared > xSquared;
            double minimumSquared = down ? settings.DownSwipeMinDistanceSquared : settings.SwipeMinDistanceSquared;
            double cosineSquared = down ? settings.DownSwipeCosineSquared : settings.DirectionCosineSquared;
            float maximumSeconds = down ? settings.DownSwipeMaxSeconds : settings.SwipeMaxSeconds;
            if (distanceSquared >= minimumSquared && duration <= maximumSeconds)
            {
                double dominantSquared = Math.Max(xSquared, ySquared);
                // Float screen coordinates incur rounding at exactly +/- tolerance. This only
                // compensates that rounding; the test suite checks 30.01 degrees is rejected.
                if (dominantSquared >= distanceSquared * (cosineSquared - 0.0000001))
                {
                    InputDirection direction = xSquared >= ySquared
                        ? (delta.x < 0 ? InputDirection.Left : InputDirection.Right)
                        : (delta.y < 0 ? InputDirection.Down : InputDirection.Up);
                    gesture = new InputGesture(InputGestureKind.Swipe, direction, pointerId,
                        startPosition, pointer.Position, duration);
                    consumed = true;
                    return true;
                }
            }
            if (pointer.Phase != PointerPhase.Ended) return false;
            consumed = true;
            if (duration > settings.TapMaxSeconds || maxMovementSquared > settings.TapMaxMovementSquared)
                return false;
            gesture = new InputGesture(InputGestureKind.Tap, InputDirection.None, pointerId,
                startPosition, pointer.Position, duration);
            return true;
        }
    }
}
