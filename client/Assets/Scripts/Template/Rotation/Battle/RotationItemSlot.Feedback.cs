using UnityEngine;

namespace Rotation.Battle
{
    public sealed partial class RotationItemSlot
    {
        private bool hintScaling, quantityScaling, separateCount;
        private Vector3 hintOriginalScale, badgeOriginalScale, countOriginalScale;
        private float quantityTime;
        private static Material rescueRim;
        private Material hintOriginalMaterial;
        internal static void PrewarmHint()
        {
            // A static reference can outlive its Unity object when editor domain reload is disabled.
            if (rescueRim != null) return;
            rescueRim = Resources.Load<Material>("UI/RotationRescueRim");
        }
        internal void SetHintScale(float scale)
        {
            if (icon == null || !isActiveAndEnabled || quantityScaling || scale <= 0)
            { StopHint(); return; }
            if (!hintScaling)
            {
                hintOriginalScale = icon.rectTransform.localScale;
                hintOriginalMaterial = icon.material;
                if (rescueRim != null) icon.material = rescueRim;
                hintScaling = true;
            }
            icon.rectTransform.localScale = hintOriginalScale * scale;
        }
        private void StopHint()
        {
            // Do not reset a transform currently owned by the existing reward flight/impact.
            if (hintScaling && icon != null)
            {
                icon.rectTransform.localScale = hintOriginalScale;
                icon.material = hintOriginalMaterial;
            }
            hintScaling = false;
        }
        internal void PlayQuantityReward()
        {
            StopItemFeedback();
            if (!isActiveAndEnabled || freeBadge == null || count == null) return;
            badgeOriginalScale = freeBadge.transform.localScale;
            countOriginalScale = count.transform.localScale;
            separateCount = !count.transform.IsChildOf(freeBadge.transform);
            quantityTime = 0; quantityScaling = true;
        }
        internal void TickItemFeedback(float delta)
        {
            if (!quantityScaling) return;
            if (!isActiveAndEnabled || !renderedUsage || renderedUsageQuantity <= 0 || renderedAdRetry)
            { StopItemFeedback(); return; }
            if (float.IsNaN(delta) || float.IsInfinity(delta) || delta <= 0) return;
            quantityTime += Mathf.Min(delta, .1f);
            float t = Mathf.Clamp01(quantityTime / .32f);
            float scale = 1 + .1f * Mathf.Sin(t * Mathf.PI);
            freeBadge.transform.localScale = badgeOriginalScale * scale;
            if (separateCount) count.transform.localScale = countOriginalScale * scale;
            if (t >= 1) StopItemFeedback();
        }
        internal void StopItemFeedback()
        {
            StopHint();
            if (quantityScaling)
            {
                if (freeBadge != null) freeBadge.transform.localScale = badgeOriginalScale;
                if (separateCount && count != null) count.transform.localScale = countOriginalScale;
            }
            quantityScaling = false; quantityTime = 0;
        }
        private void OnDisable() => StopItemFeedback();
    }
}
