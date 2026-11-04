using System;
using System.Collections.Generic;
using MiniGameKit.Core.Input;
using UnityEngine;

namespace Rotation.Battle
{
    /// <summary>Shares the last hit test only during one synchronous input capture, before UI actions run.</summary>
    internal sealed class RotationInputBlocker : IPointerBlocker
    {
        private readonly IPointerBlocker blocker;
        private bool capturing, hasResult, blocked;
        private int pointerId;
        private Vector2 position;
        public RotationInputBlocker(IPointerBlocker blocker)
        { this.blocker = blocker ?? throw new ArgumentNullException(nameof(blocker)); }
        public InputFrame Capture(InputService input, bool gesturesEnabled)
        {
            capturing = true; hasResult = false;
            try { return input.Capture(gesturesEnabled); }
            // Never retain results until the next frame: a popup may change UI later in this frame.
            finally { capturing = false; hasResult = false; }
        }
        public bool IsBlocked(int id, Vector2 point)
        {
            if (!capturing) return blocker.IsBlocked(id, point);
            if (hasResult && pointerId == id && position.Equals(point)) return blocked;
            bool result = blocker.IsBlocked(id, point);
            pointerId = id; position = point; blocked = result; hasResult = true;
            return result;
        }
    }

    /// <summary>Routes pinch/wheel zoom separately from single-pointer commands and board gestures.</summary>
    public sealed class RotationBattleInputSource : IInputSource
    {
        private readonly IInputSource source;
        private readonly IPointerBlocker blocker;
        private readonly RotationViewZoomGesture zoom;
        private readonly PointerSample[] pointer = new PointerSample[1];
        private KeySample[] keys;
        private InputSourceFrame frame;
        private int capturedFrame;
        private bool captured, ownsPointer, releaseNextFrame;
        private int primaryId;
        private PointerDevice primaryDevice;
        public int FrameId => source.FrameId;
        public float ZoomFactor => zoom.Factor;
        public bool SuppressSinglePointer => zoom.SuppressPointer;
        public bool CancelPendingTap { get; private set; }
        public RotationBattleInputSource(IInputSource source, IPointerBlocker blocker = null, float wheelStep = .06f)
        { this.source = source; this.blocker = blocker; zoom = new RotationViewZoomGesture(blocker, wheelStep); }
        public void CancelZoomGesture() { zoom.Cancel(); ownsPointer = releaseNextFrame = false; }
        public bool CanPress(int id) { Capture(); return ownsPointer && primaryId == id; }
        public bool IsKeyHeld(UnityEngine.KeyCode key)
        {
            var sampled = Capture();
            for (int i = 0; i < sampled.KeyCount; i++)
                if (sampled.GetKey(i).Key == key) return sampled.GetKey(i).IsHeld;
            return false;
        }
        public InputSourceFrame Capture()
        {
            if (captured && capturedFrame == FrameId) return frame;
            CancelPendingTap = false;
            if (releaseNextFrame) { ownsPointer = false; releaseNextFrame = false; }
            var raw = source.Capture();
            zoom.Capture(raw);
            if (keys == null || keys.Length != raw.KeyCount) keys = new KeySample[raw.KeyCount];
            for (int i = 0; i < keys.Length; i++) keys[i] = raw.GetKey(i);
            bool touch = false;
            for (int i = 0; i < raw.PointerCount; i++) if (raw.GetPointer(i).Device == PointerDevice.Touch) touch = true;
            if (ownsPointer && primaryDevice == PointerDevice.Mouse && touch) { ownsPointer = false; CancelPendingTap = true; }
            if (zoom.SuppressPointer) ownsPointer = releaseNextFrame = false;
            if (!ownsPointer && !zoom.SuppressPointer)
                for (int i = 0; i < raw.PointerCount; i++)
                {
                    var sample = raw.GetPointer(i);
                    if (sample.Phase != PointerPhase.Began || touch && sample.Device == PointerDevice.Mouse) continue;
                    primaryId = sample.PointerId; primaryDevice = sample.Device; ownsPointer = true; break;
                }
            int count = 0;
            if (ownsPointer)
            {
                for (int i = 0; i < raw.PointerCount; i++)
                {
                    var sample = raw.GetPointer(i);
                    if (sample.PointerId != primaryId || sample.Device != primaryDevice) continue;
                    pointer[0] = sample; count = 1;
                    CancelPendingTap |= sample.Phase == PointerPhase.Canceled
                        || blocker != null && blocker.IsBlocked(sample.PointerId, sample.Position);
                    releaseNextFrame = sample.Phase == PointerPhase.Ended || sample.Phase == PointerPhase.Canceled;
                    break;
                }
                if (count == 0) { ownsPointer = false; CancelPendingTap = true; }
            }
            captured = true; capturedFrame = FrameId;
            return frame = new InputSourceFrame(raw.Time, raw.ScreenWidth, pointer, count, keys, keys.Length, raw.ScrollDelta, raw.ScrollPosition);
        }
    }

    internal sealed class RotationViewZoomGesture
    {
        private readonly IPointerBlocker blocker;
        private readonly float wheelStep;
        private readonly HashSet<int> eligible = new HashSet<int>();
        private bool multiTouch;
        private int firstId = -1, secondId = -1;
        private float previousDistance;
        public float Factor { get; private set; } = 1;
        public bool SuppressPointer { get; private set; }
        public RotationViewZoomGesture(IPointerBlocker blocker, float wheelStep)
        { this.blocker = blocker; this.wheelStep = wheelStep; }
        private bool Blocked(PointerSample pointer) => blocker != null && blocker.IsBlocked(pointer.PointerId, pointer.Position);
        public void Capture(InputSourceFrame frame)
        {
            Factor = 1;
            int active = 0, candidates = 0;
            PointerSample first = default, second = default;
            for (int i = 0; i < frame.PointerCount; i++)
            {
                var pointer = frame.GetPointer(i);
                if (pointer.Device != PointerDevice.Touch) continue;
                if (pointer.Phase == PointerPhase.Ended || pointer.Phase == PointerPhase.Canceled)
                { eligible.Remove(pointer.PointerId); continue; }
                active++;
                if (pointer.Phase == PointerPhase.Began && !Blocked(pointer)) eligible.Add(pointer.PointerId);
                if (!eligible.Contains(pointer.PointerId) || Blocked(pointer)) continue;
                if (candidates == 0 || pointer.PointerId < first.PointerId)
                { second = first; first = pointer; }
                else if (candidates == 1 || pointer.PointerId < second.PointerId) second = pointer;
                candidates++;
            }
            SuppressPointer = multiTouch || active >= 2;
            multiTouch = SuppressPointer && active > 0;
            if (candidates >= 2)
            {
                float distance = Vector2.Distance(first.Position, second.Position);
                if (firstId == first.PointerId && secondId == second.PointerId && previousDistance >= 10 && distance >= 10)
                    Factor = (float)Math.Sqrt(distance / previousDistance);
                firstId = first.PointerId; secondId = second.PointerId; previousDistance = distance;
            }
            else { firstId = secondId = -1; previousDistance = 0; }
            if (active == 0)
            {
                eligible.Clear();
                if (frame.ScrollDelta != 0 && (blocker == null || !blocker.IsBlocked(-1, frame.ScrollPosition)))
                    Factor = (float)Math.Pow(1 + wheelStep, frame.ScrollDelta);
            }
        }
        public void Cancel()
        {
            eligible.Clear(); previousDistance = 0; firstId = secondId = -1;
            multiTouch = SuppressPointer = true; Factor = 1;
        }
    }
}
