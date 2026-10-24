using System;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    /// <summary>One saved level reward flies from the centre into its fixed slot; this never grants inventory.</summary>
    [DisallowMultipleComponent]
    public sealed class RotationItemRewardFeedback : MonoBehaviour
    {
        private const int Capacity = 72;
        private const float RevealSeconds = .18f, TrailSeconds = .22f, ImpactSeconds = .24f;
        [SerializeField] private RectTransform overlay;
        [SerializeField] private RotationScoreParticleGraphic particleGraphic;
        [SerializeField] private Image icon;
        [SerializeField] private float flightSeconds = .75f;
        private readonly RotationScoreParticle[] particles = new RotationScoreParticle[Capacity];
        private readonly Vector3[] corners = new Vector3[4];
        private RectTransform destination;
        private Vector3 originalScale;
        private Vector2 start;
        private float elapsed;
        private bool prepared, arrived;
        private string itemId;
        public bool IsBusy { get; private set; }
        public void ValidateBindings()
        {
            if (overlay == null || particleGraphic == null || icon == null || particleGraphic.raycastTarget || icon.raycastTarget
                || !particleGraphic.transform.IsChildOf(overlay) || !icon.transform.IsChildOf(overlay)
                || float.IsNaN(flightSeconds) || float.IsInfinity(flightSeconds) || flightSeconds <= 0)
                throw new InvalidOperationException("Item reward requires its authored overlay, particle mesh and flying icon.");
        }
        public void Prewarm()
        {
            ValidateBindings(); Cancel();
            if (!prepared) { particleGraphic.Prepare(particles); prepared = true; }
        }
        public bool Begin(string id, Sprite sprite, RectTransform target)
        {
            Cancel();
            if (!prepared || string.IsNullOrEmpty(id) || sprite == null || target == null) return false;
            Canvas.ForceUpdateCanvases();
            itemId = id; destination = target; originalScale = target.localScale;
            start = overlay.rect.center; elapsed = 0; arrived = false; IsBusy = true;
            icon.sprite = sprite; icon.color = Color.white; icon.gameObject.SetActive(true);
            icon.rectTransform.anchoredPosition = start;
            icon.rectTransform.localScale = Vector3.one;
            icon.rectTransform.sizeDelta = Vector2.one * (110 * Unit);
            for (int i = 0; i < Capacity; i++) particles[i] = default;
            particleGraphic.SetCount(Capacity);
            return true;
        }
        private float Unit => Mathf.Max(.01f, overlay.rect.width / 1080f);
        public int DisplayCount(string id, int quantity) => IsBusy && !arrived && id == itemId ? Math.Max(0, quantity - 1) : quantity;
        private Vector2 Target() => overlay.InverseTransformPoint(destination.TransformPoint(destination.rect.center));
        internal static float TravelProgress(float progress)
        {
            float t = Mathf.Clamp01(progress); return t * t * (3 - 2 * t);
        }
        internal static Vector2 Curve(Vector2 from, Vector2 target, float progress, float bend)
        {
            float t = TravelProgress(progress), left = 1 - t;
            Vector2 control = (from + target) * .5f + Vector2.up * bend;
            return left * left * from + 2 * left * t * control + t * t * target;
        }
        public bool Tick(float delta)
        {
            if (!IsBusy || delta <= 0 || float.IsNaN(delta) || float.IsInfinity(delta)) return false;
            elapsed += delta;
            float unit = Unit;
            Vector2 target = Target();
            float flight = (elapsed - RevealSeconds) / flightSeconds;
            float travel = TravelProgress(flight);
            destination.GetWorldCorners(corners);
            Vector2 targetSize = new Vector2(Vector2.Distance(overlay.InverseTransformPoint(corners[0]), overlay.InverseTransformPoint(corners[3])),
                Vector2.Distance(overlay.InverseTransformPoint(corners[0]), overlay.InverseTransformPoint(corners[1])));
            if (flight < 1)
            {
                float reveal = Mathf.Clamp01(elapsed / RevealSeconds);
                icon.rectTransform.anchoredPosition = Curve(start, target, flight, 115 * unit);
                icon.rectTransform.sizeDelta = Vector2.Lerp(Vector2.one * (180 * unit), targetSize, travel)
                    * Mathf.Lerp(.6f, 1, Mathf.Sin(reveal * Mathf.PI * .5f));
            }
            else icon.gameObject.SetActive(false);
            for (int i = 0; i < Capacity; i++)
            {
                ref var p = ref particles[i];
                float t = (elapsed - RevealSeconds - i * TrailSeconds / (Capacity - 1)) / flightSeconds;
                if (t <= 0 || t >= 1) { p.Size = 0; continue; }
                float angle = i * 2.399963f;
                Vector2 scatter = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * ((7 + i % 9 * 2) * unit);
                p.Position = Curve(start + scatter, target, t, (105 + i % 7 * 5) * unit);
                p.Size = (7 + i % 5 * 1.5f) * unit * (1 - .45f * t);
                p.Color = i % 3 == 0 ? new Color32(170, 255, 76, 255) : new Color32(110, 234, 255, 255);
                p.Color.a = (byte)(255 * Mathf.Clamp01(t * 12) * Mathf.Clamp01((1 - t) * 10));
            }
            bool hit = !arrived && elapsed >= RevealSeconds + flightSeconds + TrailSeconds;
            if (hit)
            {
                arrived = true;
                particleGraphic.Hit(0, target, new Color32(180, 255, 100, 255), unit);
                RotationAudioService.Play(RotationSound.Collect);
            }
            if (arrived)
            {
                float t = Mathf.Clamp01((elapsed - RevealSeconds - flightSeconds - TrailSeconds) / ImpactSeconds);
                destination.localScale = originalScale * (1 + .15f * Mathf.Sin(t * Mathf.PI));
            }
            particleGraphic.TickImpacts(delta);
            particleGraphic.SetCount(Capacity);
            if (elapsed >= RevealSeconds + flightSeconds + TrailSeconds + ImpactSeconds) Cancel();
            return hit;
        }
        public void Cancel()
        {
            if (destination != null) destination.localScale = originalScale;
            destination = null; itemId = null; IsBusy = arrived = false; elapsed = 0;
            particleGraphic?.Clear();
            if (icon != null) { icon.sprite = null; icon.gameObject.SetActive(false); }
        }
        private void OnDisable() => Cancel();
    }
}
