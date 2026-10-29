using System;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Rotation.Battle
{
    internal readonly struct RotationFluidPalette
    {
        public readonly Color Start;
        public readonly Color Mid;
        public readonly Color End;
        public readonly Color Accent;

        public RotationFluidPalette(uint startHex, uint midHex, uint endHex, uint accentHex)
        {
            Start = FromRgb(startHex);
            Mid = FromRgb(midHex);
            End = FromRgb(endHex);
            Accent = FromRgb(accentHex);
        }

        private static Color FromRgb(uint hex)
        {
            return new Color(
                ((hex >> 16) & 0xFF) / 255f,
                ((hex >> 8) & 0xFF) / 255f,
                (hex & 0xFF) / 255f,
                1f);
        }
    }

    /// <summary>
    /// Renders the original HTML #fluidTransition wavy circle + 12 satellite droplets
    /// with a 3-stop screen-space radial gradient in a single UGUI draw call.
    /// </summary>
    [AddComponentMenu("")]
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class RotationFluidTransitionGraphic : MaskableGraphic
    {
        private const int GradientWidth = 256;
        private const int AngularSteps = 84;
        private const int MainRings = 8;
        private const int DropletRings = 2;
        private const int DropletCount = 12;

        private Texture2D gradientTexture;
        private readonly Color32[] gradientPixels = new Color32[GradientWidth];
        private RotationFluidPalette currentPalette;
        private bool hasPalette;
        private float progress;
        private float phase;
        private Vector2 normalizedOrigin = new Vector2(0.5f, 0.72f);

        public override Texture mainTexture => gradientTexture != null ? gradientTexture : s_WhiteTexture;

        internal void SetPalette(RotationFluidPalette palette)
        {
            currentPalette = palette;
            hasPalette = true;
            RebuildGradientTexture();
            SetMaterialDirty();
            SetVerticesDirty();
        }

        internal void SetState(float k, float wavePhase, Vector2 originNormalized)
        {
            progress = Mathf.Clamp01(k);
            phase = wavePhase;
            normalizedOrigin = originNormalized;
            SetVerticesDirty();
        }

        private void RebuildGradientTexture()
        {
            if (!hasPalette) return;
            if (gradientTexture == null)
            {
                gradientTexture = new Texture2D(GradientWidth, 1, TextureFormat.RGBA32, false)
                {
                    name = "RotationFluidGradient",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave
                };
            }

            for (int i = 0; i < GradientWidth; i++)
            {
                float t = i / (float)(GradientWidth - 1);
                Color c = t <= 0.48f
                    ? Color.Lerp(currentPalette.End, currentPalette.Mid, t / 0.48f)
                    : Color.Lerp(currentPalette.Mid, currentPalette.Start, (t - 0.48f) / 0.52f);
                gradientPixels[i] = c;
            }

            gradientTexture.SetPixels32(gradientPixels);
            gradientTexture.Apply(false, false);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (hasPalette && gradientTexture == null)
                RebuildGradientTexture();
        }

        protected override void OnDestroy()
        {
            if (gradientTexture != null)
            {
                if (Application.isPlaying) Destroy(gradientTexture);
                else DestroyImmediate(gradientTexture);
                gradientTexture = null;
            }
            base.OnDestroy();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (progress <= 0.0001f) return;

            Rect rect = rectTransform.rect;
            float width = Mathf.Max(1f, rect.width);
            float height = Mathf.Max(1f, rect.height);
            float cssPx = Mathf.Min(width, height) / 390f;

            float ox = Mathf.Clamp(normalizedOrigin.x, 0.12f, 0.88f) * width;
            float oy = Mathf.Clamp(normalizedOrigin.y, 0.14f, 0.86f) * height;

            float dxMax = Mathf.Max(ox, width - ox);
            float dyMax = Mathf.Max(oy, height - oy);
            float maxCornerDist = Mathf.Sqrt(dxMax * dxMax + dyMax * dyMax);
            float maxRadius = maxCornerDist * 1.12f;
            float innerGradRadius = maxCornerDist * 0.04f;
            float minRadius = Mathf.Min(width, height) * 0.028f;

            float k = progress;
            float mainRadius = minRadius + (maxRadius - minRadius) * k;
            float mainWaveAmp = (1f - k) * Mathf.Min(20f * cssPx, Mathf.Max(4f * cssPx, mainRadius * 0.06f));

            AddWavyBlob(vh, rect, ox, oy, mainRadius, mainWaveAmp, phase, 0.4f, MainRings, ox, oy, innerGradRadius, maxRadius, cssPx);

            for (int w = 0; w < DropletCount; w++)
            {
                float delay = w * 0.042f;
                float g = Mathf.Clamp01((k - delay) / Mathf.Max(0.18f, 0.76f - delay));
                if (g <= 0.02f || g >= 0.995f) continue;

                float z = 1f - Mathf.Abs(g * 2f - 1f);
                float dropRadius = (18f + (w % 4) * 9f) * cssPx * (0.28f + z * 0.92f);
                float dropAngle = (w / (float)DropletCount) * Mathf.PI * 2f + (w % 2 == 0 ? 0.16f : -0.11f) + phase * 0.15f;
                float dropDist = mainRadius * (0.18f + g * 0.72f) + (w % 3) * 16f * cssPx;
                float dropYOffset = (1f - z) * 5f * cssPx * (w % 2 == 0 ? 1f : -1f);

                float cx = ox + Mathf.Cos(dropAngle) * dropDist;
                float cy = oy + Mathf.Sin(dropAngle) * dropDist + dropYOffset;
                float dropWaveAmp = Mathf.Max(2f * cssPx, dropRadius * 0.14f);

                AddWavyBlob(vh, rect, cx, cy, dropRadius, dropWaveAmp, phase * 1.3f + w * 0.7f, w + 1f, DropletRings, ox, oy, innerGradRadius, maxRadius, cssPx);
            }
        }

        private static void AddWavyBlob(
            VertexHelper vh,
            Rect rect,
            float cx,
            float cy,
            float baseRadius,
            float waveAmp,
            float wavePhase,
            float seed,
            int rings,
            float gradOx,
            float gradOy,
            float innerGradRadius,
            float maxGradRadius,
            float cssPx)
        {
            int centerIndex = vh.currentVertCount;
            AddFluidVert(vh, rect, cx, cy, gradOx, gradOy, innerGradRadius, maxGradRadius);

            int ringStartBase = vh.currentVertCount;
            float minAllowedRadius = 2f * cssPx;

            for (int s = 0; s < AngularSteps; s++)
            {
                float angle = (s / (float)AngularSteps) * Mathf.PI * 2f;
                float wave = Mathf.Sin(angle * 3f + wavePhase) * waveAmp
                    + Mathf.Cos(angle * 5f - wavePhase * 1.35f + seed) * (waveAmp * 0.55f)
                    + Mathf.Sin(angle * 7f + wavePhase * 0.7f - seed * 0.6f) * (waveAmp * 0.25f);
                float outerRadius = Mathf.Max(minAllowedRadius, baseRadius + wave);
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);

                for (int r = 1; r <= rings; r++)
                {
                    float radius = outerRadius * (r / (float)rings);
                    AddFluidVert(vh, rect, cx + cos * radius, cy + sin * radius, gradOx, gradOy, innerGradRadius, maxGradRadius);
                }
            }

            for (int s = 0; s < AngularSteps; s++)
            {
                int nextS = (s + 1) % AngularSteps;
                int sOffset = ringStartBase + s * rings;
                int nextSOffset = ringStartBase + nextS * rings;

                vh.AddTriangle(centerIndex, sOffset, nextSOffset);

                for (int r = 1; r < rings; r++)
                {
                    int i0 = sOffset + r - 1;
                    int i1 = sOffset + r;
                    int j0 = nextSOffset + r - 1;
                    int j1 = nextSOffset + r;

                    vh.AddTriangle(i0, i1, j1);
                    vh.AddTriangle(i0, j1, j0);
                }
            }
        }

        private static void AddFluidVert(
            VertexHelper vh,
            Rect rect,
            float hx,
            float hy,
            float gradOx,
            float gradOy,
            float innerGradRadius,
            float maxGradRadius)
        {
            Vector2 localPos = new Vector2(rect.xMin + hx, rect.yMax - hy);
            float dx = hx - gradOx;
            float dy = hy - gradOy;
            float dist = Mathf.Sqrt(dx * dx + dy * dy);
            float u = Mathf.Clamp01((dist - innerGradRadius) / Mathf.Max(0.001f, maxGradRadius - innerGradRadius));
            vh.AddVert(localPos, Color.white, new Vector2(u, 0.5f));
        }
    }

    /// <summary>
    /// Full-screen level transition overlay replicating the original HTML #fluidTransition.
    /// </summary>
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    public sealed class RotationFluidTransition : MonoBehaviour, IPointerClickHandler
    {
        private const float CoverSeconds = 0.43f;
        private const float HoldSeconds = 0.058f;
        private const float RevealSeconds = 0.44f;
        private const float TitleMorphSeconds = 0.36f;
        private const string SkipHintCopy = "轻触可跳过";

        private static readonly RotationFluidPalette[] StagePalettes =
        {
            new RotationFluidPalette(0x062B62, 0x0C7FD3, 0x35DCFF, 0x8CF2FF),
            new RotationFluidPalette(0x073F50, 0x0BAEA9, 0x6EFFD4, 0xC4FFE9),
            new RotationFluidPalette(0x241655, 0x6638BE, 0xB168FF, 0xE6D4FF),
            new RotationFluidPalette(0x4B1647, 0xB92F77, 0xFF6FB7, 0xFFD0EA),
        };

        private RectTransform rootRect;
        private RotationFluidTransitionGraphic graphic;
        private RectTransform copyRect;
        private CanvasGroup copyGroup;
        private TextMeshProUGUI titleText;
        private TextMeshProUGUI hintText;
        private bool skipRequested;
        private bool playing;

        public static RotationFluidTransition Create(Transform parent)
        {
            var go = new GameObject("FluidTransition", typeof(RectTransform), typeof(CanvasRenderer));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;

            var transition = go.AddComponent<RotationFluidTransition>();
            transition.BuildHierarchy(rect);
            go.SetActive(false);
            return transition;
        }

        private void BuildHierarchy(RectTransform rect)
        {
            rootRect = rect;
            graphic = gameObject.AddComponent<RotationFluidTransitionGraphic>();
            graphic.raycastTarget = true;

            var copyGo = new GameObject("Copy", typeof(RectTransform), typeof(CanvasGroup));
            copyRect = copyGo.GetComponent<RectTransform>();
            copyRect.SetParent(rootRect, false);
            copyRect.anchorMin = new Vector2(0.5f, 0.5f);
            copyRect.anchorMax = new Vector2(0.5f, 0.5f);
            copyRect.pivot = new Vector2(0.5f, 0.5f);
            copyRect.sizeDelta = new Vector2(920f, 240f);
            copyRect.anchoredPosition = Vector2.zero;
            copyGroup = copyGo.GetComponent<CanvasGroup>();
            copyGroup.interactable = false;
            copyGroup.blocksRaycasts = false;
            copyGroup.alpha = 0f;

            var titleGo = new GameObject("Title", typeof(RectTransform));
            var titleRect = titleGo.GetComponent<RectTransform>();
            titleRect.SetParent(copyRect, false);
            titleRect.anchorMin = Vector2.zero;
            titleRect.anchorMax = Vector2.one;
            titleRect.offsetMin = Vector2.zero;
            titleRect.offsetMax = Vector2.zero;

            titleText = titleGo.AddComponent<TextMeshProUGUI>();
            titleText.raycastTarget = false;
            titleText.alignment = TextAlignmentOptions.Center;
            titleText.fontStyle = FontStyles.Bold;
            titleText.enableWordWrapping = false;
            titleText.color = new Color32(0xF7, 0xFD, 0xFF, 0xFF);
            titleText.characterSpacing = 4f;

            var titleShadow = titleGo.AddComponent<Shadow>();
            titleShadow.effectColor = new Color(0f, 7f / 255f, 24f / 255f, 0.36f);
            titleShadow.effectDistance = new Vector2(0f, -10f);

            var hintGo = new GameObject("Hint", typeof(RectTransform));
            var hintRect = hintGo.GetComponent<RectTransform>();
            hintRect.SetParent(rootRect, false);
            hintRect.anchorMin = new Vector2(0.5f, 0f);
            hintRect.anchorMax = new Vector2(0.5f, 0f);
            hintRect.pivot = new Vector2(0.5f, 0f);
            hintRect.sizeDelta = new Vector2(600f, 64f);
            hintRect.anchoredPosition = new Vector2(0f, 68f);

            hintText = hintGo.AddComponent<TextMeshProUGUI>();
            hintText.raycastTarget = false;
            hintText.alignment = TextAlignmentOptions.Center;
            hintText.fontStyle = FontStyles.Bold;
            hintText.enableWordWrapping = false;
            hintText.color = new Color(235f / 255f, 247f / 255f, 1f, 0.72f);
            hintText.characterSpacing = 12f;

            var hintShadow = hintGo.AddComponent<Shadow>();
            hintShadow.effectColor = new Color(2f / 255f, 8f / 255f, 23f / 255f, 0.35f);
            hintShadow.effectDistance = new Vector2(0f, -4f);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (playing) skipRequested = true;
        }

        public async Task PlayAsync(
            int nextStageIndex,
            RectTransform originTarget,
            TMP_FontAsset font,
            Action onSwap,
            CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (rootRect == null) return;

            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            Canvas.ForceUpdateCanvases();

            var palette = StagePalettes[((nextStageIndex % StagePalettes.Length) + StagePalettes.Length) % StagePalettes.Length];
            graphic.SetPalette(palette);

            ConfigureTypography(font, nextStageIndex + 1);
            Vector2 normalizedOrigin = ResolveNormalizedOrigin(originTarget);

            skipRequested = false;
            playing = true;
            bool swapped = false;
            bool morphed = false;
            float morphElapsed = 0f;

            void InvokeSwapOnce()
            {
                if (swapped) return;
                swapped = true;
                onSwap?.Invoke();
            }

            try
            {
                UpdateVisuals(0f, 0f, normalizedOrigin, false, 0f);

                // Phase 1: Cover (0 -> 430ms)
                float elapsed = 0f;
                while (elapsed < CoverSeconds && !skipRequested)
                {
                    await Task.Yield();
                    token.ThrowIfCancellationRequested();
                    float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                    elapsed += dt;
                    float t = Mathf.Clamp01(elapsed / CoverSeconds);
                    float inv = 1f - t;
                    float k = 1f - inv * inv * inv;
                    float wavePhase = t * 4.2f;

                    if (!morphed && k >= 0.66f)
                    {
                        morphed = true;
                        morphElapsed = 0f;
                    }
                    else if (morphed)
                    {
                        morphElapsed += dt;
                    }

                    UpdateVisuals(k, wavePhase, normalizedOrigin, morphed, morphElapsed);
                }

                // Midpoint swap while screen is fully covered
                UpdateVisuals(1f, 4.2f, normalizedOrigin, true, morphElapsed);
                InvokeSwapOnce();

                if (!skipRequested)
                {
                    // Phase 2: Hold (58ms)
                    elapsed = 0f;
                    while (elapsed < HoldSeconds && !skipRequested)
                    {
                        await Task.Yield();
                        token.ThrowIfCancellationRequested();
                        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                        elapsed += dt;
                        morphElapsed += dt;
                        float t = Mathf.Clamp01(elapsed / HoldSeconds);
                        UpdateVisuals(1f, 4.2f + t * 0.4f, normalizedOrigin, true, morphElapsed);
                    }

                    // Phase 3: Reveal (440ms)
                    elapsed = 0f;
                    while (elapsed < RevealSeconds && !skipRequested)
                    {
                        await Task.Yield();
                        token.ThrowIfCancellationRequested();
                        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                        elapsed += dt;
                        morphElapsed += dt;
                        float t = Mathf.Clamp01(elapsed / RevealSeconds);
                        float inv = 1f - t;
                        float k = inv * inv * inv;
                        float wavePhase = 4.6f + t * 4.2f;
                        UpdateVisuals(k, wavePhase, normalizedOrigin, true, morphElapsed);
                    }
                }
            }
            finally
            {
                playing = false;
                skipRequested = false;
                if (this != null && gameObject != null)
                {
                    UpdateVisuals(0f, 0f, normalizedOrigin, false, 0f);
                    gameObject.SetActive(false);
                }
            }
        }

        private void ConfigureTypography(TMP_FontAsset font, int stageNumber)
        {
            Rect r = rootRect.rect;
            float width = r.width > 1f ? r.width : 1080f;
            float height = r.height > 1f ? r.height : 1920f;
            float cssPx = Mathf.Min(width, height) / 390f;

            if (font != null)
            {
                titleText.font = font;
                hintText.font = font;
            }

            string stageTitle = "第 " + stageNumber + " 关";
            titleText.fontSize = Mathf.Clamp(width * 0.088f, 32f * cssPx, 52f * cssPx);
            titleText.text = stageTitle;

            hintText.fontSize = Mathf.Round(11.5f * cssPx);
            hintText.rectTransform.anchoredPosition = new Vector2(0f, 26f * cssPx);
            bool canRenderHint = font == null || font.HasCharacters(SkipHintCopy, out _, true, false);
            hintText.text = canRenderHint ? SkipHintCopy : string.Empty;
            hintText.gameObject.SetActive(canRenderHint);
        }

        private Vector2 ResolveNormalizedOrigin(RectTransform originTarget)
        {
            if (originTarget == null || !originTarget.gameObject.activeInHierarchy)
                return new Vector2(0.5f, 0.72f);

            Rect r = rootRect.rect;
            if (r.width <= 1f || r.height <= 1f)
                return new Vector2(0.5f, 0.72f);

            Vector3 worldCenter = originTarget.TransformPoint(originTarget.rect.center);
            Vector3 localPoint = rootRect.InverseTransformPoint(worldCenter);
            float normX = Mathf.Clamp((localPoint.x - r.xMin) / r.width, 0.12f, 0.88f);
            float normY = Mathf.Clamp((r.yMax - localPoint.y) / r.height, 0.14f, 0.86f);
            return new Vector2(normX, normY);
        }

        private void UpdateVisuals(float k, float wavePhase, Vector2 normalizedOrigin, bool morphed, float morphElapsed)
        {
            graphic.SetState(k, wavePhase, normalizedOrigin);

            Rect r = rootRect.rect;
            float cssPx = Mathf.Min(Mathf.Max(1f, r.width), Mathf.Max(1f, r.height)) / 390f;

            float x = SmoothStep(0.62f, 0.86f, k);
            copyGroup.alpha = x;
            copyRect.anchoredPosition = new Vector2(0f, -(1f - x) * 24f * cssPx);

            float baseScale = 0.96f + x * 0.04f;
            float morphScale = 1f;
            if (morphed)
            {
                float u = Mathf.Clamp01(morphElapsed / TitleMorphSeconds);
                morphScale = u < 0.6f
                    ? Mathf.Lerp(0.92f, 1.03f, u / 0.6f)
                    : Mathf.Lerp(1.03f, 1f, (u - 0.6f) / 0.4f);
            }

            copyRect.localScale = Vector3.one * (baseScale * morphScale);

            if (hintText.gameObject.activeSelf)
            {
                Color c = hintText.color;
                c.a = x * 0.72f;
                hintText.color = c;
            }
        }

        private static float SmoothStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / Mathf.Max(0.0001f, b - a));
            return t * t * (3f - 2f * t);
        }
    }
}
