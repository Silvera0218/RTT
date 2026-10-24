using System;

namespace MiniGameKit.Core.Input
{
    /// <summary>
    /// Borrowed source buffers, valid until its next Capture. Each active/released pointer must
    /// appear once; touches include their final release frame. Keys have stable order/count
    /// for the source lifetime. Time is monotonic unscaled seconds.
    /// </summary>
    public readonly struct InputSourceFrame
    {
        private readonly PointerSample[] pointers;
        private readonly KeySample[] keys;
        /// <summary>Monotonic unscaled sample time in seconds.</summary>
        public double Time { get; }
        /// <summary>Screen width in pixels when sampled.</summary>
        public int ScreenWidth { get; }
        /// <summary>Number of valid pointer samples.</summary>
        public int PointerCount { get; }
        /// <summary>Number of keys registered for this source's lifetime.</summary>
        public int KeyCount { get; }
        /// <summary>Mouse wheel movement for this sample; zero when mouse input is disabled.</summary>
        public float ScrollDelta { get; }
        /// <summary>Mouse screen position associated with this sample's wheel movement.</summary>
        public UnityEngine.Vector2 ScrollPosition { get; }

        /// <summary>Wraps source-owned buffers without copying; counts must fit those buffers.</summary>
        public InputSourceFrame(double time, int screenWidth, PointerSample[] pointers,
            int pointerCount, KeySample[] keys, int keyCount, float scrollDelta = 0, UnityEngine.Vector2 scrollPosition = default)
        {
            if (pointerCount < 0 || pointerCount > (pointers?.Length ?? 0))
                throw new ArgumentOutOfRangeException(nameof(pointerCount));
            if (keyCount < 0 || keyCount > (keys?.Length ?? 0))
                throw new ArgumentOutOfRangeException(nameof(keyCount));
            Time = time;
            ScreenWidth = screenWidth;
            this.pointers = pointers;
            PointerCount = pointerCount;
            this.keys = keys;
            KeyCount = keyCount;
            ScrollDelta = scrollDelta;
            ScrollPosition = scrollPosition;
        }

        /// <summary>Returns a pointer by value without exposing the mutable source buffer.</summary>
        public PointerSample GetPointer(int index)
        {
            if (index < 0 || index >= PointerCount) throw new ArgumentOutOfRangeException(nameof(index));
            return pointers[index];
        }

        /// <summary>Returns a registered key by value in stable source registration order.</summary>
        public KeySample GetKey(int index)
        {
            if (index < 0 || index >= KeyCount) throw new ArgumentOutOfRangeException(nameof(index));
            return keys[index];
        }
    }
}
