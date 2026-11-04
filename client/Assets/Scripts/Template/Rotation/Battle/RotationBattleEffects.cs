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
        [Tooltip("Legacy per-cell Spine burst. Off: clears use the board's pop-art dot burst (one shared mesh).")]
        [SerializeField] private bool spineClearBurst;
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
            score = default;
        }
        public void RefreshScore()
        {
            Service?.Stop(score); score = default;
        }
        public void Clear(RotationBattleEvent entry, BoardPresenter board)
        {
            if (!spineClearBurst || Service == null || entry.Kind != RotationBattleEventKind.Clear) return;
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
