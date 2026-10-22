using System;
using MiniGameKit.Effects;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    public static class RotationEffects
    {
        public const int BlockExplosion = 1, ItemClick = 2, ScoreBar = 3, Success = 4, Fail = 5, Hp = 6;
    }

    /// <summary>Only this presenter knows gameplay anchors; the effect service knows no Rotation types.</summary>
    [DisallowMultipleComponent]
    public sealed class RotationBattleEffects : MonoBehaviour
    {
        [SerializeField] private UIEffectCatalog catalog;
        [SerializeField] private RectTransform poolRoot, overlay;
        [SerializeField] private Slider progress;
        [SerializeField] private Image progressFill;
        [SerializeField] private Image[] hearts;
        private UIEffectHandle score;
        private readonly Vector3[] corners = new Vector3[4];
        public IUIEffectService Service { get; private set; }
        public void ValidateBindings()
        {
            if (catalog == null || poolRoot == null || overlay == null || progress == null || progress.fillRect == null || progressFill == null || progressFill.rectTransform != progress.fillRect
                || hearts == null || hearts.Length != 3 || Array.Exists(hearts, h => h == null))
                throw new InvalidOperationException("Rotation battle effect anchors are missing.");
            catalog.Validate();
        }
        public void StartSession()
        {
            ValidateBindings(); StopSession(); Service = new UIEffectService(catalog, poolRoot);
        }
        public void Bind(bool showScore = true)
        {
            Service?.ReturnOwner(this);
            if (Service == null || !showScore) return;
            // Preserve the authored 32-pixel size instead of enlarging it to the progress bar height.
            var size = Vector2.one * 32f;
            Service.TryPlay(RotationEffects.ScoreBar, new UIEffectRequest(overlay, ScorePosition(), size, this), out score);
        }
        private Vector2 ScorePosition()
        {
            progress.fillRect.GetWorldCorners(corners);
            Vector3 world;
            // Filled Images keep a full-width RectTransform; its corners do not track fillAmount.
            if (progressFill.type == Image.Type.Filled)
            {
                float amount = Mathf.Clamp01(progressFill.fillAmount);
                if (progressFill.fillMethod == Image.FillMethod.Vertical)
                {
                    var bottom = (corners[0] + corners[3]) * .5f; var top = (corners[1] + corners[2]) * .5f;
                    world = Vector3.Lerp(bottom, top, progressFill.fillOrigin == 0 ? amount : 1 - amount);
                }
                else
                {
                    var left = (corners[0] + corners[1]) * .5f; var right = (corners[2] + corners[3]) * .5f;
                    world = Vector3.Lerp(left, right, progressFill.fillOrigin == 0 ? amount : 1 - amount);
                }
                return overlay.InverseTransformPoint(world);
            }
            switch (progress.direction)
            {
                case Slider.Direction.RightToLeft: world = (corners[0] + corners[1]) * .5f; break;
                case Slider.Direction.BottomToTop: world = (corners[1] + corners[2]) * .5f; break;
                case Slider.Direction.TopToBottom: world = (corners[0] + corners[3]) * .5f; break;
                default: world = (corners[2] + corners[3]) * .5f; break;
            }
            return overlay.InverseTransformPoint(world);
        }
        public void RefreshScore() { Service?.SetPosition(score, ScorePosition()); }
        public void Clear(RotationBattleEvent entry, BoardPresenter board)
        {
            if (Service == null || entry.Kind != RotationBattleEventKind.Clear) return;
            for (int i = 0; i < entry.Cells.Length; i++)
            {
                var cell = entry.Cells[i];
                Vector2 position = overlay.InverseTransformPoint(board.CellWorldPosition(cell.x, cell.y));
                float size = board.CellWorldSize / Mathf.Max(.001f, overlay.lossyScale.x) * 1.6f;
                Service.TryPlay(RotationEffects.BlockExplosion, new UIEffectRequest(overlay, position, Vector2.one * size, this), out _);
            }
        }
        public void HpLoss(int before, int after)
        {
            if (Service == null) return;
            for (int i = Mathf.Max(0, after); i < Mathf.Min(before, hearts.Length); i++)
            {
                var rect = hearts[i].rectTransform;
                rect.GetWorldCorners(corners);
                Vector2 bottomLeft = overlay.InverseTransformPoint(corners[0]);
                Vector2 topLeft = overlay.InverseTransformPoint(corners[1]);
                Vector2 topRight = overlay.InverseTransformPoint(corners[2]);
                Vector2 bottomRight = overlay.InverseTransformPoint(corners[3]);
                Vector2 position = (bottomLeft + topRight) * .5f;
                // Fit the visible heart to the icon, independently of Canvas scale and parent transforms.
                Vector2 size = new Vector2(Vector2.Distance(bottomLeft, bottomRight), Vector2.Distance(bottomLeft, topLeft));
                Service.TryPlay(RotationEffects.Hp, new UIEffectRequest(overlay, position, size, this), out _);
            }
        }
        public Vector2 CaptureItemPosition(RectTransform source) => overlay.InverseTransformPoint(source.TransformPoint(source.rect.center));
        public void ItemUsed(Vector2 position)
        {
            Service?.TryPlay(RotationEffects.ItemClick, new UIEffectRequest(overlay, position, Vector2.one * 140, this), out _);
        }
        public void SetPaused(bool paused) { Service?.SetOwnerPaused(this, paused); }
        public void Unbind() { Service?.ReturnOwner(this); score = default; }
        public void StopSession() { Service?.Dispose(); Service = null; }
        private void Update() { Service?.Tick(Time.unscaledDeltaTime); }
        private void OnDestroy() { StopSession(); }
    }
}
