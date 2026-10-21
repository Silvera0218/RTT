using System;
using MiniGameKit.Effects;
using UnityEngine;
using global::Spine.Unity;
using SpineAnimation = global::Spine.Animation;

namespace MiniGameKit.Animation.Spine
{
    /// <summary>UGUI adapter; track entries, skeletons and mesh buffers are warmed before battle starts.</summary>
    [DisallowMultipleComponent]
    public sealed class SpineUIEffect : PooledUIEffect
    {
        [SerializeField] private SkeletonGraphic graphic;
        [SerializeField] private Vector2 referenceSize;
        [SerializeField] private Vector2 referenceCenter;
        private UIEffectDefinition definition;
        private SpineAnimation first, loop;
        private float elapsed;
        private bool paused, holding;

        public override void ValidateDefinition(UIEffectDefinition entry)
        {
            if (graphic == null || graphic.skeletonDataAsset == null || graphic.material == null || graphic.raycastTarget
                || referenceSize.x <= 0 || referenceSize.y <= 0)
                throw new InvalidOperationException("Spine UI effect requires serialized graphic, data, UI material and reference bounds: " + name);
            var data = graphic.skeletonDataAsset.GetSkeletonData(false);
            if (data == null || data.FindAnimation(entry.animation) == null
                || entry.playback == UIEffectPlayback.EnterLoop && data.FindAnimation(entry.loopAnimation) == null)
                throw new InvalidOperationException("Spine UI effect animation is missing: " + name);
        }
        public override void Prepare(UIEffectDefinition entry)
        {
            definition = entry; graphic.Initialize(false); graphic.freeze = true;
            var data = graphic.SkeletonDataAsset.GetSkeletonData(false);
            first = data.FindAnimation(entry.animation);
            loop = entry.playback == UIEffectPlayback.EnterLoop ? data.FindAnimation(entry.loopAnimation) : null;
            // Warm both tracks simultaneously, including the peak geometry through every authored frame.
            // Repeat so both recycled TrackEntry objects can hold either animation's timeline buffers.
            for (int cycle = 0; cycle < 3; cycle++)
            {
                graphic.Skeleton.SetToSetupPose();
                graphic.AnimationState.SetAnimation(0, first, false);
                graphic.AnimationState.AddAnimation(0, loop ?? first, false, 0);
                for (float time = 0; time <= first.Duration + (loop ?? first).Duration + .3f; time += 1f / 60)
                { graphic.Update(1f / 60); graphic.UpdateMesh(); }
                graphic.AnimationState.ClearTracks();
            }
            OnReturn();
        }
        public override void Play()
        {
            paused = holding = false; elapsed = 0;
            var root = (RectTransform)transform;
            // SkeletonGraphic scales its mesh vertices by Canvas.referencePixelsPerUnit.
            // Reference bounds are in skeleton units, so both fitting and centering must include that conversion.
            float pixelsPerUnit = graphic.canvas != null ? graphic.canvas.referencePixelsPerUnit : 1f;
            float scale = Mathf.Min(root.rect.width / (referenceSize.x * pixelsPerUnit), root.rect.height / (referenceSize.y * pixelsPerUnit));
            graphic.rectTransform.localScale = Vector3.one * scale;
            graphic.rectTransform.anchoredPosition = -referenceCenter * (pixelsPerUnit * scale);
            graphic.Skeleton.SetToSetupPose();
            graphic.AnimationState.SetAnimation(0, first, definition.playback == UIEffectPlayback.Loop);
            if (loop != null) graphic.AnimationState.AddAnimation(0, loop, true, 0);
            graphic.Update(0); graphic.UpdateMesh();
        }
        public override bool Tick(float delta)
        {
            if (paused || holding) return false;
            elapsed += delta;
            graphic.Update(delta); graphic.UpdateMesh();
            if (elapsed < first.Duration) return false;
            if (definition.playback == UIEffectPlayback.Hold) holding = true;
            return definition.playback == UIEffectPlayback.Once;
        }
        public override void SetPaused(bool value) { paused = value; }
        public override void ReleaseResources() { if (graphic != null) graphic.Clear(); }
        public override void OnReturn()
        {
            paused = holding = false; elapsed = 0;
            if (graphic != null && graphic.AnimationState != null) { graphic.AnimationState.ClearTracks(); graphic.Skeleton.SetToSetupPose(); }
            gameObject.SetActive(false);
        }
    }
}
