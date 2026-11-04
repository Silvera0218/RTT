using MiniGameKit.Core.Input;
using UnityEngine;

namespace Rotation.Battle
{
    public enum RotationTapResult { None, Single, Double }

    /// <summary>Reserves a double on the second press; only a qualified release can drop.</summary>
    public sealed class RotationDoubleTap
    {
        private enum TapState { Idle, Waiting, SecondHeld }
        private TapState state;
        private double releasedAt, pressedAt, lastTime;
        private Vector2 position, pressPosition;
        private PointerDevice device;
        private int pointerId, pieceSerial;
        private bool singleEligible;
        public bool HasPending => state != TapState.Idle;

        // Reuses the routed sample and recognizer result; no extra polling or UI hit tests.
        public RotationTapResult Advance(InputSourceFrame sample, InputFrame frame, int serial,
            bool canceled, float seconds, float distance, GestureSettings settings)
        {
            double now = sample.Time;
            if (canceled || HasPending && (serial != pieceSerial || now < lastTime)
                || frame.HasGesture && frame.Gesture.Kind == InputGestureKind.Swipe)
            { Reset(); return RotationTapResult.None; }
            lastTime = now;
            if (state == TapState.SecondHeld)
            {
                if (sample.PointerCount != 1) { Reset(); return RotationTapResult.None; }
                var held = sample.GetPointer(0);
                Vector2 delta = held.Position - pressPosition;
                if (held.PointerId != pointerId || held.Device != device
                    || held.Phase == PointerPhase.Canceled || held.Phase == PointerPhase.Began
                    || (float)(now - pressedAt) > settings.TapMaxSeconds
                    || (double)delta.x * delta.x + (double)delta.y * delta.y
                        > (double)settings.TapMaxMovementPixels * settings.TapMaxMovementPixels)
                { Reset(); return RotationTapResult.None; }
                if (held.Phase != PointerPhase.Ended) return RotationTapResult.None;
                bool qualified = frame.HasGesture && frame.Gesture.Kind == InputGestureKind.Tap
                    && frame.Gesture.PointerId == pointerId;
                Reset();
                return qualified ? RotationTapResult.Double : RotationTapResult.None;
            }
            if (sample.PointerCount != 1) return RotationTapResult.None;
            var pointer = sample.GetPointer(0);
            if (state == TapState.Waiting && pointer.Phase == PointerPhase.Began)
            {
                if (pointer.Device == device && now - releasedAt <= seconds
                    && (pointer.Position - position).sqrMagnitude <= distance * distance)
                {
                    state = TapState.SecondHeld;
                    pressedAt = now; pressPosition = pointer.Position; pointerId = pointer.PointerId;
                    return RotationTapResult.None;
                }
                // A late, distant or different-device press starts an independent gesture.
                Reset(); singleEligible = true; return RotationTapResult.Single;
            }
            if (pointer.Phase == PointerPhase.Began) singleEligible = true;
            if (pointer.Phase == PointerPhase.Ended)
            {
                // A canceled combination's release cannot restart a single without a fresh press.
                if (singleEligible && frame.HasGesture && frame.Gesture.Kind == InputGestureKind.Tap)
                {
                    state = TapState.Waiting; releasedAt = now; position = frame.Gesture.StartPosition;
                    device = pointer.Device; pieceSerial = serial;
                }
                singleEligible = false;
            }
            return RotationTapResult.None;
        }
        public bool ConsumeSingle(double now, float seconds)
        {
            if (!HasPending) return false;
            if (now < lastTime) { Reset(); return false; }
            // Advance runs first, so a press at the inclusive deadline can reserve the double.
            if (state != TapState.Waiting || now - releasedAt <= seconds) return false;
            Reset(); return true;
        }
        public void Reset() { state = TapState.Idle; singleEligible = false; }
    }
}
