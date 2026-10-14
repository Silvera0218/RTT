using UnityEngine;

namespace MiniGameKit.Core
{
    /// <summary>Insets normalized against the display, independent of render resolution or pixel ratio.</summary>
    public readonly struct SafeAreaInsets
    {
        public float Left { get; }
        public float Right { get; }
        public float Top { get; }
        public float Bottom { get; }
        /// <summary>Distance from the display top to the capsule bottom; zero when unavailable.</summary>
        public float MenuButtonBottom { get; }

        private SafeAreaInsets(float left, float right, float top, float bottom, float menuButtonBottom)
        {
            Left = left;
            Right = right;
            Top = top;
            Bottom = bottom;
            MenuButtonBottom = menuButtonBottom;
        }

        /// <summary>Converts a top-left-origin safe rectangle and optional capsule bottom in the same pixel units.</summary>
        public static bool TryCreate(float width, float height, float left, float right,
            float top, float bottom, float menuButtonBottom, out SafeAreaInsets insets)
        {
            insets = default;
            if (!IsFinite(width) || !IsFinite(height) || width <= 0f || height <= 0f
                || !IsFinite(left) || !IsFinite(right) || !IsFinite(top) || !IsFinite(bottom)
                || left < 0f || right > width || top < 0f || bottom > height
                || right <= left || bottom <= top)
                return false;

            // A missing/invalid capsule must not discard valid system safe-area information.
            float capsule = IsFinite(menuButtonBottom) && menuButtonBottom > 0f && menuButtonBottom < bottom
                ? menuButtonBottom / height : 0f;
            insets = new SafeAreaInsets(left / width, (width - right) / width,
                top / height, (height - bottom) / height, capsule);
            return true;
        }

        /// <summary>Maps an authored anchor into the safe rectangle, preserving authored margins.</summary>
        public Vector2 GetOffset(Vector2 displaySize, Vector2 anchor, bool avoidMenuButton)
        {
            float top = avoidMenuButton ? Mathf.Max(Top, MenuButtonBottom) : Top;
            return new Vector2(
                Mathf.Lerp(Left, -Right, anchor.x) * displaySize.x,
                Mathf.Lerp(Bottom, -top, anchor.y) * displaySize.y);
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
