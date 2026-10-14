using UnityEngine;

namespace MiniGameKit.Core.Input
{
    /// <summary>Backend held state and press edge, including presses released within one frame.</summary>
    public readonly struct KeySample
    {
        /// <summary>The registered engine key identifier.</summary>
        public KeyCode Key { get; }
        /// <summary>Whether the key is currently held; used to suppress keys across reset.</summary>
        public bool IsHeld { get; }
        /// <summary>Whether a fresh press occurred in this source frame.</summary>
        public bool IsPressed { get; }

        /// <summary>Creates a keyboard snapshot from backend held and press-edge state.</summary>
        public KeySample(KeyCode key, bool isHeld, bool isPressed)
        {
            Key = key;
            IsHeld = isHeld;
            IsPressed = isPressed;
        }
    }
}
