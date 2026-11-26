using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Rotation.Battle;
using Rotation.Levels;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Rotation
{
    /// <summary>
    /// Procedural 60fps UGUI Perler-Bead 3-state stage, orbital/spring physics, sky backdrop crossfader,
    /// frameless header/counter HUD, and zero-reflow inlaid progress groove for MainView.
    /// Zero per-frame GC allocations in Tick / OnPopulateMesh.
    /// </summary>
    public sealed class MainViewBeadStage : IDisposable
    {
        public const int DefaultTotalLevels = RotationMainProgress.TotalLevelCount;
        public const float OrbitRadius = 5.0f;
        public const float OrbitDegrees = 40f;
        public const float BaseStaggerSeconds = 0.015f;
        public const float MaxTotalStaggerSeconds = 0.54f;
        public const float SpringResponse = 0.42f;
        public const float SpringZeta = 0.94f;
        public const float TurnOutSeconds = 0.300f;
        public const float ReturnHomeSpeedScale = 0.82f;
        public const float EnterBattleScatterSeconds = 0.480f;
        public const float EnterBattleScatterMultiplier = 1.6f;
        public const float EnterBattleUiScatterAmplitude = 1.2f;
        public const float EnterBattleZoomSeconds = EnterBattleScatterSeconds;
        public const float EnterBattleZoomScale = 1.09f;

        private const int MaxBeadPool = 68;
        private const int MaxAxisPool = 16;
        private const int MaxNotchPool = 4;
        private const int MaxOutlinePool = 64;
        private const int MaxBurstParticles = 16;
        private const int MaxConvergenceBeads = 12;
        private const int MaxRipples = 8;
        private const int MaxShockRings = 4;
        private const int MaxStageTiles = MaxBeadPool + MaxAxisPool;

        private static readonly string[] ColorSuffixes =
        {
            "yellow", "orange", "pink", "green", "purple", "lightblue", "deepblue"
        };

        private static readonly int[] BurstColorIndices = { 0, 1, 2, 5 }; // yellow, orange, pink, lightblue
        private static readonly float[] PentatonicPitches = { 1.00f, 1.122f, 1.260f, 1.498f, 1.682f, 1.888f };

        private static string[] cachedHeaderLabels;
        private static string[] cachedCounterLabels;
        private static int cachedLabelTotalCount;
        private static PaletteCatalog sharedPalettes;

        private readonly RectTransform mainRoot;
        private readonly RectTransform panelRect;
        private readonly Button continueButton;
        private readonly Button restartButton;
        private readonly Button settingButton;
        private readonly TMP_Text continueText;
        private readonly TMP_Text restartText;
        private readonly TMP_FontAsset uiFont;

        private RotationSoundReactiveGraphic bgSkyGraphic;
        private MainViewSkyBlendGraphic skyBlendGraphic;
        private MainViewGestureSurface gestureSurface;

        private RectTransform stageRoot;
        private RectTransform stagePivot;
        private MainViewStageUnderlayGraphic underlayGraphic;
        private RectTransform outlineLayer;
        private RectTransform beadLayer;
        private MainViewStageOverlayGraphic overlayGraphic;
        private RectTransform screenParticlesLayer;

        private RectTransform headerRoot;
        private CanvasGroup headerCanvasGroup;
        private TMP_Text levelBadgeText;

        private RectTransform footerRoot;
        private CanvasGroup footerCanvasGroup;
        private Button prevLevelButton;
        private Button nextLevelButton;
        private TMP_Text counterText;
        private RectTransform grooveOuterRect;
        private RectTransform grooveFillRect;
        private MainViewGrooveFillGraphic grooveFillGraphic;

        private CanvasGroup continueCanvasGroup;
        private CanvasGroup restartCanvasGroup;
        private RectTransform continueRect;
        private RectTransform restartRect;
        private Image ctaSheenImage;
        private RectTransform ctaSheenRect;

        private TMP_Text calloutText;
        private RectTransform calloutRect;

        private Material skyTextMaterial;
        private Material calloutTextMaterial;
        private Texture2D proceduralFxTexture;
        private Sprite proceduralSolidSprite;

        private RotationAtlasSprites blockSprites;
        private readonly Sprite[] beadColorSprites = new Sprite[7];
        private Sprite axisSprite;
        private Sprite slotSprite;
        private Sprite outlineSprite;

        private RotationLevelDocument levelDocument;
        private RotationMainProgress currentProgress;
        private int totalLevels = DefaultTotalLevels;
        private int viewedLevelIndex;

        private readonly BeadSlot[] beadPool = new BeadSlot[MaxBeadPool];
        private readonly BeadSlot[] axisPool = new BeadSlot[MaxAxisPool];
        private readonly BeadSlot[] notchPool = new BeadSlot[MaxNotchPool];
        private readonly RotationCellImage[] outlinePool = new RotationCellImage[MaxOutlinePool];
        private readonly BeadSlot[] burstPool = new BeadSlot[MaxBurstParticles];
        private readonly BeadSlot[] convergencePool = new BeadSlot[MaxConvergenceBeads];

        private readonly StageTile[] tiles = new StageTile[MaxStageTiles];
        private int tileCount;
        private int nonAxisCount;

        private readonly List<RotationCell> occupiedScratch = new List<RotationCell>(96);
        private readonly HashSet<RotationCell> axisSetScratch = new HashSet<RotationCell>();
        private readonly HashSet<RotationCell> notchSetScratch = new HashSet<RotationCell>();
        private readonly HashSet<RotationCell> contourSetScratch = new HashSet<RotationCell>();
        private RotationOutlineRun[] contourRuns = Array.Empty<RotationOutlineRun>();
        private bool outlineCacheValid;
        private float lastOutlineAlpha = -1f, lastOutlineReveal = -1f, lastOutlineNotchBoost = -1f, lastOutlineCellPx = -1f;
        private readonly bool[] contourRunIsNotch = new bool[MaxOutlinePool];
        private readonly RotationCell[] currentNotchCells = new RotationCell[3];
        private int currentNotchCount;

        private readonly RippleWave[] ripples = new RippleWave[MaxRipples];
        private readonly ShockRing[] shockRings = new ShockRing[MaxShockRings];
        private readonly BurstParticle[] burstParticles = new BurstParticle[MaxBurstParticles];
        private readonly ConvergenceBead[] convergenceBeads = new ConvergenceBead[MaxConvergenceBeads];

        // Analytical spring states
        private float axisSpringAngle;
        private float axisSpringVel;
        private float axisSpringTarget;
        private float pivotSpringX, pivotSpringVx;
        private float pivotSpringY, pivotSpringVy;

        // Stage geometry & visual state
        private float stageAxisX, stageAxisY;
        private float stageMidX, stageMidY;
        private float stageSpanX = 5f, stageSpanY = 5f;
        private float stageMinDiag = -4f, stageMaxDiag = 4f;
        private float cellPx = 84f;
        private float targetPivotX, targetPivotY;
        private RotationMainLevelState visualState = RotationMainLevelState.Current;
        private bool useNotch;

        // Timing & choreographies
        private float animTime;
        private float growElapsed = 10f;
        private float outlineElapsed = 10f;
        private float shimmerElapsed = 0.25f;
        private int convergeDir = 1;
        private double lastDockAudioTime = -10.0;

        private bool hasSwitchAnim;
        private float switchElapsed;
        private float switchDuration;
        private int switchDir;
        private int switchNextIndex;
        private float switchStartAngle;

        private bool notchSnapped;
        private float notchElapsed;
        private float notchHitstop;
        private float notchAutoResetTimer;
        private float notchSpawnBeadsDelay = -1f;

        private float numeralPopElapsed = 10f;
        private float displayedGrooveFill = 0.025f;
        private float targetGrooveFill = 0.025f;
        private float groovePulseElapsed = 10f;
        private float ctaSheenElapsed = 10f;
        private float calloutElapsed = 10f;

        private struct UiScatterNode
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public Vector2 BasePos;
            public Vector2 ScatterOffset;
            public float TargetScale;
            public float Delay;
        }

        private readonly UiScatterNode[] uiScatterNodes = new UiScatterNode[12];
        private int uiScatterCount;
        private bool uiScatterNodesCached;
        private bool uiScatterBaselinesCaptured;
        private bool uiScatterExitDone;

        private bool enteringBattle;
        private bool enterBattleCallbackFired;
        private float enterBattleElapsed;
        private float enterBattleDuration = EnterBattleScatterSeconds;
        private float enterBattleStartAngle;
        private Action enterBattleCompleted;
        private TaskCompletionSource<bool> enterBattleWaiter;

        private bool returningFromBattle;
        private float returnUiElapsed;

        // Critically damped C1 stage dock spring (zeta = 1.0, Tr = 0.27s — zero overshoot, zero wobble!)
        private float dockScale = 1f, dockScaleVel;
        private float dockShiftX, dockShiftXVel;
        private float dockShiftY, dockShiftYVel;
        private bool hasSeamlessBattleTarget;
        private float seamlessTargetScale = EnterBattleZoomScale;
        private float seamlessTargetShiftX;
        private float seamlessTargetShiftY;
        private float battleTargetFillAlpha;

        private Vector2 lastPanelSize;
        private bool restartVisible;
        private bool reducedMotion;
        private bool disposed;

        public int ViewedLevelIndex => viewedLevelIndex;
        public int ActiveTargetLevelIndex => hasSwitchAnim ? switchNextIndex : viewedLevelIndex;
        public int TotalLevels => totalLevels;
        public bool IsEnteringBattle => enteringBattle;
        public bool IsEnterBattleScatterComplete => !enteringBattle || enterBattleElapsed >= enterBattleDuration;
        public bool IsIdleSettled => !enteringBattle && !hasSwitchAnim && !returningFromBattle && growElapsed >= 1.15f;
        public Vector2 StageAxisCentroid => new Vector2(stageAxisX, stageAxisY);
        public bool ReducedMotion
        {
            get => reducedMotion;
            set => reducedMotion = value;
        }

        private struct BeadSlot
        {
            public GameObject Root;
            public RectTransform Carrier;
            public RectTransform SpriteRect;
            public Image Image;
            public bool Active;

            public void SetActive(bool active)
            {
                if (Active == active) return;
                Active = active;
                Root.SetActive(active);
            }
        }

        private struct StageTile
        {
            public int X, Y;
            public int ColorIndex; // 0..6 for Cleared/Notch, -1 for Slot, -2 for Locked, -3 for Axis, -4 for AxisDim
            public bool IsAxis;
            public bool IsNotch;
            public float Dist;
            public float RadialAng;
            public float FlyDur;
            public float SortKey;
            public int OrderIndex;
            public int ScatterOrder;
            public float ScatterCos;
            public float ScatterSin;
            public float ScatterDeg;
            public float ScatterDurFactor;
            public float ScatterOutCells;
            public bool DockedPlayed;

            // Per-frame evaluated values shared with Underlay & Overlay graphics
            public bool Visible;
            public float DrawX, DrawY;
            public float Size;
            public float Alpha;
            public float Bright;
            public float StrainDeg;
            public float StrainStretch;
            public float UniformScale;
            public float WaveCrest;
        }

        private struct RippleWave
        {
            public bool Active;
            public float GridX, GridY;
            public float Elapsed;
            public float Power;
        }

        private struct ShockRing
        {
            public bool Active;
            public float LocalX, LocalY;
            public float Elapsed;
            public float MaxRadius;
        }

        private struct BurstParticle
        {
            public bool Active;
            public float X, Y;
            public float Vx, Vy;
            public float Size;
            public int ColorIndex;
            public float Life, MaxLife;
        }

        private struct ConvergenceBead
        {
            public bool Active;
            public float Sx, Sy;
            public float Bx, By;
            public float P1x, P1y;
            public float P2x, P2y;
            public int ColorIndex;
            public float Size;
            public float Delay;
            public float Elapsed;
            public float ScatterDur;
            public float ArcProgress;
            public float ArcDur;
            public int Index;
        }

        public MainViewBeadStage(
            RectTransform mainRoot,
            RectTransform panelRect,
            Button continueButton,
            Button restartButton,
            Button settingButton,
            TMP_Text restartText,
            TMP_Text profileName)
        {
            this.mainRoot = mainRoot ?? throw new ArgumentNullException(nameof(mainRoot));
            this.panelRect = panelRect ?? throw new ArgumentNullException(nameof(panelRect));
            this.continueButton = continueButton;
            this.restartButton = restartButton;
            this.settingButton = settingButton;
            this.restartText = restartText;
            continueText = continueButton != null ? continueButton.GetComponentInChildren<TMP_Text>(true) : null;
            uiFont = restartText != null && restartText.font != null
                ? restartText.font
                : profileName != null ? profileName.font : null;

            Material baseTextMat = profileName != null && profileName.fontSharedMaterial != null
                ? profileName.fontSharedMaterial
                : restartText != null && restartText.fontSharedMaterial != null
                    ? restartText.fontSharedMaterial
                    : uiFont != null ? uiFont.material : null;

            EnsureLabelCaches(DefaultTotalLevels);
            EnsureSharedPalettes();
            BuildProceduralTexturesAndMaterials(baseTextMat);
            HideLegacyDecorations();
            BuildHierarchy();
            ApplyResponsiveLayout(forceRebuildStage: false);
        }

        private static void EnsureLabelCaches(int count)
        {
            if (cachedHeaderLabels != null && cachedLabelTotalCount == count) return;
            cachedLabelTotalCount = count;
            cachedHeaderLabels = new string[count];
            cachedCounterLabels = new string[count];
            for (int i = 0; i < count; i++)
            {
                int num = i + 1;
                cachedHeaderLabels[i] = "第 " + num + " 关";
                cachedCounterLabels[i] = num + " / " + count;
            }
        }

        private static void EnsureSharedPalettes()
        {
            if (sharedPalettes != null) return;
            sharedPalettes = PaletteCatalog.Load();
        }

        private void BuildProceduralTexturesAndMaterials(Material baseTextMat)
        {
            const int texSize = 64;
            proceduralFxTexture = new Texture2D(texSize, texSize, TextureFormat.RGBA32, false)
            {
                name = "MainViewBeadStageFxAtlas",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };

            // Pack 4 procedural 32x32 quadrants in one 64x64 texture so Underlay & Overlay each batch in 1 draw call:
            // Q0 (0..31, 0..31): Soft radial glow (for stage center halo)
            // Q1 (32..63, 0..31): Crisp anti-aliased ring (for shock rings & crystal pegboard inner socket ring)
            // Q2 (0..31, 32..63): Solid rounded square fill (for drop shadows, Blackbody gloss flash & fallback blocks)
            // Q3 (32..63, 32..63): Crisp rounded square border frame (for Current crystal slot border & Locked frost rim)
            var pixels = new Color32[texSize * texSize];
            for (int y = 0; y < 32; y++)
            {
                for (int x = 0; x < 32; x++)
                {
                    float nx = (x + 0.5f) / 32f * 2f - 1f;
                    float ny = (y + 0.5f) / 32f * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);

                    // Q0: Soft radial falloff
                    float haloA = Mathf.Clamp01(1f - r);
                    haloA = haloA * haloA * (3f - 2f * haloA);
                    pixels[y * texSize + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(haloA * 255f));

                    // Q1: Crisp ring around r = 0.76, half-width = 0.14
                    float ringDist = Mathf.Abs(r - 0.76f);
                    float ringA = 1f - SmoothStep(0.06f, 0.18f, ringDist);
                    pixels[y * texSize + (x + 32)] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(ringA * 255f));

                    // Rounded box SDF (half-size = 0.88, corner radius = 0.34)
                    float qx = Mathf.Abs(nx) - 0.54f;
                    float qy = Mathf.Abs(ny) - 0.54f;
                    float sdf = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f))
                        + Mathf.Min(Mathf.Max(qx, qy), 0f) - 0.34f;

                    // Q2: Solid rounded square
                    float fillA = 1f - SmoothStep(-0.05f, 0.06f, sdf);
                    pixels[(y + 32) * texSize + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(fillA * 255f));

                    // Q3: Rounded square border stroke
                    float borderDist = Mathf.Abs(sdf + 0.06f);
                    float borderA = 1f - SmoothStep(0.045f, 0.13f, borderDist);
                    pixels[(y + 32) * texSize + (x + 32)] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(borderA * 255f));
                }
            }
            proceduralFxTexture.SetPixels32(pixels);
            proceduralFxTexture.Apply(false, false);

            proceduralSolidSprite = Sprite.Create(
                proceduralFxTexture,
                new Rect(0f, 32f, 32f, 32f),
                new Vector2(0.5f, 0.5f),
                100f);
            proceduralSolidSprite.name = "MainViewProceduralBead";
            proceduralSolidSprite.hideFlags = HideFlags.HideAndDontSave;

            if (baseTextMat != null)
            {
                ShaderUtilities.GetShaderPropertyIDs();
                skyTextMaterial = new Material(baseTextMat)
                {
                    name = "MainViewSkyHudSdf",
                    hideFlags = HideFlags.HideAndDontSave
                };
                if (skyTextMaterial.HasProperty(ShaderUtilities.ID_FaceColor))
                    skyTextMaterial.SetColor(ShaderUtilities.ID_FaceColor, Color.white);
                if (skyTextMaterial.HasProperty(ShaderUtilities.ID_OutlineWidth))
                    skyTextMaterial.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.15f);
                if (skyTextMaterial.HasProperty(ShaderUtilities.ID_OutlineSoftness))
                    skyTextMaterial.SetFloat(ShaderUtilities.ID_OutlineSoftness, 0.04f);
                if (skyTextMaterial.HasProperty(ShaderUtilities.ID_OutlineColor))
                    skyTextMaterial.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0.04f, 0.10f, 0.24f, 0.38f));
                skyTextMaterial.EnableKeyword(ShaderUtilities.Keyword_Underlay);
                if (skyTextMaterial.HasProperty(ShaderUtilities.ID_UnderlayColor))
                    skyTextMaterial.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0.03f, 0.09f, 0.23f, 0.30f));
                if (skyTextMaterial.HasProperty(ShaderUtilities.ID_UnderlayOffsetX))
                    skyTextMaterial.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
                if (skyTextMaterial.HasProperty(ShaderUtilities.ID_UnderlayOffsetY))
                    skyTextMaterial.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.32f);
                if (skyTextMaterial.HasProperty(ShaderUtilities.ID_UnderlayDilate))
                    skyTextMaterial.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.08f);
                if (skyTextMaterial.HasProperty(ShaderUtilities.ID_UnderlaySoftness))
                    skyTextMaterial.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.28f);

                calloutTextMaterial = new Material(baseTextMat)
                {
                    name = "MainViewArcadeCalloutSdf",
                    hideFlags = HideFlags.HideAndDontSave
                };
                if (calloutTextMaterial.HasProperty(ShaderUtilities.ID_FaceColor))
                    calloutTextMaterial.SetColor(ShaderUtilities.ID_FaceColor, Color.white);
                if (calloutTextMaterial.HasProperty(ShaderUtilities.ID_OutlineWidth))
                    calloutTextMaterial.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.24f);
                if (calloutTextMaterial.HasProperty(ShaderUtilities.ID_OutlineColor))
                    calloutTextMaterial.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0.52f, 0.24f, 0.04f, 0.90f));
                calloutTextMaterial.EnableKeyword(ShaderUtilities.Keyword_Underlay);
                if (calloutTextMaterial.HasProperty(ShaderUtilities.ID_UnderlayColor))
                    calloutTextMaterial.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0.04f, 0.09f, 0.23f, 0.38f));
                if (calloutTextMaterial.HasProperty(ShaderUtilities.ID_UnderlayOffsetY))
                    calloutTextMaterial.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.36f);
                if (calloutTextMaterial.HasProperty(ShaderUtilities.ID_UnderlaySoftness))
                    calloutTextMaterial.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.22f);
            }
        }

        private void HideLegacyDecorations()
        {
            var deco = panelRect.Find("Deco");
            if (deco != null) deco.gameObject.SetActive(false);

            var level = panelRect.Find("Level");
            if (level != null) level.gameObject.SetActive(false);

            var bookBtn = panelRect.Find("BookBtn");
            if (bookBtn != null) bookBtn.gameObject.SetActive(false);

            var rankBtn = panelRect.Find("RankBtn");
            if (rankBtn != null) rankBtn.gameObject.SetActive(false);
        }

        private void BuildHierarchy()
        {
            // 1. Sky backdrop crossfade layer right above Bg and behind Panel
            bgSkyGraphic = mainRoot.GetComponentInChildren<RotationSoundReactiveGraphic>(true);
            var skyBlendGo = new GameObject("SkyThemeBlend", typeof(RectTransform), typeof(CanvasRenderer), typeof(MainViewSkyBlendGraphic));
            skyBlendGo.layer = 5;
            var skyBlendRect = (RectTransform)skyBlendGo.transform;
            skyBlendRect.SetParent(mainRoot, false);
            skyBlendRect.anchorMin = Vector2.zero;
            skyBlendRect.anchorMax = Vector2.one;
            skyBlendRect.offsetMin = skyBlendRect.offsetMax = Vector2.zero;
            int panelIndex = panelRect.GetSiblingIndex();
            skyBlendRect.SetSiblingIndex(Mathf.Max(0, panelIndex));
            skyBlendGraphic = skyBlendGo.GetComponent<MainViewSkyBlendGraphic>();
            skyBlendGraphic.raycastTarget = false;
            skyBlendGraphic.HasUnderlyingSkyGraphic = bgSkyGraphic != null;

            // 2. Invisible full-panel swipe & tap gesture surface at index 0 inside Panel (behind all buttons)
            var gestureGo = new GameObject("StageGestureSurface", typeof(RectTransform), typeof(CanvasRenderer), typeof(MainViewGestureSurface));
            gestureGo.layer = 5;
            var gestureRect = (RectTransform)gestureGo.transform;
            gestureRect.SetParent(panelRect, false);
            gestureRect.SetAsFirstSibling();
            gestureRect.anchorMin = Vector2.zero;
            gestureRect.anchorMax = Vector2.one;
            gestureRect.offsetMin = gestureRect.offsetMax = Vector2.zero;
            gestureSurface = gestureGo.GetComponent<MainViewGestureSurface>();
            gestureSurface.Bind(this);

            // 3. Center Perler-Bead Stage Root (placed right above gestureSurface, behind buttons/header)
            var stageRootGo = new GameObject("PerlerBeadStage", typeof(RectTransform));
            stageRootGo.layer = 5;
            stageRoot = (RectTransform)stageRootGo.transform;
            stageRoot.SetParent(panelRect, false);
            stageRoot.SetSiblingIndex(1);
            stageRoot.anchorMin = stageRoot.anchorMax = stageRoot.pivot = new Vector2(0.5f, 0.5f);
            stageRoot.anchoredPosition = Vector2.zero;
            stageRoot.sizeDelta = Vector2.zero;

            var pivotGo = new GameObject("StagePivot", typeof(RectTransform));
            pivotGo.layer = 5;
            stagePivot = (RectTransform)pivotGo.transform;
            stagePivot.SetParent(stageRoot, false);
            stagePivot.anchorMin = stagePivot.anchorMax = stagePivot.pivot = new Vector2(0.5f, 0.5f);
            stagePivot.anchoredPosition = Vector2.zero;
            stagePivot.sizeDelta = Vector2.zero;

            var underlayGo = new GameObject("StageUnderlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(MainViewStageUnderlayGraphic));
            underlayGo.layer = 5;
            var underlayRect = (RectTransform)underlayGo.transform;
            underlayRect.SetParent(stagePivot, false);
            underlayRect.anchorMin = underlayRect.anchorMax = underlayRect.pivot = new Vector2(0.5f, 0.5f);
            underlayRect.sizeDelta = new Vector2(1800f, 1800f);
            underlayGraphic = underlayGo.GetComponent<MainViewStageUnderlayGraphic>();
            underlayGraphic.Bind(this, proceduralFxTexture);

            var outlineGo = new GameObject("OutlineLayer", typeof(RectTransform));
            outlineGo.layer = 5;
            outlineLayer = (RectTransform)outlineGo.transform;
            outlineLayer.SetParent(stagePivot, false);
            outlineLayer.anchorMin = outlineLayer.anchorMax = outlineLayer.pivot = new Vector2(0.5f, 0.5f);
            outlineLayer.sizeDelta = Vector2.zero;

            for (int i = 0; i < MaxOutlinePool; i++)
            {
                var segGo = new GameObject("OutlineRun", typeof(RectTransform), typeof(CanvasRenderer), typeof(RotationCellImage));
                segGo.layer = 5;
                var segImg = segGo.GetComponent<RotationCellImage>();
                segImg.raycastTarget = false;
                segImg.rectTransform.SetParent(outlineLayer, false);
                segImg.rectTransform.anchorMin = segImg.rectTransform.anchorMax = segImg.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                segGo.SetActive(false);
                outlinePool[i] = segImg;
            }

            var beadGo = new GameObject("BeadLayer", typeof(RectTransform));
            beadGo.layer = 5;
            beadLayer = (RectTransform)beadGo.transform;
            beadLayer.SetParent(stagePivot, false);
            beadLayer.anchorMin = beadLayer.anchorMax = beadLayer.pivot = new Vector2(0.5f, 0.5f);
            beadLayer.sizeDelta = Vector2.zero;

            for (int i = 0; i < MaxBeadPool; i++) beadPool[i] = CreateBeadSlot(beadLayer, "Bead");
            for (int i = 0; i < MaxAxisPool; i++) axisPool[i] = CreateBeadSlot(beadLayer, "Shaft");
            for (int i = 0; i < MaxNotchPool; i++) notchPool[i] = CreateBeadSlot(beadLayer, "Notch");

            var overlayGo = new GameObject("StageOverlayFx", typeof(RectTransform), typeof(CanvasRenderer), typeof(MainViewStageOverlayGraphic));
            overlayGo.layer = 5;
            var overlayRect = (RectTransform)overlayGo.transform;
            overlayRect.SetParent(stagePivot, false);
            overlayRect.anchorMin = overlayRect.anchorMax = overlayRect.pivot = new Vector2(0.5f, 0.5f);
            overlayRect.sizeDelta = new Vector2(1800f, 1800f);
            overlayGraphic = overlayGo.GetComponent<MainViewStageOverlayGraphic>();
            overlayGraphic.Bind(this, proceduralFxTexture);

            // 4. Frameless Top Numeric Header ("第 X 关")
            var headerGo = new GameObject("UiLevelHeader", typeof(RectTransform), typeof(CanvasGroup));
            headerGo.layer = 5;
            headerRoot = (RectTransform)headerGo.transform;
            headerRoot.SetParent(panelRect, false);
            headerRoot.anchorMin = headerRoot.anchorMax = new Vector2(0.5f, 1f);
            headerRoot.pivot = new Vector2(0.5f, 0.5f);
            headerRoot.sizeDelta = new Vector2(560f, 110f);
            headerCanvasGroup = headerGo.GetComponent<CanvasGroup>();
            headerCanvasGroup.blocksRaycasts = false;
            headerCanvasGroup.interactable = false;

            levelBadgeText = CreateTmpText(headerRoot, "LevelBadge", "第 1 关", 74f, FontStyles.Bold, skyTextMaterial);
            levelBadgeText.characterSpacing = 10f;
            levelBadgeText.rectTransform.anchorMin = Vector2.zero;
            levelBadgeText.rectTransform.anchorMax = Vector2.one;
            levelBadgeText.rectTransform.offsetMin = levelBadgeText.rectTransform.offsetMax = Vector2.zero;

            // 5. Frameless < XX / 40 > Counter + Zero-Reflow Inlaid Progress Groove
            var footerGo = new GameObject("UiLevelFooter", typeof(RectTransform), typeof(CanvasGroup));
            footerGo.layer = 5;
            footerRoot = (RectTransform)footerGo.transform;
            footerRoot.SetParent(panelRect, false);
            footerRoot.anchorMin = footerRoot.anchorMax = new Vector2(0.5f, 0.5f);
            footerRoot.pivot = new Vector2(0.5f, 0.5f);
            footerRoot.sizeDelta = new Vector2(620f, 108f);
            footerCanvasGroup = footerGo.GetComponent<CanvasGroup>();

            prevLevelButton = CreateChevronButton(footerRoot, "PrevLevelBtn", "<", new Vector2(-232f, -4f), () => SwipeSwitchLevel(-1));
            nextLevelButton = CreateChevronButton(footerRoot, "NextLevelBtn", ">", new Vector2(232f, -4f), () => SwipeSwitchLevel(1));

            counterText = CreateTmpText(footerRoot, "LevelCounter", "1 / 40", 35f, FontStyles.Bold, skyTextMaterial);
            counterText.characterSpacing = 14f;
            counterText.color = new Color(1f, 1f, 1f, 0.96f);
            counterText.rectTransform.anchorMin = counterText.rectTransform.anchorMax = counterText.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            counterText.rectTransform.anchoredPosition = new Vector2(0f, 18f);
            counterText.rectTransform.sizeDelta = new Vector2(360f, 48f);

            const float grooveWidth = 352f;
            const float grooveHeight = 19f;
            var grooveBgGo = new GameObject("ProgressGroove", typeof(RectTransform), typeof(CanvasRenderer), typeof(MainViewGrooveTrackGraphic), typeof(RectMask2D));
            grooveBgGo.layer = 5;
            grooveOuterRect = (RectTransform)grooveBgGo.transform;
            grooveOuterRect.SetParent(footerRoot, false);
            grooveOuterRect.anchorMin = grooveOuterRect.anchorMax = grooveOuterRect.pivot = new Vector2(0.5f, 0.5f);
            grooveOuterRect.anchoredPosition = new Vector2(0f, -24f);
            grooveOuterRect.sizeDelta = new Vector2(grooveWidth, grooveHeight);
            var grooveTrack = grooveBgGo.GetComponent<MainViewGrooveTrackGraphic>();
            grooveTrack.raycastTarget = false;

            var grooveFillGo = new GameObject("ProgressFill", typeof(RectTransform), typeof(CanvasRenderer), typeof(MainViewGrooveFillGraphic));
            grooveFillGo.layer = 5;
            grooveFillRect = (RectTransform)grooveFillGo.transform;
            grooveFillRect.SetParent(grooveOuterRect, false);
            grooveFillRect.anchorMin = grooveFillRect.anchorMax = grooveFillRect.pivot = new Vector2(0.5f, 0.5f);
            grooveFillRect.sizeDelta = new Vector2(grooveWidth, grooveHeight);
            grooveFillRect.anchoredPosition = new Vector2(-grooveWidth, 0f);
            grooveFillGraphic = grooveFillGo.GetComponent<MainViewGrooveFillGraphic>();
            grooveFillGraphic.raycastTarget = false;

            // 6. Screen-space Particles & Decoupled Arcade Callout (above stage & footer)
            var screenFxGo = new GameObject("ScreenParticles", typeof(RectTransform));
            screenFxGo.layer = 5;
            screenParticlesLayer = (RectTransform)screenFxGo.transform;
            screenParticlesLayer.SetParent(panelRect, false);
            screenParticlesLayer.anchorMin = screenParticlesLayer.anchorMax = screenParticlesLayer.pivot = new Vector2(0.5f, 0.5f);
            screenParticlesLayer.anchoredPosition = Vector2.zero;
            screenParticlesLayer.sizeDelta = Vector2.zero;

            for (int i = 0; i < MaxBurstParticles; i++) burstPool[i] = CreateBeadSlot(screenParticlesLayer, "BurstBead");
            for (int i = 0; i < MaxConvergenceBeads; i++) convergencePool[i] = CreateBeadSlot(screenParticlesLayer, "SArcBead");

            calloutText = CreateTmpText(screenParticlesLayer, "ArcadeCallout", "PERFECT!", 56f, FontStyles.Bold | FontStyles.Italic, calloutTextMaterial);
            calloutText.characterSpacing = 6f;
            calloutText.color = new Color(1f, 0.976f, 0.863f, 0f);
            calloutRect = calloutText.rectTransform;
            calloutRect.anchorMin = calloutRect.anchorMax = calloutRect.pivot = new Vector2(0.5f, 0.5f);
            calloutRect.sizeDelta = new Vector2(520f, 96f);
            calloutText.gameObject.SetActive(false);

            // 7. Style & tactile physics on existing prefab action buttons without breaking serialized references
            ConfigureExistingActionButtons();
        }

        private void ConfigureExistingActionButtons()
        {
            if (continueButton != null)
            {
                continueRect = continueButton.transform as RectTransform;
                continueCanvasGroup = continueButton.GetComponent<CanvasGroup>();
                if (continueCanvasGroup == null) continueCanvasGroup = continueButton.gameObject.AddComponent<CanvasGroup>();
                AttachTactileFeedback(continueButton.gameObject, 0.94f);
                if (continueText != null)
                {
                    continueText.enableAutoSizing = false;
                    continueText.fontSize = 54f;
                    continueText.fontStyle = FontStyles.Bold;
                    continueText.characterSpacing = 10f;
                    continueText.color = new Color(0.043f, 0.196f, 0.235f, 1f);
                }

                // Add lightweight clipped sheen sweep inside continueButton
                if (continueButton.GetComponent<RectMask2D>() == null)
                    continueButton.gameObject.AddComponent<RectMask2D>();
                var sheenGo = new GameObject("CtaSheen", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                sheenGo.layer = 5;
                ctaSheenRect = (RectTransform)sheenGo.transform;
                ctaSheenRect.SetParent(continueRect, false);
                ctaSheenRect.anchorMin = ctaSheenRect.anchorMax = ctaSheenRect.pivot = new Vector2(0.5f, 0.5f);
                ctaSheenRect.sizeDelta = new Vector2(180f, 260f);
                ctaSheenRect.localRotation = Quaternion.Euler(0f, 0f, -22f);
                ctaSheenImage = sheenGo.GetComponent<Image>();
                ctaSheenImage.raycastTarget = false;
                ctaSheenImage.sprite = proceduralSolidSprite;
                ctaSheenImage.color = new Color(1f, 0.99f, 0.92f, 0f);
                sheenGo.SetActive(false);
            }

            if (restartButton != null)
            {
                restartRect = restartButton.transform as RectTransform;
                restartCanvasGroup = restartButton.GetComponent<CanvasGroup>();
                if (restartCanvasGroup == null) restartCanvasGroup = restartButton.gameObject.AddComponent<CanvasGroup>();
                AttachTactileFeedback(restartButton.gameObject, 0.93f);
                if (restartButton.targetGraphic != null)
                {
                    restartButton.targetGraphic.color = new Color(0.88f, 0.96f, 1f, 0.86f);
                }
                if (restartText != null)
                {
                    restartText.enableAutoSizing = false;
                    restartText.fontSize = 38f;
                    restartText.fontStyle = FontStyles.Bold;
                    restartText.characterSpacing = 8f;
                }
            }

            if (settingButton != null)
            {
                AttachTactileFeedback(settingButton.gameObject, 0.90f);
                var settingLabel = settingButton.GetComponentInChildren<TMP_Text>(true);
                if (settingLabel != null)
                {
                    if (skyTextMaterial != null) settingLabel.fontSharedMaterial = skyTextMaterial;
                    settingLabel.color = new Color(1f, 1f, 1f, 0.96f);
                    settingLabel.fontStyle = FontStyles.Bold;
                    settingLabel.UpdateMeshPadding();
                }
            }

            // Ensure top edge controls and bottom buttons sit above stageRoot in sibling order
            if (continueRect != null) continueRect.SetAsLastSibling();
            if (restartRect != null) restartRect.SetAsLastSibling();
            if (footerRoot != null) footerRoot.SetAsLastSibling();
            if (headerRoot != null) headerRoot.SetAsLastSibling();
            if (screenParticlesLayer != null) screenParticlesLayer.SetAsLastSibling();
            if (settingButton != null) settingButton.transform.SetAsLastSibling();
            CacheUiScatterNodesOnce();
        }

        private static void AttachTactileFeedback(GameObject target, float pressScale)
        {
            if (target == null) return;
            var tactile = target.GetComponent<MainViewTactileButton>();
            if (tactile == null) tactile = target.AddComponent<MainViewTactileButton>();
            tactile.PressScale = pressScale;
        }

        private BeadSlot CreateBeadSlot(RectTransform parent, string name)
        {
            var carrierGo = new GameObject(name, typeof(RectTransform));
            carrierGo.layer = 5;
            var carrier = (RectTransform)carrierGo.transform;
            carrier.SetParent(parent, false);
            carrier.anchorMin = carrier.anchorMax = carrier.pivot = new Vector2(0.5f, 0.5f);
            carrier.sizeDelta = Vector2.zero;

            var imgGo = new GameObject("Sprite", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            imgGo.layer = 5;
            var spriteRect = (RectTransform)imgGo.transform;
            spriteRect.SetParent(carrier, false);
            spriteRect.anchorMin = spriteRect.anchorMax = spriteRect.pivot = new Vector2(0.5f, 0.5f);
            var img = imgGo.GetComponent<Image>();
            img.raycastTarget = false;
            img.preserveAspect = true;

            carrierGo.SetActive(false);
            return new BeadSlot
            {
                Root = carrierGo,
                Carrier = carrier,
                SpriteRect = spriteRect,
                Image = img,
                Active = false
            };
        }

        private TMP_Text CreateTmpText(RectTransform parent, string name, string initialText, float fontSize, FontStyles style, Material sharedMat)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.layer = 5;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.raycastTarget = false;
            if (uiFont != null) tmp.font = uiFont;
            if (sharedMat != null) tmp.fontSharedMaterial = sharedMat;
            tmp.text = initialText;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.richText = false;
            tmp.color = Color.white;
            tmp.UpdateMeshPadding();
            return tmp;
        }

        private Button CreateChevronButton(RectTransform parent, string name, string symbol, Vector2 anchoredPos, Action onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            go.layer = 5;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = new Vector2(92f, 92f);

            var hitBg = go.GetComponent<Image>();
            hitBg.sprite = proceduralSolidSprite;
            hitBg.color = new Color(1f, 1f, 1f, 0.08f);
            hitBg.raycastTarget = true;

            var btn = go.GetComponent<Button>();
            btn.transition = Selectable.Transition.ColorTint;
            var colors = btn.colors;
            colors.normalColor = new Color(1f, 1f, 1f, 1f);
            colors.highlightedColor = new Color(1f, 1f, 1f, 1.35f);
            colors.pressedColor = new Color(1f, 1f, 1f, 1.85f);
            colors.disabledColor = new Color(1f, 1f, 1f, 0.35f);
            colors.fadeDuration = 0.08f;
            btn.colors = colors;
            btn.targetGraphic = hitBg;
            btn.onClick.AddListener(() =>
            {
                if (!enteringBattle) onClick?.Invoke();
            });

            var label = CreateTmpText(rect, "Chevron", symbol, 48f, FontStyles.Bold, skyTextMaterial);
            label.color = new Color(1f, 1f, 1f, 0.92f);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;

            AttachTactileFeedback(go, 0.86f);
            return btn;
        }

        public void SetBlockSprites(RotationAtlasSprites sprites)
        {
            blockSprites = sprites;
            for (int i = 0; i < ColorSuffixes.Length; i++)
            {
                beadColorSprites[i] = sprites?.Get("sq_" + ColorSuffixes[i]);
            }
            axisSprite = sprites?.Get("sq_axis") ?? sprites?.Get("sq_center");
            slotSprite = sprites?.Get("sq_trans") ?? beadColorSprites[5];
            outlineSprite = sprites?.Get("sq_line");
            RefreshPooledSprites();
        }

        public void SetLevels(RotationLevelDocument document)
        {
            levelDocument = document;
            int nextCount = document?.levels != null && document.levels.Length > 0
                ? document.levels.Length
                : DefaultTotalLevels;
            if (nextCount != totalLevels)
            {
                totalLevels = nextCount;
                EnsureLabelCaches(totalLevels);
            }
            viewedLevelIndex = Mathf.Clamp(viewedLevelIndex, 0, totalLevels - 1);
            BuildLevelStage(viewedLevelIndex, instant: true, spinDir: 1);
        }

        public void SetProgress(RotationMainProgress progress, bool resetViewToCurrent = true)
        {
            CancelBattleAnticipationVisuals();
            currentProgress = progress;
            restartVisible = progress.HasSavedRun || progress.CurrentLevelIndex > 0;
            if (restartButton != null)
                restartButton.gameObject.SetActive(restartVisible);

            if (continueText != null)
            {
                continueText.text = (progress.CurrentLevelIndex == 0 && !progress.HasSavedRun)
                    ? "开始游戏"
                    : "继续游戏";
            }

            ApplyResponsiveLayout(forceRebuildStage: false);

            int targetIdx = Mathf.Clamp(progress.CurrentLevelIndex, 0, totalLevels - 1);
            if (resetViewToCurrent)
            {
                hasSwitchAnim = false;
                viewedLevelIndex = targetIdx;
                BuildLevelStage(viewedLevelIndex, instant: false, spinDir: 1);
                SyncSkyTheme(viewedLevelIndex, immediate: animTime < 0.02f);
            }
            else
            {
                BuildLevelStage(viewedLevelIndex, instant: true, spinDir: convergeDir);
            }
        }

        public void SetInteractable(bool interactable)
        {
            bool allow = interactable && !enteringBattle;
            if (prevLevelButton != null) prevLevelButton.interactable = allow;
            if (nextLevelButton != null) nextLevelButton.interactable = allow;
            if (gestureSurface != null) gestureSurface.raycastTarget = allow;
        }

        public void SelectLevel(int levelIndex, bool instant = false)
        {
            if (enteringBattle || totalLevels <= 0) return;
            int clamped = ((levelIndex % totalLevels) + totalLevels) % totalLevels;
            if (instant || reducedMotion)
            {
                hasSwitchAnim = false;
                viewedLevelIndex = clamped;
                BuildLevelStage(viewedLevelIndex, instant: true, spinDir: 1);
                SyncSkyTheme(viewedLevelIndex, immediate: false);
                return;
            }
            int activeIdx = ActiveTargetLevelIndex;
            if (clamped == activeIdx && !hasSwitchAnim)
            {
                ReplayConvergeOnly(convergeDir);
                return;
            }
            int dir = clamped > activeIdx ? -1 : 1;
            StartAxisSwitch(clamped, dir, 1.0f);
        }

        public void SwipeSwitchLevel(int delta)
        {
            if (enteringBattle || totalLevels <= 0) return;
            int baseIdx = ActiveTargetLevelIndex;
            int nextIdx = ((baseIdx + delta) % totalLevels + totalLevels) % totalLevels;
            StartAxisSwitch(nextIdx, delta > 0 ? -1 : 1, 1.0f);
        }

        public bool PlayReturnToCurrentLevel()
        {
            if (enteringBattle) return false;
            int targetIdx = Mathf.Clamp(currentProgress.CurrentLevelIndex, 0, totalLevels - 1);
            int activeIdx = ActiveTargetLevelIndex;
            if (activeIdx == targetIdx) return false;

            FireCtaSheen();
            PulseProgressGroove();
            RotationAudioService.Play(RotationSound.Gather, 0.68f, 1.08f);
            int dir = targetIdx > activeIdx ? -1 : 1;
            StartAxisSwitch(targetIdx, dir, ReturnHomeSpeedScale);
            return true;
        }

        public void PlayEnterBattleAnticipation(Action onCompleted) => BeginEnterBattleScatter(onCompleted);

        public void BeginEnterBattleScatter(Action onCompleted = null)
        {
            if (enteringBattle) return;
            returningFromBattle = false;
            RestoreUiScatterNodes();

            if (hasSwitchAnim)
            {
                viewedLevelIndex = switchNextIndex;
                hasSwitchAnim = false;
                BuildLevelStage(viewedLevelIndex, instant: true, spinDir: 1);
            }

            if (reducedMotion)
            {
                onCompleted?.Invoke();
                return;
            }

            CaptureUiScatterBaselines();
            SetUiScatterRaycasts(false);

            FireCtaSheen();
            RotationAudioService.Play(RotationSound.Phase, 0.74f, 1.04f);
            SpawnShockRing(0f, 0f, cellPx * 4.4f);
            SpawnBurstParticles(pivotSpringX, pivotSpringY, 8);

            enteringBattle = true;
            enterBattleCallbackFired = false;
            uiScatterExitDone = false;
            enterBattleElapsed = 0f;
            enterBattleDuration = EnterBattleScatterSeconds;
            enterBattleCompleted = onCompleted;
            enterBattleWaiter?.TrySetResult(true);
            enterBattleWaiter = new TaskCompletionSource<bool>();
            hasSeamlessBattleTarget = false;
            battleTargetFillAlpha = 0f;

            // Zero wobble: hold axis level toward nearest full turn, zero angular kick!
            enterBattleStartAngle = axisSpringAngle;
            axisSpringTarget = Mathf.Round(axisSpringAngle / (Mathf.PI * 2f)) * (Mathf.PI * 2f);
            axisSpringVel = 0f;
            SetInteractable(false);
            EvaluateAndApplyFrame(0f);
        }

        public Task WaitForEnterBattleScatterAsync(CancellationToken token)
        {
            if (IsEnterBattleScatterComplete || enterBattleWaiter == null) return Task.CompletedTask;
            if (!token.CanBeCanceled) return enterBattleWaiter.Task;
            return WaitWithCancellationAsync(enterBattleWaiter.Task, token);
        }

        private static async Task WaitWithCancellationAsync(Task waiterTask, CancellationToken token)
        {
            var cancelTcs = new TaskCompletionSource<bool>();
            using (token.Register(() => cancelTcs.TrySetCanceled(token)))
            {
                var finished = await Task.WhenAny(waiterTask, cancelTcs.Task);
                await finished;
            }
        }

        public void SetSeamlessBattleTarget(Vector3 battleAxisWorldPos, float battleCellWorldSize)
        {
            if (!enteringBattle || panelRect == null || cellPx <= 1f || battleCellWorldSize <= 0.001f) return;
            Vector3 localPos = panelRect.InverseTransformPoint(battleAxisWorldPos);
            float panelLossyScale = Mathf.Max(0.0001f, panelRect.lossyScale.x);
            float battleCellLocalPx = battleCellWorldSize / panelLossyScale;

            seamlessTargetScale = Mathf.Clamp(battleCellLocalPx / cellPx, 0.55f, 1.85f);
            seamlessTargetShiftX = localPos.x - targetPivotX;
            seamlessTargetShiftY = localPos.y - targetPivotY;
            hasSeamlessBattleTarget = true;
        }

        public void PlayReturnFromBattleEntrance()
        {
            CancelBattleAnticipationVisuals();
            // Zero wobble on symmetric return-to-main: shaft & outline stay dead-level!
            axisSpringAngle = 0f;
            axisSpringTarget = 0f;
            axisSpringVel = 0f;
            if (reducedMotion) return;

            CaptureUiScatterBaselines();
            returningFromBattle = true;
            returnUiElapsed = 0f;
            ApplyReturnUiFrame(0f);
        }

        public void CancelBattleAnticipationVisuals()
        {
            enteringBattle = false;
            enterBattleCallbackFired = false;
            uiScatterExitDone = false;
            enterBattleElapsed = 0f;
            enterBattleCompleted = null;
            var waiter = enterBattleWaiter;
            enterBattleWaiter = null;
            waiter?.TrySetResult(true);
            returningFromBattle = false;
            returnUiElapsed = 0f;
            hasSeamlessBattleTarget = false;
            battleTargetFillAlpha = 0f;

            dockScale = 1f; dockScaleVel = 0f;
            dockShiftX = 0f; dockShiftXVel = 0f;
            dockShiftY = 0f; dockShiftYVel = 0f;

            RestoreUiScatterNodes();
            SetUiScatterRaycasts(true);

            if (headerCanvasGroup != null) headerCanvasGroup.alpha = 1f;
            if (footerCanvasGroup != null) footerCanvasGroup.alpha = 1f;
            if (continueCanvasGroup != null) continueCanvasGroup.alpha = 1f;
            if (restartCanvasGroup != null) restartCanvasGroup.alpha = 1f;
            if (headerRoot != null) headerRoot.localScale = Vector3.one;
            if (footerRoot != null) footerRoot.localScale = Vector3.one;
            if (stagePivot != null) stagePivot.localScale = Vector3.one;
            ApplyResponsiveLayout(forceRebuildStage: false);
        }

        private void CacheUiScatterNodesOnce()
        {
            if (uiScatterNodesCached) return;
            uiScatterNodesCached = true;
            uiScatterCount = 0;

            RegisterUiScatterNode(headerRoot, headerCanvasGroup, new Vector2(0f, 134f), 1.04f, 0.014f);
            if (settingButton != null)
                RegisterUiScatterNode(settingButton.transform as RectTransform, EnsureCanvasGroup(settingButton.gameObject), new Vector2(168f, 122f), 0.88f, 0.000f);

            RegisterNamedUiScatterNode("HeadIcon", new Vector2(-168f, 122f), 0.88f, 0.000f);
            RegisterNamedUiScatterNode("HeadBg", new Vector2(-168f, 122f), 0.88f, 0.000f);
            RegisterNamedUiScatterNode("ProfileName", new Vector2(-168f, 122f), 0.88f, 0.000f);

            if (prevLevelButton != null)
                RegisterUiScatterNode(prevLevelButton.transform as RectTransform, EnsureCanvasGroup(prevLevelButton.gameObject), new Vector2(-156f, 0f), 0.84f, 0.008f);
            if (nextLevelButton != null)
                RegisterUiScatterNode(nextLevelButton.transform as RectTransform, EnsureCanvasGroup(nextLevelButton.gameObject), new Vector2(156f, 0f), 0.84f, 0.008f);
            if (counterText != null)
                RegisterUiScatterNode(counterText.rectTransform, EnsureCanvasGroup(counterText.gameObject), new Vector2(0f, -98f), 0.90f, 0.016f);
            if (grooveOuterRect != null)
                RegisterUiScatterNode(grooveOuterRect, EnsureCanvasGroup(grooveOuterRect.gameObject), new Vector2(0f, -98f), 0.90f, 0.016f);

            RegisterUiScatterNode(continueRect, continueCanvasGroup, new Vector2(0f, -196f), 0.92f, 0.024f);
            RegisterUiScatterNode(restartRect, restartCanvasGroup, new Vector2(0f, -244f), 0.88f, 0.036f);
        }

        private void CaptureUiScatterBaselines()
        {
            CacheUiScatterNodesOnce();
            RestoreUiScatterNodes();
            for (int i = 0; i < uiScatterCount; i++)
            {
                if (uiScatterNodes[i].Rect != null)
                    uiScatterNodes[i].BasePos = uiScatterNodes[i].Rect.anchoredPosition;
            }
            uiScatterBaselinesCaptured = true;
        }

        private void RegisterNamedUiScatterNode(string childName, Vector2 unitOffset, float targetScale, float delay)
        {
            if (panelRect == null) return;
            var child = panelRect.Find(childName) as RectTransform;
            if (child == null) return;
            RegisterUiScatterNode(child, EnsureCanvasGroup(child.gameObject), unitOffset, targetScale, delay);
        }

        private void RegisterUiScatterNode(RectTransform rect, CanvasGroup group, Vector2 unitOffset, float targetScale, float delay)
        {
            if (rect == null || uiScatterCount >= uiScatterNodes.Length) return;
            uiScatterNodes[uiScatterCount++] = new UiScatterNode
            {
                Rect = rect,
                Group = group,
                BasePos = rect.anchoredPosition,
                ScatterOffset = unitOffset,
                TargetScale = targetScale,
                Delay = delay
            };
        }

        private static CanvasGroup EnsureCanvasGroup(GameObject go)
        {
            if (go == null) return null;
            var cg = go.GetComponent<CanvasGroup>();
            return cg != null ? cg : go.AddComponent<CanvasGroup>();
        }

        private void SetUiScatterRaycasts(bool enabled)
        {
            if (footerCanvasGroup != null)
            {
                footerCanvasGroup.blocksRaycasts = enabled;
                footerCanvasGroup.interactable = enabled;
            }
            if (continueCanvasGroup != null)
            {
                continueCanvasGroup.blocksRaycasts = enabled;
                continueCanvasGroup.interactable = enabled;
            }
            if (restartCanvasGroup != null)
            {
                restartCanvasGroup.blocksRaycasts = enabled;
                restartCanvasGroup.interactable = enabled;
            }
        }

        private void RestoreUiScatterNodes()
        {
            if (!uiScatterBaselinesCaptured) return;
            for (int i = 0; i < uiScatterCount; i++)
            {
                var node = uiScatterNodes[i];
                if (node.Rect != null)
                {
                    node.Rect.anchoredPosition = node.BasePos;
                    node.Rect.localScale = Vector3.one;
                }
                if (node.Group != null)
                {
                    node.Group.alpha = 1f;
                }
            }
            uiScatterBaselinesCaptured = false;
        }

        private void ApplyUiScatterExitFrame(float elapsed)
        {
            if (uiScatterExitDone) return;
            // /game-ui-motion Asymmetric L1 Exit: 175ms EaseInFast spatial + 135ms Effects opacity (zero wobble!)
            const float spatialDur = 0.175f;
            const float opacityDur = 0.135f;
            float scaleRef = Mathf.Clamp(lastPanelSize.x / 1080f, 0.75f, 1.25f) * EnterBattleUiScatterAmplitude;
            bool anyRunning = false;
            for (int i = 0; i < uiScatterCount; i++)
            {
                var node = uiScatterNodes[i];
                if (node.Rect == null || !node.Rect.gameObject.activeInHierarchy) continue;
                float local = elapsed - node.Delay;
                if (local < spatialDur) anyRunning = true;
                float clampedLocal = local > 0f ? local : 0f;
                float spEase = EaseInFast(clampedLocal / spatialDur);
                float fxEase = EaseEffects(clampedLocal / opacityDur);

                float amp = scaleRef * spEase;
                node.Rect.anchoredPosition = new Vector2(
                    node.BasePos.x + node.ScatterOffset.x * amp,
                    node.BasePos.y + node.ScatterOffset.y * amp);
                float s = 1f + (node.TargetScale - 1f) * spEase;
                node.Rect.localScale = new Vector3(s, s, 1f);
                if (node.Group != null) node.Group.alpha = 1f - fxEase;
            }
            if (!anyRunning) uiScatterExitDone = true;
        }

        private void ApplyReturnUiFrame(float elapsed)
        {
            // /game-ui-motion Asymmetric L1 Enter: 235ms OutQuint spatial + 170ms Effects opacity (zero overshoot!)
            const float spatialDur = 0.235f;
            const float opacityDur = 0.170f;
            float scaleRef = Mathf.Clamp(lastPanelSize.x / 1080f, 0.75f, 1.25f) * EnterBattleUiScatterAmplitude * 0.42f;
            bool anyRunning = false;
            for (int i = 0; i < uiScatterCount; i++)
            {
                var node = uiScatterNodes[i];
                if (node.Rect == null || !node.Rect.gameObject.activeInHierarchy) continue;
                float local = elapsed - node.Delay * 0.6f;
                float spU = Mathf.Clamp01(local / spatialDur);
                float fxU = Mathf.Clamp01(local / opacityDur);
                if (spU < 1f || fxU < 1f) anyRunning = true;

                float spEase = EaseOutQuint(spU);
                float fxEase = EaseEffects(fxU);
                float rem = scaleRef * (1f - spEase);
                node.Rect.anchoredPosition = new Vector2(
                    node.BasePos.x + node.ScatterOffset.x * rem,
                    node.BasePos.y + node.ScatterOffset.y * rem);
                float s = node.TargetScale + (1f - node.TargetScale) * spEase;
                node.Rect.localScale = new Vector3(s, s, 1f);
                if (node.Group != null) node.Group.alpha = fxEase;
            }
            if (!anyRunning)
            {
                returningFromBattle = false;
                RestoreUiScatterNodes();
            }
        }

        private void StartAxisSwitch(int nextIdx, int spinDir, float speedScale)
        {
            if (enteringBattle) return;
            if (reducedMotion)
            {
                hasSwitchAnim = false;
                viewedLevelIndex = nextIdx;
                BuildLevelStage(viewedLevelIndex, instant: true, spinDir: spinDir);
                SyncSkyTheme(viewedLevelIndex, immediate: false);
                return;
            }

            // 100% interruptible C1 handover if already mid-turn
            if (hasSwitchAnim)
            {
                viewedLevelIndex = switchNextIndex;
                BuildLevelStage(viewedLevelIndex, instant: true, spinDir: switchDir);
                axisSpringAngle = -spinDir * 0.25f;
                axisSpringVel = spinDir * 7.2f;
            }

            if (speedScale >= 0.99f)
            {
                RotationAudioService.Play(RotationSound.Turn, 0.52f, spinDir > 0 ? 0.96f : 1.06f);
            }

            hasSwitchAnim = true;
            switchElapsed = 0f;
            switchDuration = Mathf.Max(0.08f, TurnOutSeconds * speedScale);
            switchDir = spinDir >= 0 ? 1 : -1;
            switchNextIndex = nextIdx;
            switchStartAngle = axisSpringAngle;
            SpawnShockRing(0f, 0f, cellPx * 2.6f);
            SyncSkyTheme(nextIdx, immediate: false);
            UpdateCounterAndGrooveTarget(nextIdx, popHeader: false);
        }

        private void ReplayConvergeOnly(int dir)
        {
            if (enteringBattle) return;
            hasSwitchAnim = false;
            int spin = dir >= 0 ? 1 : -1;
            axisSpringAngle = -spin * 0.36f;
            axisSpringTarget = 0f;
            axisSpringVel = spin * 7.8f;
            BuildLevelStage(viewedLevelIndex, instant: false, spinDir: spin);
            growElapsed = -0.08f;
            outlineElapsed = -0.02f;
            RotationAudioService.Play(RotationSound.Rotate, 0.62f, spin > 0 ? 1.05f : 0.95f);
        }

        private void ApplyResponsiveLayout(bool forceRebuildStage)
        {
            Vector2 panelSize = panelRect.rect.size;
            if (panelSize.x < 100f) panelSize.x = 1080f;
            if (panelSize.y < 200f) panelSize.y = 2280f;
            lastPanelSize = panelSize;

            float w = panelSize.x;
            float h = panelSize.y;
            bool isShort = (h / Mathf.Max(1f, w)) < 1.82f;

            // Layer 2: Frameless Top Numeric Header ("第 X 关")
            float headerY = isShort
                ? -Mathf.Clamp(h * 0.148f, 268f, 336f)
                : -Mathf.Clamp(h * 0.158f, 320f, 392f);
            if (headerRoot != null)
            {
                headerRoot.anchoredPosition = new Vector2(0f, headerY);
            }

            // Layer 3: Frameless < XX / 40 > Counter + Progress Groove (~24% from bottom)
            float footerFromBottom = h * (isShort ? 0.232f : 0.244f);
            float footerCenterY = -h * 0.5f + footerFromBottom;
            if (footerRoot != null)
            {
                footerRoot.anchoredPosition = new Vector2(0f, footerCenterY);
            }

            // Layer 4: Primary CTA (continueButton) on top + Subordinate Restart CTA (restartButton) below
            float ctaWidth = Mathf.Clamp(w * 0.78f, 680f, 860f);
            float ctaHeight = isShort ? 130f : 140f;
            if (continueRect != null)
            {
                continueRect.anchorMin = continueRect.anchorMax = new Vector2(0.5f, 0f);
                continueRect.pivot = new Vector2(0.5f, 0.5f);
                continueRect.sizeDelta = new Vector2(ctaWidth, ctaHeight);
                float ctaY = restartVisible
                    ? Mathf.Clamp(footerFromBottom * 0.54f, isShort ? 248f : 276f, 330f)
                    : Mathf.Clamp(footerFromBottom * 0.44f, isShort ? 196f : 224f, 270f);
                continueRect.anchoredPosition = new Vector2(0f, ctaY);
            }

            if (restartRect != null)
            {
                restartRect.anchorMin = restartRect.anchorMax = new Vector2(0.5f, 0f);
                restartRect.pivot = new Vector2(0.5f, 0.5f);
                restartRect.sizeDelta = new Vector2(390f, isShort ? 84f : 92f);
                float restartY = continueRect != null
                    ? Mathf.Max(78f, continueRect.anchoredPosition.y - ctaHeight * 0.5f - (isShort ? 66f : 76f))
                    : 118f;
                restartRect.anchoredPosition = new Vector2(0f, restartY);
            }

            // Recompute stage cellPx & targetPivot from current panel bounds
            RecomputeStageMetrics(w, h, isShort, snapPivot: !forceRebuildStage && animTime < 0.02f);
            if (forceRebuildStage)
            {
                UpdateOutlineTransforms(1f, 1f, 0f);
            }
        }

        private void RecomputeStageMetrics(float w, float h, bool isShort, bool snapPivot)
        {
            float headerBottomY = (h * 0.5f + (headerRoot != null ? headerRoot.anchoredPosition.y : -350f)) - 58f;
            float footerTopY = (footerRoot != null ? footerRoot.anchoredPosition.y : (-h * 0.256f)) + 58f;
            float availH = Mathf.Max(380f, headerBottomY - footerTopY - (isShort ? 116f : 148f));
            float availW = Mathf.Min(w * 0.80f, isShort ? 830f : 900f);

            float maxRotSpan = Mathf.Max(5f, Mathf.Max(stageSpanX, stageSpanY));
            float fitW = availW / Mathf.Max(5f, stageSpanX);
            float fitH = availH / Mathf.Max(5f, stageSpanY);
            float fitRotSafe = (w * 0.85f) / maxRotSpan;
            cellPx = Mathf.Clamp(Mathf.Floor(Mathf.Min(Mathf.Min(fitW, fitH), fitRotSafe)), 48f, isShort ? 104f : 114f);

            float centerScreenY = (headerBottomY + footerTopY) * 0.5f;
            targetPivotX = (stageAxisX - stageMidX) * cellPx;
            targetPivotY = centerScreenY + (stageAxisY - stageMidY) * cellPx;

            if (snapPivot)
            {
                pivotSpringX = targetPivotX;
                pivotSpringVx = 0f;
                pivotSpringY = targetPivotY;
                pivotSpringVy = 0f;
            }
        }

        private void BuildLevelStage(int index, bool instant, int spinDir)
        {
            index = Mathf.Clamp(index, 0, Math.Max(0, totalLevels - 1));
            viewedLevelIndex = index;
            convergeDir = spinDir >= 0 ? 1 : -1;
            visualState = currentProgress.GetVisualState(index, totalLevels);
            useNotch = false;

            ResolveLevelGeometry(index, out var contourCells, out var axisCells, out var palette);

            axisSetScratch.Clear();
            for (int i = 0; i < axisCells.Length; i++) axisSetScratch.Add(axisCells[i]);

            contourSetScratch.Clear();
            for (int i = 0; i < contourCells.Length; i++)
            {
                if (!axisSetScratch.Contains(contourCells[i]))
                    contourSetScratch.Add(contourCells[i]);
            }

            // Resolve 3-cell Notch cluster on Current challenge level
            notchSetScratch.Clear();
            currentNotchCount = 0;
            if (useNotch)
            {
                bool paletteNotchValid = palette != null && palette.Notch.Length > 0;
                if (paletteNotchValid)
                {
                    for (int i = 0; i < palette.Notch.Length; i++)
                    {
                        if (!contourSetScratch.Contains(palette.Notch[i]))
                        {
                            paletteNotchValid = false;
                            break;
                        }
                    }
                }

                if (paletteNotchValid)
                {
                    int nCount = Mathf.Min(3, palette.Notch.Length);
                    for (int i = 0; i < nCount; i++)
                    {
                        currentNotchCells[i] = palette.Notch[i];
                        notchSetScratch.Add(palette.Notch[i]);
                    }
                    currentNotchCount = nCount;
                }
                else
                {
                    SelectFallbackNotchCluster(contourCells);
                }
            }

            // Compute bounds & true shaft centroid (axisX, axisY)
            int minX = 0, maxX = 0, minY = 0, maxY = 0;
            int minDiag = 0, maxDiag = 0;
            bool hasBounds = false;
            void ExpandBounds(int gx, int gy)
            {
                int d = gx + gy;
                if (!hasBounds) { minX = maxX = gx; minY = maxY = gy; minDiag = maxDiag = d; hasBounds = true; return; }
                if (gx < minX) minX = gx;
                if (gx > maxX) maxX = gx;
                if (gy < minY) minY = gy;
                if (gy > maxY) maxY = gy;
                if (d < minDiag) minDiag = d;
                if (d > maxDiag) maxDiag = d;
            }

            float sumAxisX = 0f, sumAxisY = 0f;
            int effectiveAxisLen = axisCells.Length > 0 ? axisCells.Length : 1;
            for (int i = 0; i < axisCells.Length; i++)
            {
                sumAxisX += axisCells[i].x;
                sumAxisY += axisCells[i].y;
                ExpandBounds(axisCells[i].x, axisCells[i].y);
            }
            stageAxisX = axisCells.Length > 0 ? sumAxisX / effectiveAxisLen : 0f;
            stageAxisY = axisCells.Length > 0 ? sumAxisY / effectiveAxisLen : 0f;

            for (int i = 0; i < contourCells.Length; i++)
                ExpandBounds(contourCells[i].x, contourCells[i].y);

            stageMidX = (minX + maxX) * 0.5f;
            stageMidY = (minY + maxY) * 0.5f;
            stageSpanX = Mathf.Max(5f, maxX - minX + 1);
            stageSpanY = Mathf.Max(5f, maxY - minY + 1);
            stageMinDiag = minDiag;
            stageMaxDiag = maxDiag;

            Vector2 pSize = panelRect.rect.size;
            if (pSize.x < 100f) pSize.x = 1080f;
            if (pSize.y < 200f) pSize.y = 2280f;
            RecomputeStageMetrics(pSize.x, pSize.y, (pSize.y / Mathf.Max(1f, pSize.x)) < 1.82f, snapPivot: instant);

            // Populate StageTiles (non-axis first, then axis)
            tileCount = 0;
            nonAxisCount = 0;
            occupiedScratch.Clear();

            for (int i = 0; i < contourCells.Length && tileCount < MaxBeadPool; i++)
            {
                var c = contourCells[i];
                if (axisSetScratch.Contains(c)) continue;
                occupiedScratch.Add(c);

                bool isNotch = useNotch && notchSetScratch.Contains(c);
                int colorIdx;
                if (visualState == RotationMainLevelState.Current)
                {
                    colorIdx = palette != null ? palette.ResolveColorIndex(c) : 5;
                }
                else if (visualState == RotationMainLevelState.Locked)
                {
                    colorIdx = -2; // smoked dark navy-indigo silhouette
                }
                else
                {
                    colorIdx = palette != null ? palette.ResolveColorIndex(c) : 5;
                }

                float dx = c.x - stageAxisX;
                float dy = c.y - stageAxisY;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float radialAng = Mathf.Atan2(-dy, dx);
                float sweepPhase = convergeDir >= 0
                    ? ((radialAng + Mathf.PI) / (Mathf.PI * 2f))
                    : ((Mathf.PI - radialAng) / (Mathf.PI * 2f));
                int ringTier = Mathf.FloorToInt(dist * 1.35f);

                float invDist = dist > 0.001f ? (1f / dist) : 0f;
                float scCos = dist > 0.001f ? (dx * invDist) : 0f;
                float scSin = dist > 0.001f ? (dy * invDist) : 1f;
                tiles[tileCount++] = new StageTile
                {
                    X = c.x,
                    Y = c.y,
                    ColorIndex = colorIdx,
                    IsAxis = false,
                    IsNotch = isNotch,
                    Dist = dist,
                    RadialAng = radialAng,
                    FlyDur = SublinearConvergeDuration(dist),
                    SortKey = ringTier * 1.15f + sweepPhase,
                    OrderIndex = 0,
                    ScatterCos = scCos,
                    ScatterSin = scSin,
                    ScatterDeg = Mathf.Atan2(scSin, scCos) * Mathf.Rad2Deg,
                    ScatterDurFactor = 0.76f + 0.24f * Mathf.Pow(Mathf.Max(0.25f, dist), 0.32f),
                    ScatterOutCells = (4.6f + 0.52f * dist) * EnterBattleScatterMultiplier,
                    DockedPlayed = instant || reducedMotion
                };
                nonAxisCount++;
            }

            // In-place insertion sort on non-axis tiles [0 .. nonAxisCount - 1] (zero GC!)
            for (int i = 1; i < nonAxisCount; i++)
            {
                var key = tiles[i];
                int j = i - 1;
                while (j >= 0 && tiles[j].SortKey > key.SortKey)
                {
                    tiles[j + 1] = tiles[j];
                    j--;
                }
                tiles[j + 1] = key;
            }
            for (int i = 0; i < nonAxisCount; i++)
            {
                tiles[i].OrderIndex = i;
                tiles[i].ScatterOrder = nonAxisCount - 1 - i;
            }

            int axisLimit = Mathf.Min(axisCells.Length, MaxAxisPool);
            for (int i = 0; i < axisLimit && tileCount < MaxStageTiles; i++)
            {
                var a = axisCells[i];
                occupiedScratch.Add(a);
                tiles[tileCount++] = new StageTile
                {
                    X = a.x,
                    Y = a.y,
                    ColorIndex = visualState == RotationMainLevelState.Locked ? -4 : -3,
                    IsAxis = true,
                    IsNotch = false,
                    Dist = 0f,
                    RadialAng = 0f,
                    FlyDur = 0.18f,
                    SortKey = -10f,
                    OrderIndex = 0,
                    DockedPlayed = true
                };
            }
            if (axisLimit == 0 && tileCount < MaxStageTiles)
            {
                var origin = new RotationCell(0, 0);
                occupiedScratch.Add(origin);
                tiles[tileCount++] = new StageTile
                {
                    X = 0,
                    Y = 0,
                    ColorIndex = visualState == RotationMainLevelState.Locked ? -4 : -3,
                    IsAxis = true,
                    DockedPlayed = true
                };
            }

            // Build dashed exterior contour runs from (cells U axis)
            BuildContourRuns();

            notchSnapped = false;
            notchElapsed = 0f;
            notchHitstop = 0f;
            notchAutoResetTimer = 0f;
            notchSpawnBeadsDelay = -1f;

            if (instant || reducedMotion)
            {
                growElapsed = 10f;
                outlineElapsed = 10f;
                shimmerElapsed = 0.2f;
                axisSpringAngle = 0f;
                axisSpringTarget = 0f;
                axisSpringVel = 0f;
            }
            else
            {
                growElapsed = -0.05f;
                outlineElapsed = -0.02f;
                shimmerElapsed = -0.55f;
                SpawnShockRing(0f, 0f, cellPx * (visualState == RotationMainLevelState.Locked ? 1.8f : 2.5f));
            }

            UpdateHudLabels(index, popHeader: !instant && !reducedMotion);
            EvaluateAndApplyFrame(0f);
        }

        private void BuildContourRuns()
        {
            outlineCacheValid = false;
            if (occupiedScratch.Count == 0)
            {
                contourRuns = Array.Empty<RotationOutlineRun>();
                return;
            }

            try
            {
                contourRuns = RotationOutlineGeometry.BuildRuns(occupiedScratch);
            }
            catch
            {
                contourRuns = Array.Empty<RotationOutlineRun>();
            }

            int count = Mathf.Min(contourRuns.Length, MaxOutlinePool);
            for (int i = 0; i < count; i++)
            {
                var run = contourRuns[i];
                float midX = (run.Start.x + run.End.x) * 0.25f;
                float midY = (run.Start.y + run.End.y) * 0.25f;
                bool touchesNotch = false;
                if (useNotch)
                {
                    for (int n = 0; n < currentNotchCount; n++)
                    {
                        float dx = midX - currentNotchCells[n].x;
                        float dy = midY - currentNotchCells[n].y;
                        if (dx * dx + dy * dy <= 2.6f)
                        {
                            touchesNotch = true;
                            break;
                        }
                    }
                }
                contourRunIsNotch[i] = touchesNotch;
            }
        }

        private void SelectFallbackNotchCluster(RotationCell[] contourCells)
        {
            // Deterministic upper-right 3-cell connected cluster if authoritative contour differs from preset
            RotationCell seed = default;
            int bestScore = int.MinValue;
            bool found = false;
            for (int i = 0; i < contourCells.Length; i++)
            {
                var c = contourCells[i];
                if (!contourSetScratch.Contains(c)) continue;
                int score = c.x * 16 + c.y * 17;
                if (!found || score > bestScore)
                {
                    bestScore = score;
                    seed = c;
                    found = true;
                }
            }
            if (!found) return;

            currentNotchCells[0] = seed;
            notchSetScratch.Add(seed);
            currentNotchCount = 1;

            for (int pass = 0; pass < 2 && currentNotchCount < 3; pass++)
            {
                RotationCell bestNext = default;
                int nextScore = int.MinValue;
                bool foundNext = false;
                for (int i = 0; i < contourCells.Length; i++)
                {
                    var c = contourCells[i];
                    if (!contourSetScratch.Contains(c) || notchSetScratch.Contains(c)) continue;
                    bool adjacent = false;
                    for (int k = 0; k < currentNotchCount; k++)
                    {
                        int manhattan = Mathf.Abs(c.x - currentNotchCells[k].x) + Mathf.Abs(c.y - currentNotchCells[k].y);
                        if (manhattan == 1) { adjacent = true; break; }
                    }
                    if (!adjacent) continue;
                    int score = c.x * 16 + c.y * 17;
                    if (!foundNext || score > nextScore)
                    {
                        nextScore = score;
                        bestNext = c;
                        foundNext = true;
                    }
                }
                if (foundNext)
                {
                    currentNotchCells[currentNotchCount++] = bestNext;
                    notchSetScratch.Add(bestNext);
                }
            }
        }

        private void ResolveLevelGeometry(
            int index,
            out RotationCell[] contourCells,
            out RotationCell[] axisCells,
            out PaletteEntry palette)
        {
            palette = sharedPalettes.Get(index, levelDocument?.levels != null && index < levelDocument.levels.Length ? levelDocument.levels[index]?.id : null);

            if (levelDocument?.levels != null && index >= 0 && index < levelDocument.levels.Length && levelDocument.levels[index] != null)
            {
                var lv = levelDocument.levels[index];
                var phases = lv.phases;
                var lastPhase = phases != null && phases.Length > 0 ? phases[phases.Length - 1] : null;
                contourCells = lastPhase?.cells != null && lastPhase.cells.Length > 0
                    ? lastPhase.cells
                    : (palette != null ? palette.FallbackCells : Array.Empty<RotationCell>());
                axisCells = lv.AxisCells(0) ?? Array.Empty<RotationCell>();
                return;
            }

            contourCells = palette != null ? palette.FallbackCells : Array.Empty<RotationCell>();
            axisCells = palette != null ? palette.Axis : new[] { new RotationCell(0, 0) };
        }

        private void SyncSkyTheme(int index, bool immediate)
        {
            int theme = 0;
            string customTop = string.Empty;
            string customBottom = string.Empty;

            if (levelDocument?.levels != null && index >= 0 && index < levelDocument.levels.Length && levelDocument.levels[index] != null)
            {
                var lv = levelDocument.levels[index];
                theme = Mathf.Clamp(lv.skyTheme, 0, 3);
                if (lv.HasCustomSkyColors)
                {
                    customTop = lv.skyTopColor ?? string.Empty;
                    customBottom = lv.skyBottomColor ?? string.Empty;
                }
            }
            else
            {
                var pal = sharedPalettes.Get(index, null);
                if (pal != null) theme = Mathf.Clamp(pal.Sky, 0, 3);
            }

            Color targetTop, targetBot;
            if (!string.IsNullOrEmpty(customTop) && !string.IsNullOrEmpty(customBottom)
                && ColorUtility.TryParseHtmlString(customTop, out targetTop)
                && ColorUtility.TryParseHtmlString(customBottom, out targetBot))
            {
                targetTop.a = 1f;
                targetBot.a = 1f;
            }
            else
            {
                RotationSoundReactiveGraphic.GetSkyThemeColors(theme, out targetTop, out targetBot);
            }

            if (skyBlendGraphic != null)
            {
                skyBlendGraphic.TransitionTo(targetTop, targetBot, immediate || reducedMotion);
            }

            if (bgSkyGraphic != null)
            {
                bgSkyGraphic.SetSkyTheme(theme, customTop, customBottom);
            }
        }

        private void UpdateHudLabels(int index, bool popHeader)
        {
            EnsureLabelCaches(totalLevels);
            int safe = Mathf.Clamp(index, 0, totalLevels - 1);
            if (levelBadgeText != null)
                levelBadgeText.text = cachedHeaderLabels[safe];
            UpdateCounterAndGrooveTarget(safe, popHeader);
        }

        private void UpdateCounterAndGrooveTarget(int index, bool popHeader)
        {
            EnsureLabelCaches(totalLevels);
            int safe = Mathf.Clamp(index, 0, totalLevels - 1);
            if (counterText != null)
                counterText.text = cachedCounterLabels[safe];
            targetGrooveFill = Mathf.Clamp01((safe + 1f) / Mathf.Max(1, totalLevels));
            if (animTime < 0.02f || reducedMotion)
                displayedGrooveFill = targetGrooveFill;
            if (popHeader)
                numeralPopElapsed = 0f;
        }

        private void FireCtaSheen()
        {
            if (reducedMotion || ctaSheenImage == null) return;
            ctaSheenElapsed = 0f;
            ctaSheenImage.gameObject.SetActive(true);
        }

        private void PulseProgressGroove()
        {
            groovePulseElapsed = 0f;
        }

        private void SpawnArcadeCallout()
        {
            if (reducedMotion || calloutText == null) return;
            calloutElapsed = 0f;
            calloutText.gameObject.SetActive(true);
        }

        private void RefreshPooledSprites()
        {
            outlineCacheValid = false;
            if (tileCount > 0)
            {
                EvaluateAndApplyFrame(0f);
            }
        }

        public void Tick(float unscaledDeltaTime)
        {
            if (disposed) return;
            float rawDt = Mathf.Clamp(unscaledDeltaTime, 0f, 0.05f);

            // Detect safe-area or screen resize dynamically without layout groups
            Vector2 currentPanelSize = panelRect.rect.size;
            if (currentPanelSize.x >= 100f && currentPanelSize.y >= 200f
                && (Mathf.Abs(currentPanelSize.x - lastPanelSize.x) > 1f || Mathf.Abs(currentPanelSize.y - lastPanelSize.y) > 1f))
            {
                ApplyResponsiveLayout(forceRebuildStage: true);
            }

            if (skyBlendGraphic != null)
            {
                skyBlendGraphic.Tick(rawDt);
            }

            EvaluateAndApplyFrame(rawDt);
        }

        private void EvaluateAndApplyFrame(float rawDt)
        {
            float dt = rawDt;
            if (notchSnapped && notchHitstop > 0f)
            {
                notchHitstop = Mathf.Max(0f, notchHitstop - rawDt);
                notchElapsed += rawDt;
                dt = rawDt * 0.08f;
            }
            else if (notchSnapped)
            {
                notchElapsed += rawDt;
                notchAutoResetTimer -= rawDt;
                if (notchAutoResetTimer <= 0f)
                {
                    notchSnapped = false;
                    notchElapsed = 0f;
                }
            }

            if (notchSpawnBeadsDelay >= 0f)
            {
                notchSpawnBeadsDelay -= rawDt;
                if (notchSpawnBeadsDelay <= 0f)
                {
                    notchSpawnBeadsDelay = -1f;
                    if (notchSnapped) SpawnNotchConvergenceBeads();
                }
            }

            animTime += dt;
            float omega = (2f * Mathf.PI) / SpringResponse;

            if (!reducedMotion)
            {
                shimmerElapsed += dt;
                if (shimmerElapsed > 3.0f) shimmerElapsed = 0f;
            }
            else
            {
                shimmerElapsed = 99f;
            }

            // Critically damped centroid tracking spring (omega = 18)
            StepSpringCritical(ref pivotSpringX, ref pivotSpringVx, targetPivotX, dt, 18f);
            StepSpringCritical(ref pivotSpringY, ref pivotSpringVy, targetPivotY, dt, 18f);

            // Axis turn-out vs underdamped detent spring
            float retractP = 0f;
            float axisSpinGlow = 0f;
            if (hasSwitchAnim)
            {
                switchElapsed += dt;
                float p = Mathf.Clamp01(switchElapsed / switchDuration);
                const float antFrac = 0.13f;
                if (p < antFrac)
                {
                    float k = EaseOutQuint(p / antFrac);
                    axisSpringAngle = switchStartAngle - switchDir * 0.068f * k;
                    retractP = k * 0.12f;
                    axisSpinGlow = k * 0.45f;
                }
                else
                {
                    float k = (p - antFrac) / (1f - antFrac);
                    float turnEase = EaseOutExpo(k);
                    retractP = Mathf.Min(1f, 0.12f + k * 1.15f);
                    axisSpringAngle = switchStartAngle - switchDir * 0.068f * (1f - k) + switchDir * (Mathf.PI * 0.5f) * turnEase;
                    axisSpinGlow = Mathf.Sin(k * Mathf.PI);
                }
                axisSpringTarget = axisSpringAngle;
                axisSpringVel = switchDir * 9.5f;

                if (p >= 1f)
                {
                    int dir = switchDir;
                    int next = switchNextIndex;
                    hasSwitchAnim = false;
                    BuildLevelStage(next, instant: false, spinDir: dir);
                    axisSpringAngle = -dir * 0.56f;
                    axisSpringTarget = 0f;
                    axisSpringVel = dir * 10.6f;
                    growElapsed = -0.115f;
                    outlineElapsed = -0.05f;
                    RotationAudioService.Play(RotationSound.Rotate, 0.62f, dir > 0 ? 1.06f : 0.94f);
                    RotationHapticsService.PlayAxisStarted(false);
                    retractP = 0f;
                }
            }
            else
            {
                growElapsed += dt;
                outlineElapsed += dt;
                float effOmega = visualState == RotationMainLevelState.Locked ? omega * 1.25f : omega;
                float effZeta = visualState == RotationMainLevelState.Locked ? Mathf.Min(0.96f, SpringZeta + 0.10f) : SpringZeta;
                StepSpringUnderdamped(ref axisSpringAngle, ref axisSpringVel, axisSpringTarget, dt, effOmega, effZeta);
                axisSpinGlow = Mathf.Clamp01(Mathf.Abs(axisSpringVel) * 0.12f);
            }

            // Plan 1 (/game-ui-motion): Critically Damped C1 Stage Dock (zeta=1.0, Tr=0.27s — ZERO wobble!)
            bool isShortPanel = lastPanelSize.x > 1f && (lastPanelSize.y / lastPanelSize.x) < 1.82f;
            float fallbackScale = isShortPanel ? 1.05f : EnterBattleZoomScale;
            float fallbackShiftY = isShortPanel ? -56f : -88f;
            float targetDockScale = enteringBattle ? (hasSeamlessBattleTarget ? seamlessTargetScale : fallbackScale) : 1f;
            float targetDockShiftX = enteringBattle ? (hasSeamlessBattleTarget ? seamlessTargetShiftX : 0f) : 0f;
            float targetDockShiftY = enteringBattle ? (hasSeamlessBattleTarget ? seamlessTargetShiftY : fallbackShiftY) : 0f;

            if (reducedMotion)
            {
                dockScale = targetDockScale; dockScaleVel = 0f;
                dockShiftX = targetDockShiftX; dockShiftXVel = 0f;
                dockShiftY = targetDockShiftY; dockShiftYVel = 0f;
            }
            else
            {
                const float dockOmega = (2f * Mathf.PI) / 0.27f;
                StepSpringCritical(ref dockScale, ref dockScaleVel, targetDockScale, rawDt, dockOmega, 0.0004f, 0.002f);
                StepSpringCritical(ref dockShiftX, ref dockShiftXVel, targetDockShiftX, rawDt, dockOmega, 0.05f, 0.2f);
                StepSpringCritical(ref dockShiftY, ref dockShiftYVel, targetDockShiftY, rawDt, dockOmega, 0.05f, 0.2f);
            }

            if (enteringBattle)
            {
                enterBattleElapsed += rawDt;
                float dockP = Mathf.Clamp01(enterBattleElapsed / Mathf.Max(0.16f, enterBattleDuration * 0.92f));
                float dockEase = EaseOutQuint(dockP);

                // Strictly level axis settle (zero tilt, zero rocking!)
                axisSpringAngle = Mathf.Lerp(enterBattleStartAngle, axisSpringTarget, dockEase);
                axisSpringVel = 0f;
                axisSpinGlow = Mathf.Max(axisSpinGlow, Mathf.Max(0f, 1f - enterBattleElapsed / 0.16f) * 0.72f);

                // Subtle translucent battle dark-tint target fill fades in as beads scatter clear
                battleTargetFillAlpha = SmoothStep(enterBattleDuration * 0.28f, enterBattleDuration * 0.78f, enterBattleElapsed);

                ApplyUiScatterExitFrame(enterBattleElapsed);

                if (enterBattleElapsed >= enterBattleDuration && !enterBattleCallbackFired)
                {
                    enterBattleCallbackFired = true;
                    var waiter = enterBattleWaiter;
                    enterBattleWaiter = null;
                    waiter?.TrySetResult(true);
                    var callback = enterBattleCompleted;
                    enterBattleCompleted = null;
                    callback?.Invoke();
                }
            }
            else
            {
                battleTargetFillAlpha = 0f;
                if (returningFromBattle)
                {
                    returnUiElapsed += rawDt;
                    ApplyReturnUiFrame(returnUiElapsed);
                }
            }

            // Idle wave envelope (smoothly fades in once tiles settle; stage & dashed contour remain steady!)
            bool canIdleWave = !reducedMotion && !hasSwitchAnim && !enteringBattle;
            float idleWeight = canIdleWave ? Mathf.Clamp01((growElapsed - 0.12f) / 0.55f) : 0f;
            idleWeight = idleWeight * idleWeight * (3f - 2f * idleWeight);

            // Apply StagePivot transform (note: +axisSpringAngle is clockwise, so Z Euler is -deg)
            stagePivot.anchoredPosition = new Vector2(pivotSpringX + dockShiftX, pivotSpringY + dockShiftY);
            stagePivot.localScale = new Vector3(dockScale, dockScale, 1f);
            stagePivot.localRotation = Quaternion.Euler(0f, 0f, -axisSpringAngle * Mathf.Rad2Deg);

            // Tick ripples & shock rings
            for (int i = 0; i < MaxRipples; i++)
            {
                if (!ripples[i].Active) continue;
                ripples[i].Elapsed += rawDt;
                if (ripples[i].Elapsed >= 0.72f) ripples[i].Active = false;
            }
            for (int i = 0; i < MaxShockRings; i++)
            {
                if (!shockRings[i].Active) continue;
                shockRings[i].Elapsed += rawDt;
                if (shockRings[i].Elapsed >= 0.52f) shockRings[i].Active = false;
            }

            EvaluateNotchMotion(out float notchOffset, out float notchScaleX, out float notchScaleY, out float notchTremorX, out float notchTremorY);
            float notchGlowBoost = (!notchSnapped && !hasSwitchAnim && useNotch && notchOffset < 0.62f)
                ? (0.62f - notchOffset) / 0.22f
                : 0f;

            // Update dashed white contour runs
            float stateOutlineMul = visualState == RotationMainLevelState.Locked
                ? 0.46f
                : (visualState == RotationMainLevelState.Current ? 0.96f : 0.84f);
            float outlineAlpha = (hasSwitchAnim ? Mathf.Max(0f, 1f - retractP * 1.55f) : 1f) * stateOutlineMul;
            float revealFrac = reducedMotion ? 1f : Mathf.Clamp01(outlineElapsed / 0.58f);
            UpdateOutlineTransforms(outlineAlpha, revealFrac, notchGlowBoost);

            // Evaluate & apply all bead & shaft tiles
            UpdateTileTransforms(retractP, axisSpinGlow, notchOffset, notchScaleX, notchScaleY, notchTremorX, notchTremorY, idleWeight);

            // Refresh batched Underlay & Overlay meshes
            underlayGraphic.SetFrameState(cellPx, visualState, axisSpinGlow);
            overlayGraphic.SetFrameState(cellPx, visualState);

            // Update Header numeral pop, Progress Groove fill, CTA sheen, Arcade Callout, and Screen Micro-Particles
            UpdateHudAnimations(rawDt);
            UpdateScreenParticles(rawDt);
        }

        private void UpdateOutlineTransforms(float outlineAlpha, float revealFrac, float notchGlowBoost)
        {
            if (outlineCacheValid
                && Mathf.Abs(outlineAlpha - lastOutlineAlpha) < 0.002f
                && Mathf.Abs(revealFrac - lastOutlineReveal) < 0.002f
                && Mathf.Abs(notchGlowBoost - lastOutlineNotchBoost) < 0.002f
                && Mathf.Abs(cellPx - lastOutlineCellPx) < 0.05f)
            {
                return;
            }
            outlineCacheValid = true;
            lastOutlineAlpha = outlineAlpha;
            lastOutlineReveal = revealFrac;
            lastOutlineNotchBoost = notchGlowBoost;
            lastOutlineCellPx = cellPx;

            int count = Mathf.Min(contourRuns.Length, MaxOutlinePool);
            if (outlineAlpha <= 0.01f || revealFrac <= 0.001f || count == 0)
            {
                for (int i = 0; i < MaxOutlinePool; i++)
                    if (outlinePool[i].gameObject.activeSelf) outlinePool[i].gameObject.SetActive(false);
                return;
            }

            float totalLen = 0f;
            for (int i = 0; i < count; i++) totalLen += contourRuns[i].Length;
            float revealedLen = totalLen * revealFrac;
            float thickness = Mathf.Clamp(cellPx * 0.088f, 5.5f, 8.8f);
            Sprite lineSpr = outlineSprite != null ? outlineSprite : proceduralSolidSprite;
            float nativePeriod = outlineSprite != null
                ? outlineSprite.rect.width * thickness / Mathf.Max(1f, outlineSprite.rect.height)
                : cellPx * 0.5f;
            float pitch = RotationOutlineGeometry.Pitch(cellPx, Mathf.Max(4f, nativePeriod));
            float phase = outlineSprite != null
                ? Mathf.Clamp(25f / (2f * Mathf.Max(26f, outlineSprite.rect.width)), 0f, 0.95f)
                : 0.25f;

            float accum = 0f;
            int used = 0;
            for (int i = 0; i < count; i++)
            {
                var run = contourRuns[i];
                float runLenCells = run.Length;
                float localFrac = Mathf.Clamp01((revealedLen - accum) / Mathf.Max(0.001f, runLenCells));
                accum += runLenCells;
                if (localFrac <= 0.001f) continue;

                var img = outlinePool[used++];
                if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
                img.sprite = lineSpr;
                img.type = outlineSprite != null ? Image.Type.Tiled : Image.Type.Simple;
                img.preserveAspect = false;
                img.fillCenter = true;

                bool notchBoost = contourRunIsNotch[i] && notchGlowBoost > 0.01f;
                float segThick = notchBoost ? thickness + notchGlowBoost * 2.2f : thickness;
                Color segCol = notchBoost
                    ? new Color(1f, 0.98f, 0.88f, Mathf.Min(1f, outlineAlpha + notchGlowBoost * 0.14f))
                    : new Color(1f, 1f, 1f, outlineAlpha);
                img.color = segCol;

                float midGridX = (run.Start.x + run.End.x) * 0.25f;
                float midGridY = (run.Start.y + run.End.y) * 0.25f;
                float lengthPx = runLenCells * cellPx;
                float angleDeg = Mathf.Atan2(run.End.y - run.Start.y, run.End.x - run.Start.x) * Mathf.Rad2Deg;

                var r = img.rectTransform;
                r.anchoredPosition = new Vector2((midGridX - stageAxisX) * cellPx, (midGridY - stageAxisY) * cellPx);
                r.sizeDelta = new Vector2(lengthPx, segThick);
                r.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
                r.localScale = Vector3.one;

                if (outlineSprite != null)
                {
                    img.pixelsPerUnitMultiplier = outlineSprite.rect.height / Mathf.Max(0.01f, segThick * img.pixelsPerUnit);
                    img.SetStroke(lengthPx, segThick, pitch, phase, run.StartTurn, run.EndTurn);
                    img.SetReveal(0f, localFrac);
                }
            }

            for (int i = used; i < MaxOutlinePool; i++)
            {
                if (outlinePool[i].gameObject.activeSelf) outlinePool[i].gameObject.SetActive(false);
            }
        }

        private void UpdateTileTransforms(
            float retractP,
            float axisSpinGlow,
            float notchOffset,
            float notchScaleX,
            float notchScaleY,
            float notchTremorX,
            float notchTremorY,
            float idleWeight)
        {
            float gap = Mathf.Max(3.2f, cellPx * 0.055f);
            float beadSize = Mathf.Max(8f, cellPx - gap);
            float effStaggerSec = Mathf.Min(BaseStaggerSeconds, MaxTotalStaggerSeconds / Mathf.Max(1, nonAxisCount));
            float orbEnergy = visualState == RotationMainLevelState.Locked ? 0.72f : 1.0f;
            const float waveDuration = 1.65f;
            const float waveHalfWidth = 2.35f;
            bool waveActive = idleWeight > 0.001f && shimmerElapsed >= 0f && shimmerElapsed < waveDuration;
            float waveSpan = (stageMaxDiag - stageMinDiag) + waveHalfWidth * 3.1f;
            float wavePos = (stageMinDiag - waveHalfWidth * 1.35f) + Mathf.Clamp01(shimmerElapsed / waveDuration) * waveSpan;

            int beadUsed = 0;
            int axisUsed = 0;
            int notchUsed = 0;

            for (int i = 0; i < tileCount; i++)
            {
                ref StageTile tile = ref tiles[i];
                tile.Visible = false;

                float tx = (tile.X - stageAxisX) * cellPx;
                float ty = (tile.Y - stageAxisY) * cellPx;
                bool isFloatingNotch = useNotch && tile.IsNotch && !enteringBattle && !hasSwitchAnim;
                float targetX = isFloatingNotch ? (tx + cellPx * 0.95f * notchOffset + notchTremorX) : tx;
                float targetY = isFloatingNotch ? (ty + cellPx * 0.95f * notchOffset - notchTremorY) : ty;

                float drawX = targetX, drawY = targetY;
                float scale = 1f, alpha = 1f, bright = 0f;
                float strainDeg = tile.RadialAng * Mathf.Rad2Deg;
                float strainStretch = 1f;

                bool settledForWave = false;
                float tileWaveCrest = 0f;

                if (tile.IsAxis)
                {
                    bright = axisSpinGlow * 0.65f;
                    if (growElapsed < 0.22f && !hasSwitchAnim && !reducedMotion)
                    {
                        float at = Mathf.Clamp01((growElapsed + 0.115f) / 0.20f);
                        scale = 0.80f + 0.20f * EaseOutBackRestrained(at);
                        bright = Mathf.Max(bright, (1f - at) * 0.65f);
                    }
                    else
                    {
                        settledForWave = true;
                    }
                }
                else if (hasSwitchAnim)
                {
                    EvaluateCentrifugalRelease(
                        tx, ty, tile.Dist, retractP, switchDir, cellPx,
                        out drawX, out drawY, out strainDeg, out strainStretch, out scale, out alpha);
                    if (alpha <= 0.01f) continue;
                }
                else
                {
                    float delaySec = tile.OrderIndex * effStaggerSec;
                    float rawT = reducedMotion ? 1f : Mathf.Clamp01((growElapsed - delaySec) / Mathf.Max(0.05f, tile.FlyDur));
                    if (rawT <= 0f) continue;

                    if (rawT < 1f)
                    {
                        EvaluateOrbitalConvergence(
                            targetX, targetY, tile.Dist, rawT, convergeDir, cellPx, orbEnergy,
                            out drawX, out drawY, out strainDeg, out strainStretch, out scale, out alpha, out float dockFlash);
                        if (visualState != RotationMainLevelState.Locked)
                            bright = Mathf.Max(bright, dockFlash);

                        if (rawT >= 0.86f && !tile.DockedPlayed)
                        {
                            tile.DockedPlayed = true;
                            PlayDockTick(tile.OrderIndex);
                        }
                    }
                    else
                    {
                        if (!tile.DockedPlayed) tile.DockedPlayed = true;
                        settledForWave = true;
                    }
                }

                if (isFloatingNotch && notchSnapped && notchElapsed < 0.34f)
                {
                    scale *= (notchScaleX + notchScaleY) * 0.5f;
                    strainDeg = 45f;
                    strainStretch = notchScaleX / Mathf.Max(0.7f, notchScaleY);
                    bright = Mathf.Max(bright, Mathf.Max(0f, 1f - notchElapsed / 0.28f) * 1.1f);
                }

                // Directional water-wave shimmer: tiles ripple, lift, swell & glow along the 45° gloss sweep
                if (settledForWave && waveActive)
                {
                    float signedDist = (tile.X + tile.Y) - wavePos;
                    float u = signedDist / waveHalfWidth;
                    float crest = 0f;
                    if (u > -1f && u < 1f)
                    {
                        float c = Mathf.Cos(u * (Mathf.PI * 0.5f));
                        crest = c * c;
                    }
                    float trough = 0f;
                    if (u > -1.75f && u < -0.55f)
                    {
                        float tv = (u + 1.15f) / 0.60f;
                        float tc = Mathf.Cos(tv * (Mathf.PI * 0.5f));
                        trough = tc * tc;
                    }
                    if (crest > 0.001f || trough > 0.001f)
                    {
                        float amp = visualState == RotationMainLevelState.Locked ? 0.35f : 1.0f;
                        float eff = amp * idleWeight;
                        float netWave = crest - 0.22f * trough;
                        drawX += netWave * cellPx * 0.052f * eff;
                        drawY += netWave * cellPx * 0.082f * eff;
                        scale *= 1f + (crest * 0.125f - trough * 0.025f) * eff;
                        bright = Mathf.Max(bright, crest * (visualState == RotationMainLevelState.Locked ? 0.28f : 0.85f) * idleWeight);
                        tileWaveCrest = crest * eff;
                    }
                }

                // Active tap/snap ripples
                for (int r = 0; r < MaxRipples; r++)
                {
                    if (!ripples[r].Active) continue;
                    float rdx = tile.X - ripples[r].GridX;
                    float rdy = tile.Y - ripples[r].GridY;
                    float d = Mathf.Sqrt(rdx * rdx + rdy * rdy);
                    float delta = Mathf.Abs(d - ripples[r].Elapsed * 12.2f);
                    if (delta < 1.5f)
                    {
                        float k = (1f - delta / 1.5f) * (1f - ripples[r].Elapsed / 0.72f) * ripples[r].Power;
                        scale *= 1f + k * (visualState == RotationMainLevelState.Locked ? 0.06f : 0.13f);
                        bright = Mathf.Max(bright, k * (visualState == RotationMainLevelState.Locked ? 0.28f : 0.92f));
                    }
                }

                // Plan 1 (/game-ui-motion): Zero-trig, zero-Pow radial burst (480ms, 1.6x, zero wobble!)
                if (enteringBattle && !tile.IsAxis)
                {
                    float maxCascade = enterBattleDuration * 0.22f;
                    if (maxCascade > 0.065f) maxCascade = 0.065f;
                    float delay = (tile.ScatterOrder * maxCascade) / (nonAxisCount > 1 ? nonAxisCount : 1);
                    float localDur = (enterBattleDuration - maxCascade) * tile.ScatterDurFactor;
                    if (localDur < 0.18f) localDur = 0.18f;
                    float u = (enterBattleElapsed - delay) / localDur;
                    if (u >= 1f) continue;
                    if (u > 0f)
                    {
                        float inv = 1f - u;
                        float inv2 = inv * inv;
                        float eR = 1f - inv2 * inv; // Crisp Michotte launch (zero Pow overhead!)
                        float deltaR = cellPx * tile.ScatterOutCells * eR;
                        drawX = tx + tile.ScatterCos * deltaR;
                        drawY = ty + tile.ScatterSin * deltaR;
                        strainDeg = tile.ScatterDeg;
                        strainStretch = 1f + inv2 * 0.20f;
                        if (u > 0.28f) scale *= 1f - SmoothStep(0.28f, 1f, u) * 0.44f;
                        if (u > 0.32f) alpha *= 1f - SmoothStep(0.32f, 1f, u);
                        if (u < 0.36f)
                        {
                            float flash = (1f - u * 2.777778f) * 0.85f;
                            if (flash > bright) bright = flash;
                        }
                    }
                }

                // Render underlying empty crystal pegboard socket beneath floating Notch piece on Current Level
                if (isFloatingNotch && notchOffset > 0.04f && beadUsed < MaxBeadPool)
                {
                    ApplySlotVisual(ref beadPool[beadUsed++], tx, ty, beadSize, -1, alpha, 0f, 1f, 1f);
                }

                tile.Visible = true;
                tile.DrawX = drawX;
                tile.DrawY = drawY;
                tile.Size = beadSize;
                tile.Alpha = alpha;
                tile.Bright = bright;
                tile.StrainDeg = strainDeg;
                tile.StrainStretch = strainStretch;
                tile.UniformScale = scale;
                tile.WaveCrest = tileWaveCrest;

                if (tile.IsAxis)
                {
                    if (axisUsed < MaxAxisPool)
                        ApplySlotVisual(ref axisPool[axisUsed++], drawX, drawY, beadSize, tile.ColorIndex, alpha, strainDeg, strainStretch, scale);
                }
                else if (isFloatingNotch)
                {
                    if (notchUsed < MaxNotchPool)
                        ApplySlotVisual(ref notchPool[notchUsed++], drawX, drawY, beadSize, tile.ColorIndex, alpha, strainDeg, strainStretch, scale);
                }
                else
                {
                    if (beadUsed < MaxBeadPool)
                        ApplySlotVisual(ref beadPool[beadUsed++], drawX, drawY, beadSize, tile.ColorIndex, alpha, strainDeg, strainStretch, scale);
                }
            }

            for (int i = beadUsed; i < MaxBeadPool; i++) beadPool[i].SetActive(false);
            for (int i = axisUsed; i < MaxAxisPool; i++) axisPool[i].SetActive(false);
            for (int i = notchUsed; i < MaxNotchPool; i++) notchPool[i].SetActive(false);
        }

        private void ApplySlotVisual(
            ref BeadSlot slot,
            float x,
            float y,
            float size,
            int colorIndex,
            float alpha,
            float strainDeg,
            float strainStretch,
            float uniformScale)
        {
            slot.SetActive(true);
            ResolveMaterialSpriteAndColor(colorIndex, alpha, out Sprite spr, out Color tint);
            if (!ReferenceEquals(slot.Image.sprite, spr)) slot.Image.sprite = spr;
            if (slot.Image.color != tint) slot.Image.color = tint;
            var curSize = slot.SpriteRect.sizeDelta;
            if (Mathf.Abs(curSize.x - size) > 0.05f || Mathf.Abs(curSize.y - size) > 0.05f)
                slot.SpriteRect.sizeDelta = new Vector2(size, size);

            float clampedStretch = Mathf.Clamp(strainStretch, 0.74f, 1.24f);
            slot.Carrier.anchoredPosition = new Vector2(x, y);
            if (Mathf.Abs(clampedStretch - 1f) > 0.005f)
            {
                float squash = 1f / Mathf.Sqrt(clampedStretch);
                slot.Carrier.localRotation = Quaternion.Euler(0f, 0f, strainDeg);
                slot.Carrier.localScale = new Vector3(clampedStretch * uniformScale, squash * uniformScale, 1f);
                slot.SpriteRect.localRotation = Quaternion.Euler(0f, 0f, -strainDeg);
            }
            else
            {
                slot.Carrier.localRotation = Quaternion.identity;
                slot.Carrier.localScale = new Vector3(uniformScale, uniformScale, 1f);
                slot.SpriteRect.localRotation = Quaternion.identity;
            }
        }

        private void ResolveMaterialSpriteAndColor(int colorIndex, float alpha, out Sprite sprite, out Color tint)
        {
            if (colorIndex >= 0 && colorIndex < beadColorSprites.Length)
            {
                sprite = beadColorSprites[colorIndex] != null ? beadColorSprites[colorIndex] : proceduralSolidSprite;
                tint = beadColorSprites[colorIndex] != null
                    ? new Color(1f, 1f, 1f, alpha)
                    : GetFallbackBeadColor(colorIndex, alpha);
                return;
            }

            switch (colorIndex)
            {
                case -1: // Current Level translucent frosted crystal pegboard slot
                    sprite = slotSprite != null ? slotSprite : proceduralSolidSprite;
                    tint = slotSprite != null
                        ? new Color(1f, 1f, 1f, 0.36f * alpha)
                        : new Color(1f, 1f, 1f, 0.22f * alpha);
                    return;
                case -2: // Locked Level smoked dark navy-indigo silhouette
                    sprite = proceduralSolidSprite;
                    tint = new Color(0.05f, 0.10f, 0.23f, 0.62f * alpha);
                    return;
                case -3: // Active golden shaft
                    sprite = axisSprite != null ? axisSprite : proceduralSolidSprite;
                    tint = axisSprite != null
                        ? new Color(1f, 1f, 1f, alpha)
                        : new Color(0.96f, 0.79f, 0.34f, alpha);
                    return;
                default: // -4: Locked dimmed bronze shaft
                    sprite = axisSprite != null ? axisSprite : proceduralSolidSprite;
                    tint = new Color(0.68f, 0.58f, 0.44f, 0.90f * alpha);
                    return;
            }
        }

        private static Color GetFallbackBeadColor(int colorIndex, float alpha)
        {
            switch (colorIndex)
            {
                case 0: return new Color(1.00f, 0.89f, 0.37f, alpha); // yellow
                case 1: return new Color(1.00f, 0.62f, 0.35f, alpha); // orange
                case 2: return new Color(1.00f, 0.42f, 0.62f, alpha); // pink
                case 3: return new Color(0.49f, 0.94f, 0.42f, alpha); // green
                case 4: return new Color(0.75f, 0.45f, 1.00f, alpha); // purple
                case 5: return new Color(0.41f, 0.92f, 1.00f, alpha); // lightblue
                default: return new Color(0.36f, 0.55f, 1.00f, alpha); // deepblue
            }
        }

        private void UpdateHudAnimations(float rawDt)
        {
            // 1. Header "第 X 关" 360ms spring pop on level detent lock (spatial vs effects separated)
            if (levelBadgeText != null)
            {
                if (numeralPopElapsed < 0.38f && !reducedMotion)
                {
                    numeralPopElapsed += rawDt;
                    float spT = Mathf.Clamp01(numeralPopElapsed / 0.36f);
                    float fxT = Mathf.Clamp01(numeralPopElapsed / 0.18f);
                    float spring = EvaluateDetentPopSpring(spT);
                    float yOff = Mathf.LerpUnclamped(-14f, 0f, spring);
                    float sc = Mathf.LerpUnclamped(0.84f, 1f, spring);
                    levelBadgeText.rectTransform.anchoredPosition = new Vector2(0f, yOff);
                    levelBadgeText.rectTransform.localScale = new Vector3(sc, sc, 1f);
                    levelBadgeText.color = new Color(1f, 1f, 1f, Mathf.Lerp(0.35f, 1f, EaseEffects(fxT)));
                }
                else if (numeralPopElapsed < 9f)
                {
                    numeralPopElapsed = 10f;
                    levelBadgeText.rectTransform.anchoredPosition = Vector2.zero;
                    levelBadgeText.rectTransform.localScale = Vector3.one;
                    levelBadgeText.color = Color.white;
                }
            }

            // 2. Zero-Reflow Inlaid Progress Groove (translateX via anchoredPosition inside RectMask2D)
            if (grooveFillRect != null && grooveOuterRect != null)
            {
                float lerpRate = reducedMotion ? 1f : 1f - Mathf.Exp(-14f * rawDt);
                displayedGrooveFill = Mathf.Lerp(displayedGrooveFill, targetGrooveFill, lerpRate);
                float width = grooveOuterRect.rect.width > 1f ? grooveOuterRect.rect.width : grooveOuterRect.sizeDelta.x;
                grooveFillRect.anchoredPosition = new Vector2((displayedGrooveFill - 1f) * width, 0f);

                if (groovePulseElapsed < 0.22f)
                {
                    groovePulseElapsed += rawDt;
                    float k = Mathf.Sin(Mathf.Clamp01(groovePulseElapsed / 0.22f) * Mathf.PI);
                    grooveFillGraphic.SetPulseBoost(k * 0.42f);
                    grooveOuterRect.localScale = new Vector3(1f, 1f + k * 0.18f, 1f);
                }
                else if (groovePulseElapsed < 9f)
                {
                    groovePulseElapsed = 10f;
                    grooveFillGraphic.SetPulseBoost(0f);
                    grooveOuterRect.localScale = Vector3.one;
                }
            }

            // 3. Primary CTA diagonal sheen sweep (620ms OutQuint)
            if (ctaSheenImage != null && ctaSheenImage.gameObject.activeSelf)
            {
                ctaSheenElapsed += rawDt;
                float p = Mathf.Clamp01(ctaSheenElapsed / 0.62f);
                float ep = EaseOutQuint(p);
                float halfW = continueRect != null ? continueRect.sizeDelta.x * 0.68f : 560f;
                ctaSheenRect.anchoredPosition = new Vector2(Mathf.Lerp(-halfW, halfW, ep), 0f);
                float a = Mathf.Sin(p * Mathf.PI) * 0.48f;
                ctaSheenImage.color = new Color(1f, 0.99f, 0.92f, a);
                if (p >= 1f)
                {
                    ctaSheenImage.gameObject.SetActive(false);
                    ctaSheenElapsed = 10f;
                }
            }

            // 4. 3-Channel Decoupled Arcade Callout ("PERFECT!", 860ms)
            if (calloutText != null && calloutText.gameObject.activeSelf)
            {
                calloutElapsed += rawDt;
                float u = Mathf.Clamp01(calloutElapsed / 0.86f);
                float scale;
                if (u < 0.08f) scale = Mathf.Lerp(0.72f, 0.66f, EaseOutQuint(u / 0.08f));
                else if (u < 0.16f) scale = Mathf.Lerp(0.66f, 1.28f, EaseOutExpo((u - 0.08f) / 0.08f));
                else if (u < 0.32f) scale = Mathf.Lerp(1.28f, 1.25f, (u - 0.16f) / 0.16f);
                else if (u < 0.52f) scale = Mathf.Lerp(1.25f, 0.97f, EaseOutQuint((u - 0.32f) / 0.20f));
                else if (u < 0.72f) scale = Mathf.Lerp(0.97f, 1.00f, EaseOutQuint((u - 0.52f) / 0.20f));
                else scale = Mathf.Lerp(1.00f, 0.94f, (u - 0.72f) / 0.28f);

                const float riseMax = 88f;
                float rise;
                if (u < 0.24f) rise = Mathf.Lerp(-18f, riseMax * 0.68f, EaseOutExpo(u / 0.24f));
                else if (u < 0.74f) rise = Mathf.Lerp(riseMax * 0.68f, riseMax * 0.82f, (u - 0.24f) / 0.50f);
                else rise = Mathf.Lerp(riseMax * 0.82f, riseMax, (u - 0.74f) / 0.26f);

                float fade = u < 0.11f
                    ? EaseOutQuint(u / 0.11f)
                    : (u > 0.74f ? 1f - (u - 0.74f) / 0.26f : 1f);

                float baseCalloutY = footerRoot != null ? footerRoot.anchoredPosition.y + 132f : -280f;
                calloutRect.anchoredPosition = new Vector2(0f, baseCalloutY + rise);
                calloutRect.localScale = new Vector3(scale, scale, 1f);
                calloutText.color = new Color(1f, 0.976f, 0.863f, Mathf.Clamp01(fade));

                if (u >= 1f)
                {
                    calloutText.gameObject.SetActive(false);
                    calloutElapsed = 10f;
                }
            }
        }

        private void UpdateScreenParticles(float rawDt)
        {
            // 1. Cleared tap burst micro-beads (gravity in +y UP is negative)
            int burstUsed = 0;
            for (int i = 0; i < MaxBurstParticles; i++)
            {
                if (!burstParticles[i].Active) continue;
                ref BurstParticle p = ref burstParticles[i];
                p.Life += rawDt;
                if (p.Life >= p.MaxLife)
                {
                    p.Active = false;
                    continue;
                }
                p.X += p.Vx * rawDt;
                p.Y += p.Vy * rawDt;
                p.Vy -= 820f * rawDt;

                float u = p.Life / p.MaxLife;
                float alpha = Mathf.Max(0f, 1f - u * u);
                float speed = Mathf.Sqrt(p.Vx * p.Vx + p.Vy * p.Vy);
                float angDeg = Mathf.Atan2(p.Vy, p.Vx) * Mathf.Rad2Deg;
                float stretch = 1f + Mathf.Min(0.20f, speed / 2200f);
                ApplySlotVisual(
                    ref burstPool[burstUsed++],
                    p.X, p.Y, p.Size, p.ColorIndex,
                    alpha, angDeg, stretch, 1f - u * 0.28f);
            }
            for (int i = burstUsed; i < MaxBurstParticles; i++) burstPool[i].SetActive(false);

            // 2. Two-stage Cubic Bezier S-Arc + Viviani curvature modulation into Progress Groove Tip
            Vector2 liveTip = GetGrooveTipPanelPosition();
            int convUsed = 0;
            for (int i = 0; i < MaxConvergenceBeads; i++)
            {
                if (!convergenceBeads[i].Active) continue;
                ref ConvergenceBead cb = ref convergenceBeads[i];
                cb.Elapsed += rawDt;
                if (cb.Elapsed < cb.Delay) continue;

                float tLocal = cb.Elapsed - cb.Delay;
                float x, y, tx = 0f, ty = -1f, stretch = 1f;

                if (tLocal < cb.ScatterDur)
                {
                    float u = tLocal / cb.ScatterDur;
                    if (u < 0.15f)
                    {
                        x = cb.Sx;
                        y = cb.Sy - 10f * (u / 0.15f);
                        stretch = 0.88f;
                    }
                    else
                    {
                        float eu = EaseOutQuint((u - 0.15f) / 0.85f);
                        x = cb.Sx + (cb.Bx - cb.Sx) * eu;
                        y = cb.Sy + (cb.By - cb.Sy) * eu;
                        tx = cb.Bx - cb.Sx;
                        ty = cb.By - cb.Sy;
                        stretch = 1f + (1f - eu) * 0.18f;
                    }
                }
                else
                {
                    float uPrev = cb.ArcProgress;
                    float inv = 1f - uPrev;
                    float d1x = 3f * inv * inv * (cb.P1x - cb.Bx) + 6f * inv * uPrev * (cb.P2x - cb.P1x) + 3f * uPrev * uPrev * (liveTip.x - cb.P2x);
                    float d1y = 3f * inv * inv * (cb.P1y - cb.By) + 6f * inv * uPrev * (cb.P2y - cb.P1y) + 3f * uPrev * uPrev * (liveTip.y - cb.P2y);
                    float d2x = 6f * inv * (cb.P2x - 2f * cb.P1x + cb.Bx) + 6f * uPrev * (liveTip.x - 2f * cb.P2x + cb.P1x);
                    float d2y = 6f * inv * (cb.P2y - 2f * cb.P1y + cb.By) + 6f * uPrev * (liveTip.y - 2f * cb.P2y + cb.P1y);
                    float ds = Mathf.Max(1f, Mathf.Sqrt(d1x * d1x + d1y * d1y));
                    float kappa = Mathf.Abs(d1x * d2y - d1y * d2x) / (ds * ds * ds);
                    float curvGain = Mathf.Clamp(Mathf.Pow(Mathf.Max(0.0005f, kappa), -0.12f) * 0.42f, 0.76f, 1.20f);

                    cb.ArcProgress = Mathf.Min(1f, cb.ArcProgress + (rawDt / Mathf.Max(0.1f, cb.ArcDur)) * curvGain);
                    float u = cb.ArcProgress;
                    float e = u < 0.5f ? 2f * u * u : 1f - Mathf.Pow(-2f * u + 2f, 2f) * 0.5f;
                    float iv = 1f - e;
                    x = iv * iv * iv * cb.Bx + 3f * iv * iv * e * cb.P1x + 3f * iv * e * e * cb.P2x + e * e * e * liveTip.x;
                    y = iv * iv * iv * cb.By + 3f * iv * iv * e * cb.P1y + 3f * iv * e * e * cb.P2y + e * e * e * liveTip.y;
                    tx = d1x;
                    ty = d1y;

                    float spd = ds * curvGain / Mathf.Max(0.1f, cb.ArcDur);
                    stretch = u < 0.88f
                        ? 1f + Mathf.Min(0.22f, spd / 5200f)
                        : 1.14f - 0.30f * ((u - 0.88f) / 0.12f);

                    if (u >= 1f)
                    {
                        cb.Active = false;
                        PulseProgressGroove();
                        RotationAudioService.Play(RotationSound.Score, 0.34f, 1.0f + cb.Index * 0.065f);
                        continue;
                    }
                }

                float moveDeg = Mathf.Atan2(ty, tx) * Mathf.Rad2Deg;
                ApplySlotVisual(
                    ref convergencePool[convUsed++],
                    x, y, cb.Size, cb.ColorIndex,
                    1f, moveDeg, stretch, 1f);
            }
            for (int i = convUsed; i < MaxConvergenceBeads; i++) convergencePool[i].SetActive(false);
        }

        private Vector2 GetGrooveTipPanelPosition()
        {
            if (grooveOuterRect == null) return new Vector2(0f, -540f);
            float w = grooveOuterRect.rect.width > 1f ? grooveOuterRect.rect.width : grooveOuterRect.sizeDelta.x;
            float localTipX = (-0.5f + Mathf.Clamp01(displayedGrooveFill)) * w;
            Vector3 worldTip = grooveOuterRect.TransformPoint(new Vector3(localTipX, 0f, 0f));
            Vector3 panelLocal = panelRect.InverseTransformPoint(worldTip);
            return new Vector2(panelLocal.x, panelLocal.y);
        }

        internal void OnStagePointerRelease(Vector2 downScreenPos, Vector2 upScreenPos, Camera eventCamera)
        {
            if (enteringBattle || disposed) return;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(panelRect, downScreenPos, eventCamera, out Vector2 downLocal)
                || !RectTransformUtility.ScreenPointToLocalPointInRectangle(panelRect, upScreenPos, eventCamera, out Vector2 upLocal))
                return;

            float dx = upLocal.x - downLocal.x;
            float dy = upLocal.y - downLocal.y;

            // Horizontal swipe browses 0..39
            if (Mathf.Abs(dx) > 58f && Mathf.Abs(dx) > Mathf.Abs(dy) * 1.05f)
            {
                SwipeSwitchLevel(dx < 0f ? 1 : -1);
                return;
            }

            // Tap interaction
            if (dx * dx + dy * dy < 44f * 44f)
            {
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(stagePivot, upScreenPos, eventCamera, out Vector2 pivotLocal))
                {
                    if (HitTestNotch(pivotLocal))
                    {
                        SnapNotchPiece();
                        return;
                    }

                    Vector2 stageCenter = stagePivot.anchoredPosition;
                    if (Vector2.Distance(upLocal, stageCenter) < cellPx * 5.2f)
                    {
                        float gx = stageAxisX + pivotLocal.x / Mathf.Max(1f, cellPx);
                        float gy = stageAxisY + pivotLocal.y / Mathf.Max(1f, cellPx);
                        TriggerSpringRotate(upLocal.x >= stageCenter.x ? 1 : -1, gx, gy);
                    }
                }
            }
        }

        private bool HitTestNotch(Vector2 pivotLocal)
        {
            if (!useNotch || notchSnapped || hasSwitchAnim || currentNotchCount == 0) return false;
            EvaluateNotchMotion(out float offsetAmt, out _, out _, out _, out _);
            for (int i = 0; i < currentNotchCount; i++)
            {
                float tx = (currentNotchCells[i].x - stageAxisX) * cellPx + cellPx * 0.95f * offsetAmt;
                float ty = (currentNotchCells[i].y - stageAxisY) * cellPx + cellPx * 0.95f * offsetAmt;
                if (Mathf.Abs(pivotLocal.x - tx) < cellPx * 0.78f && Mathf.Abs(pivotLocal.y - ty) < cellPx * 0.78f)
                    return true;
            }
            return false;
        }

        public void SnapNotchPiece()
        {
            if (enteringBattle || hasSwitchAnim || !useNotch || notchSnapped) return;

            notchSnapped = true;
            notchElapsed = 0f;
            notchHitstop = 0.048f;
            notchAutoResetTimer = 2.9f;
            notchSpawnBeadsDelay = 0.055f;

            RotationAudioService.Play(RotationSound.Full, 0.78f, 1.04f);
            RotationHapticsService.PlayClear(false);

            var n0 = currentNotchCount > 0 ? currentNotchCells[0] : new RotationCell(0, 0);
            SpawnRipple(n0.x, n0.y, 1.25f);
            SpawnShockRing((n0.x - stageAxisX) * cellPx, (n0.y - stageAxisY) * cellPx, cellPx * 3.8f);
            SpawnArcadeCallout();
            FireCtaSheen();
        }

        private void SpawnNotchConvergenceBeads()
        {
            if (reducedMotion || currentNotchCount == 0) return;
            Vector2 tip = GetGrooveTipPanelPosition();
            const int count = 7;

            int slot = 0;
            for (int i = 0; i < count; i++)
            {
                while (slot < MaxConvergenceBeads && convergenceBeads[slot].Active) slot++;
                if (slot >= MaxConvergenceBeads) break;

                var src = currentNotchCells[i % currentNotchCount];
                Vector3 worldSrc = stagePivot.TransformPoint(new Vector3((src.x - stageAxisX) * cellPx, (src.y - stageAxisY) * cellPx, 0f));
                Vector3 panelSrc = panelRect.InverseTransformPoint(worldSrc);

                float sx = panelSrc.x;
                float sy = panelSrc.y;
                float fanAng = Mathf.PI * 0.25f + (i - (count - 1) * 0.5f) * 0.34f;
                float fanDist = (48f + (i % 3) * 24f) * 1.45f;
                float bx = sx + Mathf.Cos(fanAng) * fanDist;
                float by = sy + Mathf.Sin(fanAng) * fanDist + 32f;

                float side = (i % 2 == 0) ? 1f : -1f;
                float p1x = bx + side * (110f + (i % 3) * 34f) * 1.45f;
                float p1y = by + (36f - (i % 2) * 28f) * 1.45f;
                float p2x = tip.x + side * (68f * 1.45f);
                float p2y = Mathf.Lerp(by, tip.y, 0.54f) - 64f;

                float flightDist = Vector2.Distance(tip, new Vector2(bx, by));
                float arcDur = 0.34f + 0.045f * Mathf.Pow(Mathf.Max(1f, flightDist * 0.68f), 0.32f);

                convergenceBeads[slot++] = new ConvergenceBead
                {
                    Active = true,
                    Sx = sx,
                    Sy = sy,
                    Bx = bx,
                    By = by,
                    P1x = p1x,
                    P1y = p1y,
                    P2x = p2x,
                    P2y = p2y,
                    ColorIndex = (i % 2 == 0) ? 0 : 5, // yellow / lightblue
                    Size = (16f + (i % 3) * 3f) * 1.55f,
                    Delay = i * 0.024f,
                    Elapsed = 0f,
                    ScatterDur = 0.145f,
                    ArcProgress = 0f,
                    ArcDur = arcDur,
                    Index = i
                };
            }
        }

        private void TriggerSpringRotate(int dir, float tapGridX, float tapGridY)
        {
            if (enteringBattle) return;
            int spin = dir >= 0 ? 1 : -1;
            if (hasSwitchAnim)
            {
                viewedLevelIndex = switchNextIndex;
                hasSwitchAnim = false;
                BuildLevelStage(viewedLevelIndex, instant: true, spinDir: spin);
            }

            // Locked state: stiff damped resistance tug (axisSpringTarget stays 0, snaps right back!)
            if (visualState == RotationMainLevelState.Locked)
            {
                axisSpringTarget = 0f;
                axisSpringVel += spin * 3.6f;
                SpawnRipple(tapGridX, tapGridY, 0.45f);
                RotationAudioService.Play(RotationSound.Miss, 0.42f, 0.84f);
                return;
            }

            axisSpringTarget += spin * (Mathf.PI * 0.5f);
            axisSpringVel += spin * 2.2f;
            SpawnRipple(tapGridX, tapGridY, 0.95f);

            if (!reducedMotion && visualState != RotationMainLevelState.Locked)
            {
                Vector3 worldTap = stagePivot.TransformPoint(new Vector3((tapGridX - stageAxisX) * cellPx, (tapGridY - stageAxisY) * cellPx, 0f));
                Vector3 panelTap = panelRect.InverseTransformPoint(worldTap);
                SpawnBurstParticles(panelTap.x, panelTap.y, 8);
            }

            RotationAudioService.Play(RotationSound.Rotate, 0.65f, spin > 0 ? 1.06f : 0.94f);
            RotationHapticsService.PlayAxisStarted(false);
        }

        private void SpawnBurstParticles(float panelX, float panelY, int count)
        {
            int slot = 0;
            for (int i = 0; i < count; i++)
            {
                while (slot < MaxBurstParticles && burstParticles[slot].Active) slot++;
                if (slot >= MaxBurstParticles) slot = i % MaxBurstParticles;

                float angle = (i / (float)count) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.32f, 0.32f);
                float speed = UnityEngine.Random.Range(190f, 410f);
                burstParticles[slot++] = new BurstParticle
                {
                    Active = true,
                    X = panelX,
                    Y = panelY,
                    Vx = Mathf.Cos(angle) * speed,
                    Vy = Mathf.Sin(angle) * speed + 68f,
                    Size = UnityEngine.Random.Range(18f, 28f),
                    ColorIndex = BurstColorIndices[i % BurstColorIndices.Length],
                    Life = 0f,
                    MaxLife = UnityEngine.Random.Range(0.42f, 0.64f)
                };
            }
        }

        private void SpawnRipple(float gx, float gy, float power)
        {
            int slot = 0;
            float oldest = -1f;
            for (int i = 0; i < MaxRipples; i++)
            {
                if (!ripples[i].Active) { slot = i; break; }
                if (ripples[i].Elapsed > oldest) { oldest = ripples[i].Elapsed; slot = i; }
            }
            ripples[slot] = new RippleWave { Active = true, GridX = gx, GridY = gy, Elapsed = 0f, Power = power };
        }

        private void SpawnShockRing(float lx, float ly, float maxRadius)
        {
            int slot = 0;
            float oldest = -1f;
            for (int i = 0; i < MaxShockRings; i++)
            {
                if (!shockRings[i].Active) { slot = i; break; }
                if (shockRings[i].Elapsed > oldest) { oldest = shockRings[i].Elapsed; slot = i; }
            }
            shockRings[slot] = new ShockRing { Active = true, LocalX = lx, LocalY = ly, Elapsed = 0f, MaxRadius = maxRadius };
        }

        private void PlayDockTick(int orderIndex)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            double minGap = visualState == RotationMainLevelState.Locked ? 0.068 : 0.044;
            if (now - lastDockAudioTime < minGap) return;
            lastDockAudioTime = now;

            if (visualState == RotationMainLevelState.Locked)
            {
                RotationAudioService.Play(RotationSound.Move, 0.20f, 0.72f + (orderIndex % 4) * 0.04f);
                return;
            }

            int pIdx = convergeDir >= 0
                ? (orderIndex % PentatonicPitches.Length)
                : (PentatonicPitches.Length - 1 - (orderIndex % PentatonicPitches.Length));
            float pitch = PentatonicPitches[pIdx] * (visualState == RotationMainLevelState.Current ? 1.08f : 1.0f);
            RotationAudioService.Play(RotationSound.Absorb, visualState == RotationMainLevelState.Current ? 0.28f : 0.36f, pitch);
        }

        private void EvaluateNotchMotion(
            out float offset,
            out float scaleX,
            out float scaleY,
            out float tremorX,
            out float tremorY)
        {
            offset = 0f;
            scaleX = 1f;
            scaleY = 1f;
            tremorX = 0f;
            tremorY = 0f;
            if (!useNotch) return;

            if (notchSnapped)
            {
                float t = notchElapsed;
                if (t < 0.045f)
                {
                    float k = t / 0.045f;
                    offset = 0.94f + 0.14f * k;
                    scaleX = 1f - 0.12f * k;
                    scaleY = 1f - 0.12f * k;
                    return;
                }
                if (t < 0.078f)
                {
                    float k = (t - 0.045f) / 0.033f;
                    float inv = 1f - k;
                    float e = 1f - inv * inv * inv * inv;
                    offset = 1.08f * (1f - e);
                    scaleX = 1.18f;
                    scaleY = 0.86f;
                    return;
                }
                if (t < 0.126f)
                {
                    float vib = Mathf.Sin((t - 0.078f) * 190f) * 4.2f;
                    offset = 0f;
                    scaleX = 1.12f;
                    scaleY = 1.12f;
                    tremorX = vib;
                    tremorY = -vib * 0.6f;
                    return;
                }
                float bk = Mathf.Clamp01((t - 0.126f) / 0.214f);
                float bounce = Mathf.Exp(-5.2f * bk) * Mathf.Cos(11.5f * bk) * 0.10f;
                offset = 0f;
                scaleX = 1f + bounce;
                scaleY = 1f + bounce;
                return;
            }

            if (reducedMotion)
            {
                offset = 0.86f;
                return;
            }

            // 4.4s 3-beat breathing hover cadence
            float cycle = animTime % 4.4f;
            if (cycle < 2.4f)
            {
                offset = 0.94f;
            }
            else if (cycle < 3.15f)
            {
                float k = (cycle - 2.4f) / 0.75f;
                float inv = 1f - k;
                float ease = 1f - inv * inv * inv;
                offset = 0.94f - ease * 0.54f;
            }
            else if (cycle < 3.55f)
            {
                offset = 0.40f;
            }
            else
            {
                float k = (cycle - 3.55f) / 0.85f;
                float inv = 1f - k;
                float ease = 1f - inv * inv;
                offset = 0.40f + ease * 0.54f;
            }
        }

        // =====================================================================
        // Analytical Spring & Orbital Equations (C1 Continuous, ZERO Wake Trails)
        // =====================================================================
        private static void StepSpringUnderdamped(ref float val, ref float vel, float target, float dt, float omega, float zeta)
        {
            if (dt <= 0f) return;
            if (zeta >= 0.999f)
            {
                StepSpringCritical(ref val, ref vel, target, dt, omega);
                return;
            }
            float e0 = val - target;
            float wd = omega * Mathf.Sqrt(1f - zeta * zeta);
            float dec = Mathf.Exp(-zeta * omega * dt);
            float c = Mathf.Cos(wd * dt);
            float s = Mathf.Sin(wd * dt);
            float a = (vel + zeta * omega * e0) / wd;
            val = target + dec * (e0 * c + a * s);
            vel = dec * (vel * c - ((zeta * omega * vel + omega * omega * e0) / wd) * s);
            if (Mathf.Abs(val - target) < 0.00035f && Mathf.Abs(vel) < 0.0008f)
            {
                val = target;
                vel = 0f;
            }
        }

        private static void StepSpringCritical(ref float val, ref float vel, float target, float dt, float omega, float epsVal = 0.01f, float epsVel = 0.05f)
        {
            if (dt <= 0f) return;
            float e0 = val - target;
            float dec = Mathf.Exp(-omega * dt);
            float nextVal = target + (e0 + (vel + omega * e0) * dt) * dec;
            float nextVel = (vel - (vel + omega * e0) * omega * dt) * dec;
            if (Mathf.Abs(nextVal - target) < epsVal && Mathf.Abs(nextVel) < epsVel)
            {
                val = target;
                vel = 0f;
                return;
            }
            val = nextVal;
            vel = nextVel;
        }

        private static float SublinearConvergeDuration(float dist)
        {
            return 0.27f + 0.068f * Mathf.Pow(Mathf.Max(0.25f, dist), 0.32f);
        }

        private static void EvaluateOrbitalConvergence(
            float targetX,
            float targetY,
            float dist,
            float u,
            int dir,
            float cellSize,
            float energyScale,
            out float x,
            out float y,
            out float tangentDeg,
            out float strainStretch,
            out float scale,
            out float alpha,
            out float dockFlash)
        {
            u = Mathf.Clamp01(u);
            float rTarget = Mathf.Sqrt(targetX * targetX + targetY * targetY);
            float thetaTarget = Mathf.Atan2(targetY, targetX);
            float radialOffset = cellSize * (OrbitRadius + 0.34f * dist) * energyScale;
            float phiSweep = (OrbitDegrees * Mathf.Deg2Rad) * (0.82f + 0.11f * dist) * energyScale;

            // Note: in Unity (+x right, +y up), clockwise rotation (+dir) corresponds to -theta
            float inv = 1f - u;
            float ePhi = 1f - Mathf.Pow(inv, 3.1f);
            float dePhiDu = 3.1f * Mathf.Pow(inv, 2.1f);
            float theta = thetaTarget + dir * phiSweep * (1f - ePhi);
            float dThetaDu = -dir * phiSweep * dePhiDu;

            float r, dRDu;
            if (u < 0.86f)
            {
                float k = u / 0.86f;
                float ik = 1f - k;
                float eR = 1f - Mathf.Pow(ik, 3.5f);
                float deRDu = (3.5f * Mathf.Pow(ik, 2.5f)) / 0.86f;
                r = rTarget + radialOffset * (1f - eR);
                dRDu = -radialOffset * deRDu;
            }
            else
            {
                float k = (u - 0.86f) / 0.14f;
                float seatDip = Mathf.Sin(k * Mathf.PI) * cellSize * 0.048f * energyScale;
                r = Mathf.Max(0f, rTarget - seatDip);
                dRDu = -Mathf.Cos(k * Mathf.PI) * Mathf.PI * cellSize * 0.048f * energyScale / 0.14f;
            }

            float cosT = Mathf.Cos(theta);
            float sinT = Mathf.Sin(theta);
            x = r * cosT;
            y = r * sinT;
            float vx = dRDu * cosT - r * dThetaDu * sinT;
            float vy = dRDu * sinT + r * dThetaDu * cosT;
            float speed = Mathf.Sqrt(vx * vx + vy * vy);
            tangentDeg = Mathf.Atan2(vy, vx) * Mathf.Rad2Deg;

            if (u < 0.86f)
            {
                strainStretch = 1f + Mathf.Min(0.22f, (speed / Mathf.Max(1f, cellSize * 22f)) * (1f - u * 0.42f));
            }
            else
            {
                float k = (u - 0.86f) / 0.14f;
                strainStretch = 1f - Mathf.Sin(k * Mathf.PI) * 0.11f * energyScale;
            }

            scale = u < 0.72f ? (0.56f + 0.44f * EaseOutQuint(u / 0.72f)) : 1.0f;
            alpha = Mathf.Clamp01(u / 0.26f);
            dockFlash = u > 0.80f ? Mathf.Sin(((u - 0.80f) / 0.20f) * Mathf.PI) * 0.76f * energyScale : 0f;
        }

        private static void EvaluateCentrifugalRelease(
            float targetX,
            float targetY,
            float dist,
            float p,
            int dir,
            float cellSize,
            out float x,
            out float y,
            out float tangentDeg,
            out float strainStretch,
            out float scale,
            out float alpha)
        {
            float localP = Mathf.Clamp01(p * (1.06f + dist * 0.075f));
            float e = localP * localP;
            float rTarget = Mathf.Sqrt(targetX * targetX + targetY * targetY);
            float thetaTarget = Mathf.Atan2(targetY, targetX);
            float rOut = rTarget + cellSize * (1.75f + 0.30f * dist) * e;
            float thetaOut = thetaTarget - dir * (0.48f + 0.08f * dist) * e;

            float cosT = Mathf.Cos(thetaOut);
            float sinT = Mathf.Sin(thetaOut);
            x = rOut * cosT;
            y = rOut * sinT;
            float dr = cellSize * (1.75f + 0.30f * dist);
            float dTheta = -dir * (0.48f + 0.08f * dist);
            tangentDeg = Mathf.Atan2(dr * sinT + rOut * dTheta * cosT, dr * cosT - rOut * dTheta * sinT) * Mathf.Rad2Deg;
            strainStretch = 1f + Mathf.Min(0.20f, e * 0.20f);
            scale = Mathf.Max(0.45f, 1f - e * 0.36f);
            alpha = Mathf.Max(0f, 1f - Mathf.Pow(localP, 1.35f) * 1.15f);
        }

        private static float EvaluateDetentPopSpring(float t)
        {
            // Analytical WWDC spring matching Tr = 0.24s, zeta = 0.66 over 360ms
            float time = Mathf.Clamp01(t) * 0.36f;
            const float omega = (2f * Mathf.PI) / 0.24f;
            const float zeta = 0.66f;
            float wd = omega * Mathf.Sqrt(1f - zeta * zeta);
            float dec = Mathf.Exp(-zeta * omega * time);
            return 1f - dec * (Mathf.Cos(wd * time) + (zeta * omega / wd) * Mathf.Sin(wd * time));
        }

        internal static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        internal static float EaseOutQuint(float t)
        {
            t = Mathf.Clamp01(t);
            float inv = 1f - t;
            return 1f - inv * inv * inv * inv * inv;
        }

        internal static float EaseOutExpo(float t)
        {
            t = Mathf.Clamp01(t);
            return t >= 1f ? 1f : 1f - Mathf.Pow(2f, -10f * t);
        }

        internal static float EaseOutBackRestrained(float t)
        {
            t = Mathf.Clamp01(t);
            const float c1 = 1.25f;
            const float c3 = c1 + 1f;
            float m = t - 1f;
            return 1f + c3 * m * m * m + c1 * m * m;
        }

        private static float EaseInFast(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (0.45f + 0.55f * t);
        }

        private static float EaseEffects(float t)
        {
            t = Mathf.Clamp01(t);
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;

            if (skyBlendGraphic != null) UnityEngine.Object.Destroy(skyBlendGraphic.gameObject);
            if (gestureSurface != null) UnityEngine.Object.Destroy(gestureSurface.gameObject);
            if (stageRoot != null) UnityEngine.Object.Destroy(stageRoot.gameObject);
            if (headerRoot != null) UnityEngine.Object.Destroy(headerRoot.gameObject);
            if (footerRoot != null) UnityEngine.Object.Destroy(footerRoot.gameObject);
            if (screenParticlesLayer != null) UnityEngine.Object.Destroy(screenParticlesLayer.gameObject);
            if (ctaSheenImage != null) UnityEngine.Object.Destroy(ctaSheenImage.gameObject);

            if (skyTextMaterial != null) UnityEngine.Object.Destroy(skyTextMaterial);
            if (calloutTextMaterial != null) UnityEngine.Object.Destroy(calloutTextMaterial);
            if (proceduralSolidSprite != null) UnityEngine.Object.Destroy(proceduralSolidSprite);
            if (proceduralFxTexture != null) UnityEngine.Object.Destroy(proceduralFxTexture);
        }

        // =====================================================================
        // Nested Batched UGUI Graphics & Helpers (Zero Per-Frame GC)
        // =====================================================================

        [AddComponentMenu("")]
        private sealed class MainViewGestureSurface : Graphic, IPointerDownHandler, IDragHandler, IPointerUpHandler
        {
            private MainViewBeadStage owner;
            private int activePointerId = int.MinValue;
            private Vector2 downScreenPos;

            public void Bind(MainViewBeadStage stage)
            {
                owner = stage;
                color = Color.clear;
                raycastTarget = true;
            }

            protected override void OnPopulateMesh(VertexHelper vh) => vh.Clear();

            public void OnPointerDown(PointerEventData eventData)
            {
                if (activePointerId != int.MinValue) return;
                activePointerId = eventData.pointerId;
                downScreenPos = eventData.position;
            }

            public void OnDrag(PointerEventData eventData) { }

            public void OnPointerUp(PointerEventData eventData)
            {
                if (eventData.pointerId != activePointerId) return;
                activePointerId = int.MinValue;
                owner?.OnStagePointerRelease(downScreenPos, eventData.position, eventData.pressEventCamera);
            }
        }

        [AddComponentMenu("")]
        private sealed class MainViewTactileButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
        {
            public float PressScale = 0.93f;
            private bool pressed;
            private float animProgress = 1f;
            private float fromScale = 1f;
            private float toScale = 1f;
            private float duration = 0.185f;

            public void OnPointerDown(PointerEventData eventData)
            {
                var selectable = GetComponent<Selectable>();
                if (selectable != null && !selectable.interactable) return;
                pressed = true;
                fromScale = transform.localScale.x;
                toScale = PressScale;
                duration = 0.055f;
                animProgress = 0f;
            }

            public void OnPointerUp(PointerEventData eventData) => Release();
            public void OnPointerExit(PointerEventData eventData) { if (pressed) Release(); }

            private void Release()
            {
                if (!pressed) return;
                pressed = false;
                fromScale = transform.localScale.x;
                toScale = 1f;
                duration = 0.185f;
                animProgress = 0f;
            }

            private void Update()
            {
                if (animProgress >= 1f) return;
                animProgress = Mathf.Min(1f, animProgress + Time.unscaledDeltaTime / Mathf.Max(0.01f, duration));
                float eased = pressed ? EaseOutQuint(animProgress) : EaseOutBackRestrained(animProgress);
                float s = Mathf.LerpUnclamped(fromScale, toScale, eased);
                transform.localScale = new Vector3(s, s, 1f);
            }

            private void OnDisable()
            {
                pressed = false;
                animProgress = 1f;
                transform.localScale = Vector3.one;
            }
        }

        [AddComponentMenu("")]
        private sealed class MainViewSkyBlendGraphic : MaskableGraphic
        {
            public bool HasUnderlyingSkyGraphic;
            private Color fromTop = new Color(22f / 255f, 141f / 255f, 242f / 255f, 1f);
            private Color fromBot = new Color(79f / 255f, 215f / 255f, 251f / 255f, 1f);
            private Color targetTop = new Color(22f / 255f, 141f / 255f, 242f / 255f, 1f);
            private Color targetBot = new Color(79f / 255f, 215f / 255f, 251f / 255f, 1f);
            private float blendAlpha;
            private bool initialized;

            public void TransitionTo(Color nextTop, Color nextBot, bool immediate)
            {
                if (!initialized || immediate)
                {
                    initialized = true;
                    fromTop = targetTop = nextTop;
                    fromBot = targetBot = nextBot;
                    blendAlpha = 0f;
                    SetVerticesDirty();
                    return;
                }

                if (ColorsClose(targetTop, nextTop) && ColorsClose(targetBot, nextBot)) return;

                Color curTop = Color.Lerp(targetTop, fromTop, blendAlpha);
                Color curBot = Color.Lerp(targetBot, fromBot, blendAlpha);
                fromTop = curTop;
                fromBot = curBot;
                targetTop = nextTop;
                targetBot = nextBot;
                blendAlpha = 1f;
                SetVerticesDirty();
            }

            public void Tick(float rawDt)
            {
                if (blendAlpha <= 0f) return;
                blendAlpha *= Mathf.Exp(-5.2f * rawDt);
                if (blendAlpha <= 0.003f) blendAlpha = 0f;
                SetVerticesDirty();
            }

            private static bool ColorsClose(Color a, Color b)
                => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.004f;

            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                if (HasUnderlyingSkyGraphic && blendAlpha <= 0.003f) return;

                Rect rect = rectTransform.rect;
                float split = Mathf.Lerp(rect.yMin, rect.yMax, 0.7f);
                Color drawTop, drawBot;
                if (HasUnderlyingSkyGraphic)
                {
                    drawTop = fromTop;
                    drawBot = fromBot;
                    drawTop.a = blendAlpha;
                    drawBot.a = blendAlpha;
                }
                else
                {
                    drawTop = Color.Lerp(targetTop, fromTop, blendAlpha);
                    drawBot = Color.Lerp(targetBot, fromBot, blendAlpha);
                    drawTop.a = 1f;
                    drawBot.a = 1f;
                }

                AddQuad(vh, rect.xMin, rect.xMax, rect.yMin, split, drawBot, drawTop);
                AddQuad(vh, rect.xMin, rect.xMax, split, rect.yMax, drawTop, drawTop);
            }

            private static void AddQuad(VertexHelper vh, float left, float right, float bottom, float top, Color low, Color high)
            {
                int i = vh.currentVertCount;
                vh.AddVert(new Vector3(left, bottom), low, Vector2.zero);
                vh.AddVert(new Vector3(left, top), high, Vector2.up);
                vh.AddVert(new Vector3(right, top), high, Vector2.one);
                vh.AddVert(new Vector3(right, bottom), low, Vector2.right);
                vh.AddTriangle(i, i + 1, i + 2);
                vh.AddTriangle(i + 2, i + 3, i);
            }
        }

        [AddComponentMenu("")]
        private sealed class MainViewStageUnderlayGraphic : MaskableGraphic
        {
            private MainViewBeadStage owner;
            private Texture2D fxTex;
            private float cellSize = 84f;
            private RotationMainLevelState vState;
            private float spinGlow;

            public override Texture mainTexture => fxTex != null ? fxTex : s_WhiteTexture;

            public void Bind(MainViewBeadStage stage, Texture2D tex)
            {
                owner = stage;
                fxTex = tex;
                raycastTarget = false;
            }

            public void SetFrameState(float cellPx, RotationMainLevelState state, float axisSpinGlow)
            {
                cellSize = cellPx;
                vState = state;
                spinGlow = axisSpinGlow;
                SetVerticesDirty();
            }

            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                if (owner == null) return;

                // 1. Center radial stage halo (UV quadrant Q0: [0..0.5, 0..0.5])
                float haloBase = vState == RotationMainLevelState.Locked ? 0.09f : 0.18f;
                float haloAlpha = Mathf.Clamp01(haloBase + spinGlow * 0.16f);
                float haloRad = cellSize * 5.0f;
                AddUvQuad(vh, 0f, 0f, haloRad * 2f, haloRad * 2f,
                    new Color(1f, 0.992f, 0.949f, haloAlpha),
                    0.01f, 0.01f, 0.49f, 0.49f);

                // 2. Expanding shock rings (UV quadrant Q1: [0.5..1.0, 0..0.5])
                for (int i = 0; i < MaxShockRings; i++)
                {
                    var sr = owner.shockRings[i];
                    if (!sr.Active) continue;
                    float p = Mathf.Clamp01(sr.Elapsed / 0.52f);
                    float ep = EaseOutExpo(p);
                    float radius = Mathf.Max(4f, ep * sr.MaxRadius);
                    float a = 0.54f * (1f - p);
                    if (a > 0.01f)
                    {
                        AddUvQuad(vh, sr.LocalX, sr.LocalY, radius * 2.5f, radius * 2.5f,
                            new Color(1f, 0.98f, 0.91f, a),
                            0.51f, 0.01f, 0.99f, 0.49f);
                    }
                }

                // 2.5. Subtle battle target cell fill fades in smoothly as beads scatter clear
                if (owner.enteringBattle && owner.battleTargetFillAlpha > 0.01f)
                {
                    float gap = Mathf.Max(3.2f, cellSize * 0.055f);
                    float cellDraw = Mathf.Max(8f, cellSize - gap);
                    Color targetFill = new Color(0.047f, 0.094f, 0.188f, 0.18f * owner.battleTargetFillAlpha);
                    for (int i = 0; i < owner.tileCount; i++)
                    {
                        ref StageTile t = ref owner.tiles[i];
                        if (t.IsAxis) continue;
                        float bx = (t.X - owner.stageAxisX) * cellSize;
                        float by = (t.Y - owner.stageAxisY) * cellSize;
                        AddUvQuad(vh, bx, by, cellDraw, cellDraw, targetFill, 0.01f, 0.51f, 0.49f, 0.99f);
                    }
                }

                // 3. Soft tactile bead drop shadows (UV quadrant Q2: [0..0.5, 0.5..1.0])
                Color baseShadow = vState == RotationMainLevelState.Locked
                    ? new Color(0.016f, 0.039f, 0.110f, 0.22f)
                    : new Color(0.031f, 0.086f, 0.227f, 0.18f);

                for (int i = 0; i < owner.tileCount; i++)
                {
                    ref StageTile t = ref owner.tiles[i];
                    if (!t.Visible || t.ColorIndex == -1) continue;
                    float s = t.Size * t.UniformScale;
                    Color sc = baseShadow;
                    sc.a *= t.Alpha;
                    AddUvQuad(vh, t.DrawX - s * t.WaveCrest * 0.03f, t.DrawY - s * (0.085f + t.WaveCrest * 0.085f), s * (1f - t.WaveCrest * 0.04f), s * (1f - t.WaveCrest * 0.04f), sc, 0.01f, 0.51f, 0.49f, 0.99f);
                }
            }
        }

        [AddComponentMenu("")]
        private sealed class MainViewStageOverlayGraphic : MaskableGraphic
        {
            private MainViewBeadStage owner;
            private Texture2D fxTex;
            private float cellSize = 84f;
            private RotationMainLevelState vState;

            public override Texture mainTexture => fxTex != null ? fxTex : s_WhiteTexture;

            public void Bind(MainViewBeadStage stage, Texture2D tex)
            {
                owner = stage;
                fxTex = tex;
                raycastTarget = false;
            }

            public void SetFrameState(float cellPx, RotationMainLevelState state)
            {
                cellSize = cellPx;
                vState = state;
                SetVerticesDirty();
            }

            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                if (owner == null) return;

                for (int i = 0; i < owner.tileCount; i++)
                {
                    ref StageTile t = ref owner.tiles[i];
                    if (!t.Visible) continue;
                    float s = t.Size * t.UniformScale;

                    // Underlying crystal socket when Notch is floating on Current Level
                    if (vState == RotationMainLevelState.Current && t.IsNotch && !owner.hasSwitchAnim && !owner.enteringBattle)
                    {
                        float baseTx = (t.X - owner.stageAxisX) * cellSize;
                        float baseTy = (t.Y - owner.stageAxisY) * cellSize;
                        float distSq = (t.DrawX - baseTx) * (t.DrawX - baseTx) + (t.DrawY - baseTy) * (t.DrawY - baseTy);
                        if (distSq > 9f)
                        {
                            DrawCrystalSlotAccents(vh, baseTx, baseTy, t.Size, t.Alpha, 0f);
                        }
                    }

                    if (t.ColorIndex == -1)
                    {
                        // Current Level Crystal Pegboard Slot: frosted outer frame + tactile inner peg socket ring
                        DrawCrystalSlotAccents(vh, t.DrawX, t.DrawY, s, t.Alpha, t.Bright);
                    }
                    else if (t.ColorIndex == -2)
                    {
                        // Locked Level Smoked Silhouette: cool frosted rim + subtle top specular bevel
                        AddUvQuad(vh, t.DrawX, t.DrawY, s * 1.03f, s * 1.03f,
                            new Color(0.77f, 0.87f, 1f, 0.28f * t.Alpha),
                            0.51f, 0.51f, 0.99f, 0.99f);
                        AddUvQuad(vh, t.DrawX, t.DrawY + s * 0.30f, s * 0.70f, s * 0.11f,
                            new Color(1f, 1f, 1f, 0.11f * t.Alpha),
                            0.08f, 0.58f, 0.42f, 0.92f);
                    }

                    // Blackbody Radiation Cooling Specular Overlay (amber #FFBE3D -> hot cream #FFF9E6)
                    if (t.Bright > 0.018f && t.ColorIndex != -1)
                    {
                        float u = Mathf.Clamp(t.Bright, 0f, 1.25f);
                        float hotMix = SmoothStep(0.32f, 0.90f, u);
                        Color flashCol = Color.Lerp(
                            new Color(1f, 0.76f, 0.26f, 1f),
                            new Color(1f, 0.98f, 0.90f, 1f),
                            hotMix);
                        flashCol.a = Mathf.Min(0.64f, u * 0.54f) * t.Alpha;
                        AddUvQuad(vh, t.DrawX, t.DrawY, s * 0.94f, s * 0.94f, flashCol, 0.01f, 0.51f, 0.49f, 0.99f);
                    }
                }
            }

            private static void DrawCrystalSlotAccents(VertexHelper vh, float x, float y, float s, float alpha, float bright)
            {
                // Outer rounded border (Q3)
                float borderA = Mathf.Clamp01(0.54f + bright * 0.34f) * alpha;
                AddUvQuad(vh, x, y, s * 1.02f, s * 1.02f, new Color(1f, 1f, 1f, borderA), 0.51f, 0.51f, 0.99f, 0.99f);
                // Inner tactile Perler-peg socket ring (Q1)
                float ringSize = s * 0.46f;
                AddUvQuad(vh, x, y, ringSize, ringSize, new Color(1f, 1f, 1f, 0.36f * alpha), 0.51f, 0.01f, 0.99f, 0.49f);
            }
        }

        [AddComponentMenu("")]
        private sealed class MainViewGrooveTrackGraphic : MaskableGraphic
        {
            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                PopulateCapsule(vh, rectTransform.rect, new Color(0.035f, 0.098f, 0.243f, 0.32f));
            }
        }

        [AddComponentMenu("")]
        private sealed class MainViewGrooveFillGraphic : MaskableGraphic
        {
            private static readonly Color LeftCyan = new Color(0.455f, 0.965f, 1.000f, 1f);   // #74F6FF
            private static readonly Color MidLemon = new Color(1.000f, 0.945f, 0.478f, 1f);   // #FFF17A
            private static readonly Color RightGold = new Color(1.000f, 0.808f, 0.349f, 1f);  // #FFCE59
            private float pulseBoost;

            public void SetPulseBoost(float boost)
            {
                if (Mathf.Approximately(pulseBoost, boost)) return;
                pulseBoost = boost;
                SetVerticesDirty();
            }

            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                Rect r = rectTransform.rect;
                PopulateGradientCapsule(vh, r, pulseBoost);
            }

            private static void PopulateGradientCapsule(VertexHelper vh, Rect rect, float boost)
            {
                if (rect.width <= 1f || rect.height <= 1f) return;
                float radius = Mathf.Min(rect.height * 0.5f, rect.width * 0.5f);
                const int cols = 20;
                for (int i = 0; i <= cols; i++)
                {
                    float u = i / (float)cols;
                    float x = Mathf.Lerp(rect.xMin, rect.xMax, u);
                    float dx = 0f;
                    if (x < rect.xMin + radius) dx = (rect.xMin + radius) - x;
                    else if (x > rect.xMax - radius) dx = x - (rect.xMax - radius);
                    float halfH = Mathf.Sqrt(Mathf.Max(0f, radius * radius - dx * dx));

                    Color baseCol = u < 0.62f
                        ? Color.Lerp(LeftCyan, MidLemon, u / 0.62f)
                        : Color.Lerp(MidLemon, RightGold, (u - 0.62f) / 0.38f);
                    if (boost > 0.005f)
                        baseCol = Color.Lerp(baseCol, Color.white, Mathf.Clamp01(boost));

                    Color topCol = Color.Lerp(baseCol, Color.white, 0.22f);
                    vh.AddVert(new Vector3(x, rect.center.y - halfH), baseCol, new Vector2(u, 0f));
                    vh.AddVert(new Vector3(x, rect.center.y + halfH), topCol, new Vector2(u, 1f));

                    if (i > 0)
                    {
                        int b0 = (i - 1) * 2;
                        vh.AddTriangle(b0, b0 + 1, b0 + 3);
                        vh.AddTriangle(b0 + 3, b0 + 2, b0);
                    }
                }
            }
        }

        private static void PopulateCapsule(VertexHelper vh, Rect rect, Color col)
        {
            if (rect.width <= 1f || rect.height <= 1f) return;
            float radius = Mathf.Min(rect.height * 0.5f, rect.width * 0.5f);
            const int cols = 16;
            for (int i = 0; i <= cols; i++)
            {
                float u = i / (float)cols;
                float x = Mathf.Lerp(rect.xMin, rect.xMax, u);
                float dx = 0f;
                if (x < rect.xMin + radius) dx = (rect.xMin + radius) - x;
                else if (x > rect.xMax - radius) dx = x - (rect.xMax - radius);
                float halfH = Mathf.Sqrt(Mathf.Max(0f, radius * radius - dx * dx));

                vh.AddVert(new Vector3(x, rect.center.y - halfH), col, new Vector2(u, 0f));
                vh.AddVert(new Vector3(x, rect.center.y + halfH), col, new Vector2(u, 1f));
                if (i > 0)
                {
                    int b0 = (i - 1) * 2;
                    vh.AddTriangle(b0, b0 + 1, b0 + 3);
                    vh.AddTriangle(b0 + 3, b0 + 2, b0);
                }
            }
        }

        private static void AddUvQuad(
            VertexHelper vh,
            float cx,
            float cy,
            float w,
            float h,
            Color c,
            float u0,
            float v0,
            float u1,
            float v1)
        {
            float hw = w * 0.5f;
            float hh = h * 0.5f;
            int idx = vh.currentVertCount;
            vh.AddVert(new Vector3(cx - hw, cy - hh), c, new Vector2(u0, v0));
            vh.AddVert(new Vector3(cx - hw, cy + hh), c, new Vector2(u0, v1));
            vh.AddVert(new Vector3(cx + hw, cy + hh), c, new Vector2(u1, v1));
            vh.AddVert(new Vector3(cx + hw, cy - hh), c, new Vector2(u1, v0));
            vh.AddTriangle(idx, idx + 1, idx + 2);
            vh.AddTriangle(idx + 2, idx + 3, idx);
        }

        // =====================================================================
        // Preset 40-Level Palette Resource Catalog
        // =====================================================================

