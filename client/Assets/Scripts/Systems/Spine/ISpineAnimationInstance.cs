using System;
using UnityEngine;

namespace MiniGameKit.Animation.Spine
{
    /// <summary>Owns one display and its asset lease. All access and disposal must occur on Unity's main thread.</summary>
    public interface ISpineAnimationInstance : IDisposable
    {
        /// <summary>Display root, inactive after loading; activate only after successful playback selection and layout.</summary>
        Transform Root { get; }
        /// <summary>Valid setup-pose mesh bounds in Root's local space, captured once during loading.</summary>
        Bounds InitialBounds { get; }
        /// <summary>Starts track zero; repeating the same active animation and loop mode preserves its progress.</summary>
        void Play(string animationName, bool loop);
        /// <summary>Clears animation tracks and stops updates while retaining the displayed pose.</summary>
        void Stop();
        /// <summary>Freezes or resumes updates. Unpausing a stopped display does not start an animation.</summary>
        void SetPaused(bool paused);
        /// <summary>Finite, nonnegative animation time multiplier. Zero freezes time without clearing the track.</summary>
        float Speed { get; set; }
        /// <summary>Assigns the shared-material renderer's sorting layer and order without creating material instances.</summary>
        void SetSorting(int sortingLayerId, int sortingOrder);
    }
}
