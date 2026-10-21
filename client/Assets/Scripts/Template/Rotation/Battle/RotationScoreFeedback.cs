using System;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    /// <summary>Transient score display only. The model and save already own the awarded score.</summary>
    [DisallowMultipleComponent]
    public sealed class RotationScoreFeedback : MonoBehaviour
    {
        private const int Capacity = 32, BatchLimit = 16;
        private const float FlightSeconds = .45f, StaggerSeconds = .12f, FillSeconds = .25f;
        [SerializeField] private Image particleTemplate;
        [SerializeField] private RectTransform overlay;
        [SerializeField] private Slider progress;
        [SerializeField] private Image progressFill;
        private readonly Image[] particles = new Image[Capacity];
        private readonly Vector2[] starts = new Vector2[Capacity];
        private readonly Vector3[] corners = new Vector3[4];
        private int count, targetScore, goal;
        private float elapsed, startScore;
        private bool filling, fullPlayed;
        public bool IsBusy { get; private set; }

        public void ValidateBindings()
        {
            if (particleTemplate == null || overlay == null || progress == null || progressFill == null
                || progress.fillRect != progressFill.rectTransform || particleTemplate.raycastTarget
                || particleTemplate.gameObject.activeSelf || !particleTemplate.transform.IsChildOf(overlay))
                throw new InvalidOperationException("Score feedback requires an inactive non-raycasting Image template, overlay and score fill.");
        }
        public void BeginSession(int score, int scoreGoal)
        {
            ValidateBindings();
            for (int i = 0; i < Capacity; i++)
                if (particles[i] == null)
                {
                    particles[i] = Instantiate(particleTemplate, overlay, false);
                    particles[i].name = "ScoreParticle"; particles[i].gameObject.SetActive(false);
                }
            ResetDisplay(score, scoreGoal);
        }
        public void ResetDisplay(int score, int scoreGoal)
        {
            Cancel(); goal = Mathf.Max(1, scoreGoal); fullPlayed = score >= goal;
            progress.minValue = 0; progress.maxValue = goal;
            progress.SetValueWithoutNotify(Mathf.Clamp(score, 0, goal));
        }
        public void BeginClear(RotationBattleEvent entry, BoardPresenter board, RotationBattlePresentation presentation)
        {
            if (entry.Points <= 0) return;
            Cancel(); startScore = Mathf.Clamp(entry.ScoreBefore, 0, goal);
            targetScore = Mathf.Clamp(entry.ScoreAfter, 0, goal);
            progress.SetValueWithoutNotify(startScore);
            count = Mathf.Min(BatchLimit, entry.Cells.Length);
            for (int i = 0; i < count; i++)
            {
                var cell = entry.Cells[i * entry.Cells.Length / count];
                starts[i] = overlay.InverseTransformPoint(board.CellWorldPosition(cell.x, cell.y));
                var image = particles[i]; image.sprite = presentation.Sprite(cell.color);
                image.rectTransform.anchorMin = image.rectTransform.anchorMax = Vector2.one * .5f;
                image.rectTransform.anchoredPosition = starts[i]; image.rectTransform.sizeDelta = Vector2.one * 14;
                image.color = Color.white; image.gameObject.SetActive(image.sprite != null);
            }
            elapsed = 0; filling = false; IsBusy = true;
        }
        private Vector2 Target()
        {
            progressFill.rectTransform.GetWorldCorners(corners);
            float amount = Mathf.Clamp01(progress.normalizedValue);
            Vector3 a, b;
            if (progress.direction == Slider.Direction.BottomToTop || progress.direction == Slider.Direction.TopToBottom)
            { a = (corners[0] + corners[3]) * .5f; b = (corners[1] + corners[2]) * .5f; }
            else { a = (corners[0] + corners[1]) * .5f; b = (corners[2] + corners[3]) * .5f; }
            // Filled Images have full-width rects; resized slider fills already end at the current value.
            if (progressFill.type != Image.Type.Filled) amount = 1;
            bool reverse = progress.direction == Slider.Direction.RightToLeft || progress.direction == Slider.Direction.TopToBottom;
            return overlay.InverseTransformPoint(Vector3.Lerp(a, b, reverse ? 1 - amount : amount));
        }
        public void Tick(float delta)
        {
            if (!IsBusy) return;
            elapsed += Mathf.Max(0, delta);
            if (!filling)
            {
                Vector2 target = Target();
                for (int i = 0; i < count; i++)
                {
                    float delay = count <= 1 ? 0 : StaggerSeconds * i / (count - 1);
                    float t = Mathf.Clamp01((elapsed - delay) / FlightSeconds);
                    Vector2 spread = new Vector2(i % 2 == 0 ? 22 : -22, 24 + i % 3 * 6);
                    Vector2 control = starts[i] + spread + (target - starts[i]) * .25f;
                    Vector2 position;
                    if (t < .18f) position = Vector2.Lerp(starts[i], starts[i] + spread, t / .18f);
                    else
                    {
                        float p = (t - .18f) / .82f; p *= p;
                        position = (1 - p) * (1 - p) * (starts[i] + spread) + 2 * (1 - p) * p * control + p * p * target;
                    }
                    particles[i].rectTransform.anchoredPosition = position;
                    particles[i].rectTransform.sizeDelta = Vector2.one * Mathf.Lerp(14, 4, t);
                    particles[i].color = new Color(1, 1, 1, 1 - Mathf.Clamp01((t - .8f) / .2f));
                }
                float duration = count == 0 ? 0 : FlightSeconds + (count > 1 ? StaggerSeconds : 0);
                if (elapsed < duration) return;
                HideParticles(); filling = true; elapsed = 0;
                RotationAudioService.Play(RotationSound.Absorb);
                if (targetScore > startScore) RotationAudioService.Play(RotationSound.Score);
            }
            float fill = Mathf.Clamp01(elapsed / FillSeconds);
            progress.SetValueWithoutNotify(Mathf.Lerp(startScore, targetScore, 1 - (1 - fill) * (1 - fill)));
            if (fill < 1) return;
            if (!fullPlayed && targetScore >= goal)
            { fullPlayed = true; RotationAudioService.Play(RotationSound.Full); }
            IsBusy = false;
        }
        private void HideParticles() { for (int i = 0; i < Capacity; i++) if (particles[i] != null) particles[i].gameObject.SetActive(false); }
        public void Cancel() { HideParticles(); count = 0; elapsed = 0; filling = false; IsBusy = false; }
        private void OnDisable() => Cancel();
        private void OnDestroy()
        { Cancel(); for (int i = 0; i < Capacity; i++) if (particles[i] != null) Destroy(particles[i].gameObject); }
    }
}
