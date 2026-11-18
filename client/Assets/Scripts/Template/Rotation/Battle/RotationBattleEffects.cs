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
        [Tooltip("Per-cell Spine layer. The shared clear flash, impact ring and supporting flecks also play.")]
        [SerializeField] private bool spineClearBurst;
        private UIEffectHandle score;
        private readonly UIEffectHandle[] hpLoss = new UIEffectHandle[3];
        private const int ClearBurstLimit = 32;
        private readonly UIEffectHandle[] clearBursts = new UIEffectHandle[ClearBurstLimit];
        private readonly Vector2[] clearCells = new Vector2[ClearBurstLimit];
        private int clearCount;
        private readonly Vector3[] corners = new Vector3[4];
        public IUIEffectService Service { get; private set; }
        public bool IsHpLossPlaying
        {
            get
            {
                for (int i = 0; i < hpLoss.Length; i++) if (hpLoss[i].IsActive) return true;
                return false;
            }
        }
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
            CancelHpLoss(); CancelClear();
            Service?.ReturnOwner(this);
            score = default;
            if (Service == null || !showScore) return;
            // Keep the authored 32-pixel size rather than stretching to the bar height.
            Service.TryPlay(RotationEffects.ScoreBar,
                new UIEffectRequest(overlay, ScorePosition(), Vector2.one * 32f, this), out score);
        }
        public void RefreshScore()
        {
            if (score.IsActive) Service.SetPosition(score, ScorePosition());
        }
        private Vector2 ScorePosition()
        {
            progress.fillRect.GetWorldCorners(corners);
            Vector3 world;
            // Filled Images keep a full-size rect; their visible end follows fillAmount.
            if (progressFill.type == Image.Type.Filled)
            {
                float amount = Mathf.Clamp01(progressFill.fillAmount);
                if (progressFill.fillMethod == Image.FillMethod.Vertical)
                {
                    var bottom = (corners[0] + corners[3]) * .5f;
                    var top = (corners[1] + corners[2]) * .5f;
                    world = Vector3.Lerp(bottom, top, progressFill.fillOrigin == 0 ? amount : 1 - amount);
                }
                else
                {
                    var left = (corners[0] + corners[1]) * .5f;
                    var right = (corners[2] + corners[3]) * .5f;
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
        public void Clear(RotationBattleEvent entry, BoardPresenter board)
        {
            CancelClear();
            if (!spineClearBurst || Service == null || entry.Kind != RotationBattleEventKind.Clear) return;
            // Spread a bounded budget over the whole clear rather than losing the end of a large cluster.
            int count = Mathf.Min(ClearBurstLimit, entry.Cells.Length);
            var timing = new UIEffectTiming(RotationClearFeedback.BurstSpeed, RotationClearFeedback.HoldAt, RotationClearFeedback.HoldSeconds);
            for (int i = 0; i < count; i++)
            {
                var cell = entry.Cells[i * entry.Cells.Length / count];
                Vector2 position = overlay.InverseTransformPoint(board.CellWorldPosition(cell.x, cell.y));
                float size = board.CellWorldSize / Mathf.Max(.001f, overlay.lossyScale.x) * RotationClearFeedback.BurstScale;
                if (Service.TryPlay(RotationEffects.BlockExplosion, new UIEffectRequest(overlay, position, Vector2.one * size, this, timing), out var handle))
                { clearCells[clearCount] = new Vector2(cell.x, cell.y); clearBursts[clearCount++] = handle; }
            }
        }
        internal void FollowClear(BoardPresenter board)
        {
            if (Service == null || board == null) return;
            for (int i = 0; i < clearCount; i++) if (clearBursts[i].IsActive)
                Service.SetPosition(clearBursts[i], overlay.InverseTransformPoint(board.CellWorldPosition(clearCells[i].x, clearCells[i].y)));
        }
        internal void CancelClear()
        {
            for (int i = 0; i < clearCount; i++) { Service?.Stop(clearBursts[i]); clearBursts[i] = default; }
            clearCount = 0;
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
                Service.Stop(hpLoss[i]);
                Service.TryPlay(RotationEffects.Hp, new UIEffectRequest(overlay, position, size, this), out hpLoss[i]);
            }
        }
        public void CancelHpLoss()
        {
            for (int i = 0; i < hpLoss.Length; i++)
            {
                Service?.Stop(hpLoss[i]);
                hpLoss[i] = default;
            }
        }
        public Vector2 CaptureItemPosition(RectTransform source) => overlay.InverseTransformPoint(source.TransformPoint(source.rect.center));
        public void ItemUsed(Vector2 position)
        {
            Service?.TryPlay(RotationEffects.ItemClick, new UIEffectRequest(overlay, position, Vector2.one * 140, this), out _);
        }
        public void SetPaused(bool paused) { Service?.SetOwnerPaused(this, paused); }
        public void Unbind() { CancelHpLoss(); CancelClear(); Service?.ReturnOwner(this); score = default; }
        public void StopSession() { CancelHpLoss(); CancelClear(); Service?.Dispose(); Service = null; }
        private void Update() { Service?.Tick(Time.unscaledDeltaTime); }
        private void OnDestroy() { StopSession(); }
    }
}