#pragma warning disable CS0649
        [Serializable]
        private sealed class PaletteJsonDocument
        {
            public int version;
            public PaletteJsonLevel[] levels;
        }

        [Serializable]
        private sealed class PaletteJsonLevel
        {
            public string id;
            public int num;
            public int sky;
            public RotationCell[] axis;
            public RotationCell[] notch;
            public PaletteJsonCell[] cells;
        }

        [Serializable]
        private struct PaletteJsonCell
        {
            public int x;
            public int y;
            public string color;
        }
#pragma warning restore CS0649

        private sealed class PaletteEntry
        {
            public readonly string Id;
            public readonly int Num;
            public readonly int Sky;
            public readonly RotationCell[] Axis;
            public readonly RotationCell[] Notch;
            public readonly RotationCell[] FallbackCells;
            private readonly int[] fallbackColors;
            private readonly Dictionary<RotationCell, int> colorByCell;

            public PaletteEntry(PaletteJsonLevel src)
            {
                Id = src.id ?? string.Empty;
                Num = src.num;
                Sky = src.sky;
                Axis = src.axis ?? new[] { new RotationCell(0, 0) };
                Notch = src.notch ?? Array.Empty<RotationCell>();
                int len = src.cells != null ? src.cells.Length : 0;
                FallbackCells = new RotationCell[len];
                fallbackColors = new int[len];
                colorByCell = new Dictionary<RotationCell, int>(len);

                for (int i = 0; i < len; i++)
                {
                    var cell = new RotationCell(src.cells[i].x, src.cells[i].y);
                    int cIdx = ParseColorIndex(src.cells[i].color);
                    FallbackCells[i] = cell;
                    fallbackColors[i] = cIdx;
                    colorByCell[cell] = cIdx;
                }
            }

            public int ResolveColorIndex(RotationCell cell)
            {
                if (colorByCell.TryGetValue(cell, out int exact)) return exact;
                if (FallbackCells.Length == 0) return 5;
                int bestDist = int.MaxValue;
                int bestColor = fallbackColors[0];
                for (int i = 0; i < FallbackCells.Length; i++)
                {
                    int dx = cell.x - FallbackCells[i].x;
                    int dy = cell.y - FallbackCells[i].y;
                    int d2 = dx * dx + dy * dy;
                    if (d2 < bestDist)
                    {
                        bestDist = d2;
                        bestColor = fallbackColors[i];
                    }
                }
                return bestColor;
            }

            private static int ParseColorIndex(string suffix)
            {
                for (int i = 0; i < ColorSuffixes.Length; i++)
                    if (string.Equals(ColorSuffixes[i], suffix, StringComparison.Ordinal))
                        return i;
                return 5; // lightblue fallback
            }
        }

        private sealed class PaletteCatalog
        {
            private readonly PaletteEntry[] entries;
            private readonly Dictionary<string, PaletteEntry> byId;

            private PaletteCatalog(PaletteEntry[] entries)
            {
                this.entries = entries;
                byId = new Dictionary<string, PaletteEntry>(entries.Length, StringComparer.Ordinal);
                for (int i = 0; i < entries.Length; i++)
                {
                    if (!string.IsNullOrEmpty(entries[i].Id) && !byId.ContainsKey(entries[i].Id))
                        byId.Add(entries[i].Id, entries[i]);
                }
            }

            public static PaletteCatalog Load()
            {
                var asset = Resources.Load<TextAsset>("Config/RotationMainBeadPalettes");
                if (asset == null || string.IsNullOrWhiteSpace(asset.text))
                    return new PaletteCatalog(Array.Empty<PaletteEntry>());

                var parsed = JsonUtility.FromJson<PaletteJsonDocument>(asset.text);
                if (parsed?.levels == null || parsed.levels.Length == 0)
                    return new PaletteCatalog(Array.Empty<PaletteEntry>());

                var arr = new PaletteEntry[parsed.levels.Length];
                for (int i = 0; i < parsed.levels.Length; i++)
                    arr[i] = new PaletteEntry(parsed.levels[i] ?? new PaletteJsonLevel());
                return new PaletteCatalog(arr);
            }

            public PaletteEntry Get(int index, string levelId)
            {
                if (!string.IsNullOrEmpty(levelId) && byId.TryGetValue(levelId, out var matched))
                    return matched;
                if (entries.Length == 0) return null;
                return entries[Mathf.Clamp(index, 0, entries.Length - 1)];
            }
        }
    }
}
