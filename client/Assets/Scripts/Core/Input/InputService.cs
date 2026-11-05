using System;
using UnityEngine;

namespace MiniGameKit.Core.Input
{
    /// <summary>Shared frame cache, primary-pointer ownership and reset boundary. Dependencies
    /// are borrowed; Dispose invalidates only this service and is idempotent.</summary>
    public sealed class InputService : IInputService
    {
        private readonly IInputSource source;
        private readonly IPointerBlocker blocker;
        private readonly PointerGestureRecognizer recognizer;
        private InputSourceFrame sourceFrame;
        private InputFrame cachedFrame;
        private int capturedFrameId;
        private bool hasSourceFrame;
        private bool frameProcessed;
        private bool disposed;
        private bool ownsPointer;
        private int primaryPointerId;
        private PointerDevice primaryDevice;
        private KeyCode[] pressedKeys = Array.Empty<KeyCode>();
        private bool[] suppressedKeys = Array.Empty<bool>();

        /// <summary>Creates a service with borrowed polling/UI dependencies and an immutable settings snapshot.</summary>
        public InputService(IInputSource source, IPointerBlocker blocker, GestureSettings settings)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
            this.blocker = blocker ?? throw new ArgumentNullException(nameof(blocker));
            recognizer = new PointerGestureRecognizer(settings ?? throw new ArgumentNullException(nameof(settings)));
        }

        /// <inheritdoc />
        public InputFrame Capture(bool gesturesEnabled)
        {
            ThrowIfDisposed();
            CaptureSource();
            if (!gesturesEnabled)
            {
                CancelPointer();
                cachedFrame = cachedFrame.WithoutGesture();
            }
            if (frameProcessed) return cachedFrame;
            int keyCount = CaptureKeys();
            InputGesture gesture = default;
            bool hasGesture = gesturesEnabled && CaptureGesture(out gesture);
            cachedFrame = new InputFrame(hasGesture, gesture, sourceFrame.ScreenWidth, pressedKeys, keyCount);
            frameProcessed = true;
            return cachedFrame;
        }

        /// <inheritdoc />
        public void Reset()
        {
            // Scene scope disposal can precede the player's OnDisable/OnDestroy cleanup.
            if (disposed) return;
            CaptureSource();
            CancelPointer();
            for (int i = 0; i < sourceFrame.KeyCount; i++)
                suppressedKeys[i] = sourceFrame.GetKey(i).IsHeld;
            Array.Clear(pressedKeys, 0, pressedKeys.Length);
            cachedFrame = new InputFrame(false, default, sourceFrame.ScreenWidth, pressedKeys, 0);
            frameProcessed = true;
        }

        /// <summary>Invalidates the service and clears borrowed frame state. Repeated calls are safe.</summary>
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            CancelPointer();
            Array.Clear(pressedKeys, 0, pressedKeys.Length);
            sourceFrame = default;
            cachedFrame = default;
        }

        private void CaptureSource()
        {
            int frameId = source.FrameId;
            if (hasSourceFrame && capturedFrameId == frameId) return;
            sourceFrame = source.Capture();
            if (!hasSourceFrame)
            {
                pressedKeys = new KeyCode[sourceFrame.KeyCount];
                suppressedKeys = new bool[sourceFrame.KeyCount];
            }
            else if (sourceFrame.KeyCount != suppressedKeys.Length)
                throw new InvalidOperationException("Input source registered key count changed during its lifetime.");
            capturedFrameId = frameId;
            hasSourceFrame = true;
            frameProcessed = false;
        }

        private int CaptureKeys()
        {
            int count = 0;
            for (int i = 0; i < sourceFrame.KeyCount; i++)
            {
                KeySample key = sourceFrame.GetKey(i);
                if (suppressedKeys[i])
                {
                    if (!key.IsHeld) suppressedKeys[i] = false;
                    continue;
                }
                if (key.IsPressed) pressedKeys[count++] = key.Key;
            }
            return count;
        }

        private bool CaptureGesture(out InputGesture gesture)
        {
            gesture = default;
            bool hasTouch = false;
            for (int i = 0; i < sourceFrame.PointerCount; i++)
            {
                if (sourceFrame.GetPointer(i).Device != PointerDevice.Touch) continue;
                hasTouch = true;
                break;
            }
            if (ownsPointer && primaryDevice == PointerDevice.Mouse && hasTouch) CancelPointer();
            if (ownsPointer)
            {
                for (int i = 0; i < sourceFrame.PointerCount; i++)
                {
                    PointerSample pointer = sourceFrame.GetPointer(i);
                    if (pointer.PointerId != primaryPointerId || pointer.Device != primaryDevice) continue;
                    if (!recognizer.IsConsumed && blocker.IsBlocked(pointer.PointerId, pointer.Position))
                        recognizer.Cancel();
                    bool recognized = recognizer.Advance(pointer, sourceFrame.Time, out gesture);
                    if (pointer.Phase == PointerPhase.Ended || pointer.Phase == PointerPhase.Canceled)
                    {
                        ownsPointer = false;
                        // Preserve the old result while arming a fresh contact in this same frame.
                        // It keeps its actual start position/time; no synthetic press or deferred replay.
                        BeginPointer(hasTouch);
                    }
                    return recognized;
                }
                CancelPointer();
            }
            BeginPointer(hasTouch);
            return false;
        }

        private void BeginPointer(bool hasTouch)
        {
            for (int i = 0; i < sourceFrame.PointerCount; i++)
            {
                PointerSample pointer = sourceFrame.GetPointer(i);
                if (pointer.Phase != PointerPhase.Began || (hasTouch && pointer.Device == PointerDevice.Mouse)) continue;
                // A touch beginning over UI is never eligible later, but must not monopolize
                // another simultaneous touch that begins in an unblocked screen region.
                if (blocker.IsBlocked(pointer.PointerId, pointer.Position)) continue;
                primaryPointerId = pointer.PointerId;
                primaryDevice = pointer.Device;
                ownsPointer = true;
                recognizer.Begin(pointer, sourceFrame.Time);
                break;
            }
        }

        private void CancelPointer()
        {
            ownsPointer = false;
            recognizer.Cancel();
        }
        private void ThrowIfDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(InputService));
        }
    }
}
