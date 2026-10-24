using System;
using UnityEngine;
using LegacyInput = UnityEngine.Input;

namespace MiniGameKit.Core.Input
{
    /// <summary>Legacy Input backend. Poll on the main thread; arrays are reused after capture.
    /// Touch samples include release frames so simulated mouse input cannot duplicate a touch.</summary>
    public sealed class UnityInputSource : IInputSource
    {
        private readonly KeyCode[] registeredKeys;
        private readonly KeySample[] keys;
        private readonly bool enableTouch;
        private readonly bool enableMouse;
        private PointerSample[] pointers = new PointerSample[16];

        /// <inheritdoc />
        public int FrameId => Time.frameCount;

        /// <summary>Copies registered keys once. Device flags are supplied by GestureSettingsAsset.</summary>
        public UnityInputSource(KeyCode[] registeredKeys, bool enableTouch = true, bool enableMouse = true)
        {
            if (registeredKeys == null) throw new ArgumentNullException(nameof(registeredKeys));
            this.registeredKeys = (KeyCode[])registeredKeys.Clone();
            keys = new KeySample[registeredKeys.Length];
            this.enableTouch = enableTouch;
            this.enableMouse = enableMouse;
        }

        /// <inheritdoc />
        public InputSourceFrame Capture()
        {
            int physicalTouchCount = LegacyInput.touchCount;
            int touchCount = enableTouch ? physicalTouchCount : 0;
            if (pointers.Length < touchCount + 1) Array.Resize(ref pointers, touchCount + 1);
            int pointerCount = 0;
            for (int i = 0; i < touchCount; i++)
            {
                Touch touch = LegacyInput.GetTouch(i);
                pointers[pointerCount++] = new PointerSample(touch.fingerId, PointerDevice.Touch,
                    ConvertPhase(touch.phase), touch.position);
            }
            // Even Ended/Canceled touches suppress mouse for their final reported frame.
            if (enableMouse && physicalTouchCount == 0)
            {
                bool down = LegacyInput.GetMouseButtonDown(0);
                bool held = LegacyInput.GetMouseButton(0);
                bool up = LegacyInput.GetMouseButtonUp(0);
                if (down || held || up)
                    pointers[pointerCount++] = new PointerSample(-1, PointerDevice.Mouse,
                        down ? PointerPhase.Began : up ? PointerPhase.Ended : PointerPhase.Moved,
                        LegacyInput.mousePosition);
            }
            for (int i = 0; i < registeredKeys.Length; i++)
            {
                KeyCode key = registeredKeys[i];
                keys[i] = new KeySample(key, LegacyInput.GetKey(key), LegacyInput.GetKeyDown(key));
            }
            return new InputSourceFrame(Time.unscaledTimeAsDouble, Screen.width,
                pointers, pointerCount, keys, keys.Length,
                enableMouse && physicalTouchCount == 0 ? LegacyInput.mouseScrollDelta.y : 0, LegacyInput.mousePosition);
        }

        private static PointerPhase ConvertPhase(TouchPhase phase)
        {
            switch (phase)
            {
                case TouchPhase.Began: return PointerPhase.Began;
                case TouchPhase.Moved: return PointerPhase.Moved;
                case TouchPhase.Stationary: return PointerPhase.Stationary;
                case TouchPhase.Ended: return PointerPhase.Ended;
                default: return PointerPhase.Canceled;
            }
        }
    }
}
