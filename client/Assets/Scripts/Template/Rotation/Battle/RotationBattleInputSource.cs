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
        private readonly RotationViewZoomGesture zoom;
        // A frame may contain the old contact's release and the new contact's press.
        private readonly PointerSample[] pointer = new PointerSample[2];
        private KeySample[] keys;
        private InputSourceFrame frame;
        private InputSourceFrame rawFrame;
        private int capturedFrame;
        private bool captured, ownsPointer;
        private int primaryId;
        private PointerDevice primaryDevice;
        public int FrameId => source.FrameId;
        public float ZoomFactor => zoom.Factor;
        public bool SuppressSinglePointer => zoom.SuppressPointer;
        internal bool HasActivity { get; private set; }
        public RotationBattleInputSource(IInputSource source, IPointerBlocker blocker = null, float wheelStep = .06f)
        { this.source = source; zoom = new RotationViewZoomGesture(blocker, wheelStep); }
        public void CancelZoomGesture() { zoom.Cancel(); ownsPointer = false; }
        public bool CanPress(int id)
        {
            Capture();
            if (zoom.SuppressPointer) return false;
            // UI buttons own their contacts independently from the board's primary pointer.
            for (int i = 0; i < rawFrame.PointerCount; i++)
            {
                var sample = rawFrame.GetPointer(i);
                if (sample.PointerId == id && sample.Phase != PointerPhase.Ended && sample.Phase != PointerPhase.Canceled)
                    return true;
            }
            return false;
        }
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
            var raw = rawFrame = source.Capture();
            HasActivity = raw.PointerCount > 0 || raw.ScrollDelta != 0;
            for (int i = 0; i < raw.KeyCount; i++) HasActivity |= raw.GetKey(i).IsHeld;
            zoom.Capture(raw);
            if (keys == null || keys.Length != raw.KeyCount) keys = new KeySample[raw.KeyCount];
            for (int i = 0; i < keys.Length; i++) keys[i] = raw.GetKey(i);
            bool touch = false;
            for (int i = 0; i < raw.PointerCount; i++) if (raw.GetPointer(i).Device == PointerDevice.Touch) touch = true;
            if (ownsPointer && primaryDevice == PointerDevice.Mouse && touch) ownsPointer = false;
            if (zoom.SuppressPointer) ownsPointer = false;
            int count = 0;
            if (ownsPointer)
            {
                for (int i = 0; i < raw.PointerCount; i++)
                {
                    var sample = raw.GetPointer(i);
                    if (sample.PointerId != primaryId || sample.Device != primaryDevice) continue;
                    pointer[0] = sample; count = 1;
                    if (sample.Phase == PointerPhase.Ended || sample.Phase == PointerPhase.Canceled) ownsPointer = false;
                    break;
                }
                if (count == 0) ownsPointer = false;
            }
            if (!ownsPointer && !zoom.SuppressPointer)
                for (int i = 0; i < raw.PointerCount; i++)
                {
                    var sample = raw.GetPointer(i);
                    if (sample.Phase != PointerPhase.Began || touch && sample.Device == PointerDevice.Mouse) continue;
                    primaryId = sample.PointerId; primaryDevice = sample.Device; ownsPointer = true;
                    pointer[count++] = sample;
                    break;
                }
            captured = true; capturedFrame = FrameId;
            return frame = new InputSourceFrame(raw.Time, raw.ScreenWidth, pointer, count, keys, keys.Length, raw.ScrollDelta, raw.ScrollPosition);
        }
    }

    internal sealed class RotationViewZoomGesture
    {
        private readonly IPointerBlocker blocker;
        private readonly float wheelStep;
        private readonly List<int> eligible = new List<int>(10);
        private bool multiTouch;
        private bool waitForRelease;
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
            PruneContacts(frame);
            int active = 0, candidates = 0;
            PointerSample first = default, second = default;
            for (int i = 0; i < frame.PointerCount; i++)
            {
                var pointer = frame.GetPointer(i);
                if (pointer.Device != PointerDevice.Touch) continue;
                if (pointer.Phase == PointerPhase.Ended || pointer.Phase == PointerPhase.Canceled) continue;
                active++;
                bool began = pointer.Phase == PointerPhase.Began;
                if (!began && !eligible.Contains(pointer.PointerId)) continue;
                // One UI hit test per candidate; contacts that began outside the board stay excluded.
                if (Blocked(pointer)) continue;
                if (began) eligible.Add(pointer.PointerId);
                if (candidates == 0 || pointer.PointerId < first.PointerId)
                { second = first; first = pointer; }
                else if (candidates == 1 || pointer.PointerId < second.PointerId) second = pointer;
                candidates++;
            }
            // Only contacts that began on the board can take over normal controls.
            // Keep a pinch consumed until its board contacts end, even if one leaves the board.
            multiTouch = (multiTouch || candidates >= 2) && eligible.Count > 0;
            waitForRelease &= active > 0;
            SuppressPointer = multiTouch || waitForRelease;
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
        private void PruneContacts(InputSourceFrame frame)
        {
            // Some platform transitions omit Ended/Canceled. A recycled ID also needs fresh ownership.
            for (int i = eligible.Count - 1; i >= 0; i--)
            {
                bool present = false;
                for (int j = 0; j < frame.PointerCount; j++)
                {
                    var pointer = frame.GetPointer(j);
                    if (pointer.Device == PointerDevice.Touch && pointer.PointerId == eligible[i]
                        && (pointer.Phase == PointerPhase.Moved || pointer.Phase == PointerPhase.Stationary))
                    { present = true; break; }
                }
                if (!present) eligible.RemoveAt(i);
            }
            if (eligible.Count == 0) multiTouch = false;
        }
        public void Cancel()
        {
            eligible.Clear(); previousDistance = 0; firstId = secondId = -1;
            multiTouch = false; waitForRelease = SuppressPointer = true; Factor = 1;
        }
    }
}
