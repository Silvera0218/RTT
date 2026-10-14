using System;
using AnimationState = global::Spine.AnimationState;
using SkeletonData = global::Spine.SkeletonData;
using SpineAnimation = global::Spine.Animation;

namespace MiniGameKit.Animation.Spine
{
    /// <summary>Track ownership and update state kept independent of Unity callbacks for deterministic testing.</summary>
    internal sealed class SpineAnimationPlayback
    {
        private readonly AnimationState state;
        private readonly SkeletonData skeletonData;
        private SpineAnimation cachedAnimation;
        private bool stopped = true;
        private bool paused;

        internal bool IsUpdating => !stopped && !paused;

        internal SpineAnimationPlayback(AnimationState state, SkeletonData skeletonData)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
            this.skeletonData = skeletonData ?? throw new ArgumentNullException(nameof(skeletonData));
        }

        internal void Play(string animationName, bool loop)
        {
            if (string.IsNullOrWhiteSpace(animationName))
                throw new ArgumentException("An animation name is required.", nameof(animationName));
            if (cachedAnimation == null || !string.Equals(cachedAnimation.Name, animationName, StringComparison.Ordinal))
            {
                cachedAnimation = skeletonData.FindAnimation(animationName);
                if (cachedAnimation == null)
                    throw new ArgumentException("Spine animation does not exist: " + animationName, nameof(animationName));
            }

            global::Spine.TrackEntry current = state.GetCurrent(0);
            if (stopped || current == null || current.Animation != cachedAnimation || current.Loop != loop)
                state.SetAnimation(0, cachedAnimation, loop);
            stopped = false;
        }

        internal void Stop()
        {
            if (stopped)
                return;
            stopped = true;
            state.ClearTracks();
        }

        internal void SetPaused(bool value)
        {
            paused = value;
        }
    }
}
