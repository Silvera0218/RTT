using System;
using System.Collections.Generic;
using MiniGameKit.Core.Input;
using UnityEngine;

namespace Rotation.Battle
{
    [Serializable]
    public sealed class RotationColorBinding
    {
        public string id;
        public Sprite sprite;
    }

    [CreateAssetMenu(menuName = "MiniGameKit/Rotation/Battle Presentation", fileName = "RotationBattlePresentation")]
    public sealed class RotationBattlePresentation : ScriptableObject
    {
        [SerializeField] private RotationColorBinding[] colors;
        [SerializeField] private RotationScoreStyle scoreStyle;
        [SerializeField] private Sprite axisSprite;
        [SerializeField] private Sprite shaftArmSprite;
        [SerializeField] private Sprite cementSprite;
        [SerializeField] private Sprite crateSprite;
        [SerializeField] private Sprite pivotSprite;
        [SerializeField] private Sprite pivotInnerSprite;
        [SerializeField] private Sprite axisLockSprite;
        [SerializeField] private Sprite waterSprite;
        [SerializeField] private Sprite ghostSprite;
        [SerializeField] private Sprite outlineSprite;
        [SerializeField] private GestureSettingsAsset gestures;
        [SerializeField] private float holdDelay = .25f;
        [SerializeField] private float moveRepeat = .10f;
        [SerializeField] private float downRepeat = .08f;
        [SerializeField] private float minimumZoom = .8f;
        [SerializeField] private float maximumZoom = 1.25f;
        [SerializeField] private float wheelZoomStep = .06f;
        [SerializeField] private float boardZoom = 1.3f;
        [SerializeField] private float previewPadding = 4f;
        [SerializeField] private float cellGapRatio = .035f;
        [SerializeField] private float outlineWidth = 8f;
        [SerializeField] private float outlineDashPixels = 25f;
        [SerializeField] private Color outlineColor = new Color(1, 1, 1, .65f);
        [SerializeField] private Color targetFillColor = new Color(.06f, .10f, .16f, .13f);
        [SerializeField] private float ghostAlpha = 1f;
        [SerializeField] private float rotateSeconds = 2f;
        [SerializeField] private float clearSeconds = .34f;
        [SerializeField] private float compactSeconds = .44f;
        [SerializeField] private RotationMotionSettings motion = new RotationMotionSettings();
        public RotationMotionSettings Motion => motion;
        private readonly RotationResourceDiagnostics resources = new RotationResourceDiagnostics("Input/RotationBattlePresentation");
        public Sprite AxisSprite { get { resources.Check(axisSprite, "axisSprite"); return axisSprite; } }
        public Sprite ShaftArmSprite => shaftArmSprite != null ? shaftArmSprite : AxisSprite;
        public Sprite CementSprite => cementSprite != null ? cementSprite : AxisSprite;
        public Sprite CrateSprite => crateSprite != null ? crateSprite : Sprite("L");
        public Sprite PivotSprite => pivotSprite != null ? pivotSprite : AxisSprite;
        public Sprite PivotInnerSprite => pivotInnerSprite;
        public Sprite AxisLockSprite => axisLockSprite;
        public Sprite WaterSprite => waterSprite != null ? waterSprite : GhostSprite;
        public Sprite GhostSprite { get { resources.Check(ghostSprite, "ghostSprite"); return ghostSprite; } }
        public Sprite OutlineSprite { get { resources.Check(outlineSprite, "outlineSprite"); return outlineSprite; } }
        public RotationScoreStyle ScoreStyle => scoreStyle;
        public Material ScoreMaterial => scoreStyle != null ? scoreStyle.Material : null;
        public GestureSettingsAsset Gestures => gestures;
        public float HoldDelay => holdDelay;
        public float MoveRepeat => moveRepeat;
        public float DownRepeat => downRepeat;
        public float MinimumZoom => minimumZoom;
        public float MaximumZoom => maximumZoom;
        public float WheelZoomStep => wheelZoomStep;
        public float BoardZoom => boardZoom;
        public float PreviewPadding => previewPadding;
        public float CellGapRatio => cellGapRatio;
        public float OutlineWidth => outlineWidth;
        public float OutlineDashPixels => outlineDashPixels;
        public Color OutlineColor => outlineColor;
        public Color TargetFillColor => targetFillColor;
        public float GhostAlpha => ghostAlpha;
        public float Duration(RotationBattleEventKind kind) => kind == RotationBattleEventKind.Rotate ? rotateSeconds
            : kind == RotationBattleEventKind.Clear ? clearSeconds : kind == RotationBattleEventKind.Compact ? compactSeconds
            : kind == RotationBattleEventKind.Spread ? motion.spreadSeconds : 0;
        public Sprite Sprite(string id)
        {
            if (RotationShapes.IsCement(id)) return CementSprite;
            if (RotationShapes.IsWater(id)) return WaterSprite;
            if (RotationShapes.IsCrate(id)) return CrateSprite;
            if (colors != null)
                foreach (var binding in colors)
                    if (binding != null && binding.id == id && binding.sprite != null) return binding.sprite;
            resources.Error("colors/" + id, "Sprite unavailable; its draw is skipped.");
            return null;
        }
        public string ColoredScore(int value) => scoreStyle.Format(value);
        public void Validate()
        {
            if (axisSprite == null || pivotSprite == null || ghostSprite == null || outlineSprite == null || scoreStyle == null || gestures == null || colors == null || colors.Length != 7)
                throw new InvalidOperationException("Battle presentation asset is incomplete.");
            scoreStyle.Validate();
            var ids = new HashSet<string>();
            foreach (var color in colors) if (color == null || !RotationShapes.IsType(color.id) || color.sprite == null || !ids.Add(color.id))
                throw new InvalidOperationException("Battle colour mapping is invalid.");
            ValidateRuntime();
        }
        public void ValidateRuntime()
        {
            if (motion == null) throw new InvalidOperationException("Battle motion configuration is missing.");
            motion.Validate();
            if (gestures == null) throw new InvalidOperationException("RotationBattlePresentation.gestures binding is required for battle input.");
            foreach (float value in new[] { holdDelay, moveRepeat, downRepeat, previewPadding,
                outlineWidth, outlineDashPixels, rotateSeconds, clearSeconds, compactSeconds, minimumZoom, maximumZoom, wheelZoomStep, boardZoom })
                if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0) throw new InvalidOperationException("Battle presentation timing/size is invalid.");
            if (cellGapRatio < 0 || cellGapRatio >= 1 || float.IsNaN(ghostAlpha) || ghostAlpha <= 0 || ghostAlpha > 1) throw new InvalidOperationException("Battle presentation alpha/gap is invalid.");
            if (minimumZoom > 1 || maximumZoom < 1 || minimumZoom >= maximumZoom)
                throw new InvalidOperationException("Battle zoom limits must contain the default scale of one.");
            if (outlineSprite != null && outlineDashPixels > outlineSprite.rect.width)
                throw new InvalidOperationException("Outline dash length must fit inside the source sprite width.");
            gestures.CreateSettings();
        }
    }
}
