using System;
using UnityEngine;

namespace MiniGameKit.Core.Input
{
    /// <summary>
    /// A frame snapshot. The pressed-key buffer is borrowed until the service next captures
    /// a new source frame or resets; consumers must not retain frames across either operation.
    /// </summary>
    public readonly struct InputFrame
    {
        private readonly KeyCode[] pressedKeys;
        private readonly int pressedKeyCount;
        /// <summary>Whether this frame contains a newly recognized pointer gesture.</summary>
        public bool HasGesture { get; }
        /// <summary>The recognition result; inspect only when HasGesture is true.</summary>
        public InputGesture Gesture { get; }
        /// <summary>Sampled width used for screen-region mappings.</summary>
        public int ScreenWidth { get; }

        /// <summary>Wraps a caller-owned key buffer without copying; the caller controls its lifetime.</summary>
        public InputFrame(bool hasGesture, InputGesture gesture, int screenWidth,
            KeyCode[] pressedKeys, int pressedKeyCount)
        {
            if (pressedKeyCount < 0 || pressedKeyCount > (pressedKeys?.Length ?? 0))
                throw new ArgumentOutOfRangeException(nameof(pressedKeyCount));
            HasGesture = hasGesture;
            Gesture = gesture;
            ScreenWidth = screenWidth;
            this.pressedKeys = pressedKeys;
            this.pressedKeyCount = pressedKeyCount;
        }

        /// <summary>Checks a registered key's press edge without exposing the borrowed buffer.</summary>
        public bool IsKeyPressed(KeyCode key)
        {
            for (int i = 0; i < pressedKeyCount; i++)
                if (pressedKeys[i] == key) return true;
            return false;
        }

        /// <summary>Returns a view with recognition cleared and the same keyboard buffer.</summary>
        public InputFrame WithoutGesture()
        {
            return new InputFrame(false, default, ScreenWidth, pressedKeys, pressedKeyCount);
        }
    }
}
