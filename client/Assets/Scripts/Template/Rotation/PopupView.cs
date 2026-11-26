using System;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Rotation
{
    [DisallowMultipleComponent]
    public sealed class PopupView : MonoBehaviour, IUIViewLifecycle
    {
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text messageText;
        [SerializeField] private TMP_Text primaryText;
        [SerializeField] private TMP_Text secondaryText;
        [SerializeField] private Button primaryButton;
        [SerializeField] private Button secondaryButton;
        [SerializeField] private Button closeButton;

        private const float EnterSpatialSeconds = 0.220f;
        private const float EnterOpacitySeconds = 0.160f;
        private const float CardBaseHeight = 540f;
        private const float CardCenterY = 18f;

        private static Texture2D sharedUiTexture;
        private static Sprite sharedCardSprite;
        private static Sprite sharedPrimaryPillSprite;
        private static Sprite sharedSecondaryPillSprite;
        private static Sprite sharedCloseCircleSprite;

        private TaskCompletionSource<bool> pending;
        private readonly RotationResourceDiagnostics resources = new RotationResourceDiagnostics("UIPrefab/PopupView");
        private RectTransform panelRect;
        private RectTransform bgRect;
        private Image backdropImage;
        private Image bgImage;
        private CanvasGroup panelCanvasGroup;
        private Material cleanTextMaterial;
        private bool styled;
        private bool currentHasSecondary;
        private float lastPanelWidth;
        private bool enterAnimActive;
        private float enterAnimElapsed;

        public Task<bool> WaitForRetryAsync(string message, bool canEditAccount, CancellationToken token)
            => WaitForChoiceAsync("登录失败", message, "重试", canEditAccount ? "返回修改账号" : null, token);

        public async Task<bool> WaitForChoiceAsync(string title, string message, string primary, string secondary, CancellationToken token)
        {
            if (primaryButton == null) throw new InvalidOperationException("PopupView.primaryButton is required to offer retry/continue.");
            resources.Check(titleText, nameof(titleText)); resources.Check(messageText, nameof(messageText));
            resources.Check(primaryText, nameof(primaryText)); resources.Check(secondaryText, nameof(secondaryText));
            resources.Check(secondaryButton, nameof(secondaryButton)); resources.Check(closeButton, nameof(closeButton));
            token.ThrowIfCancellationRequested();
            if (pending != null) throw new InvalidOperationException("PopupView already has a pending choice.");

            bool hasSecondary = !string.IsNullOrEmpty(secondary);
            currentHasSecondary = hasSecondary;

            if (titleText != null) titleText.text = title ?? string.Empty;
            if (messageText != null) messageText.text = message ?? string.Empty;
            if (primaryText != null) primaryText.text = primary ?? string.Empty;
            if (secondaryText != null) secondaryText.text = secondary ?? string.Empty;

            // Ensure primaryButton is ALWAYS active (fixes legacy prefab where Btn1 started inactive).
            primaryButton.gameObject.SetActive(true);
            if (secondaryButton != null) secondaryButton.gameObject.SetActive(hasSecondary);
            if (closeButton != null) closeButton.gameObject.SetActive(hasSecondary);

            ApplyModernStyleOnce();
            ApplyResponsiveLayout(hasSecondary);
            BeginEntranceAnimation();

            var completion = new TaskCompletionSource<bool>();
            pending = completion;
            primaryButton.onClick.AddListener(Retry);
            if (secondaryButton != null) secondaryButton.onClick.AddListener(Edit);
            if (closeButton != null) closeButton.onClick.AddListener(Edit);
            try
            {
                using (token.Register(() => completion.TrySetCanceled())) return await completion.Task;
            }
            finally
            {
                primaryButton.onClick.RemoveListener(Retry);
                if (secondaryButton != null) secondaryButton.onClick.RemoveListener(Edit);
                if (closeButton != null) closeButton.onClick.RemoveListener(Edit);
                pending = null;
            }
        }

        private void ApplyModernStyleOnce()
        {
            if (styled) return;
            styled = true;
            EnsureSharedProceduralSprites();

            backdropImage = GetComponent<Image>();
            if (backdropImage != null)
            {
                backdropImage.sprite = null;
                backdropImage.color = new Color(0.025f, 0.062f, 0.155f, 0.58f);
            }

            panelRect = transform.Find("Panel") as RectTransform;
            if (panelRect != null)
            {
                panelCanvasGroup = panelRect.GetComponent<CanvasGroup>();
                if (panelCanvasGroup == null) panelCanvasGroup = panelRect.gameObject.AddComponent<CanvasGroup>();
                var bgTr = panelRect.Find("Bg") as RectTransform;
                if (bgTr != null)
                {
                    bgRect = bgTr;
                    bgImage = bgTr.GetComponent<Image>();
                    if (bgImage != null)
                    {
                        bgImage.sprite = sharedCardSprite;
                        bgImage.type = Image.Type.Sliced;
                        bgImage.color = Color.white;
                        bgImage.raycastTarget = true;
                    }
                }
            }

            if (titleText != null && titleText.fontSharedMaterial != null && cleanTextMaterial == null)
            {
                ShaderUtilities.GetShaderPropertyIDs();
                cleanTextMaterial = new Material(titleText.fontSharedMaterial)
                {
                    name = "PopupCleanTextSdf",
                    hideFlags = HideFlags.HideAndDontSave
                };
                if (cleanTextMaterial.HasProperty(ShaderUtilities.ID_OutlineWidth))
                    cleanTextMaterial.SetFloat(ShaderUtilities.ID_OutlineWidth, 0f);
                if (cleanTextMaterial.HasProperty(ShaderUtilities.ID_OutlineSoftness))
                    cleanTextMaterial.SetFloat(ShaderUtilities.ID_OutlineSoftness, 0f);
                cleanTextMaterial.DisableKeyword(ShaderUtilities.Keyword_Outline);
                cleanTextMaterial.DisableKeyword(ShaderUtilities.Keyword_Underlay);
            }

            if (titleText != null)
            {
                if (cleanTextMaterial != null) titleText.fontSharedMaterial = cleanTextMaterial;
                titleText.alignment = TextAlignmentOptions.Center;
                titleText.fontStyle = FontStyles.Bold;
                titleText.enableWordWrapping = false;
                titleText.overflowMode = TextOverflowModes.Overflow;
                titleText.enableAutoSizing = true;
                titleText.fontSizeMin = 36f;
                titleText.fontSizeMax = 52f;
                titleText.fontSize = 52f;
                titleText.color = Color.white;
                titleText.raycastTarget = false;
                titleText.UpdateMeshPadding();
            }

            if (messageText != null)
            {
                if (cleanTextMaterial != null) messageText.fontSharedMaterial = cleanTextMaterial;
                messageText.alignment = TextAlignmentOptions.Center;
                messageText.fontStyle = FontStyles.Normal;
                messageText.enableWordWrapping = true;
                messageText.overflowMode = TextOverflowModes.Overflow;
                messageText.enableAutoSizing = true;
                messageText.fontSizeMin = 28f;
                messageText.fontSizeMax = 36f;
                messageText.fontSize = 36f;
                messageText.lineSpacing = 14f;
                messageText.color = new Color(0.91f, 0.96f, 1f, 0.92f);
                messageText.raycastTarget = false;
                messageText.UpdateMeshPadding();
            }

            StylePillButton(primaryButton, primaryText, sharedPrimaryPillSprite, new Color(0.043f, 0.196f, 0.235f, 1f), 0.94f);
            StylePillButton(secondaryButton, secondaryText, sharedSecondaryPillSprite, new Color(0.96f, 0.98f, 1f, 0.96f), 0.94f);

            if (closeButton != null)
            {
                var closeImg = closeButton.GetComponent<Image>();
                if (closeImg != null)
                {
                    closeImg.sprite = sharedCloseCircleSprite;
                    closeImg.type = Image.Type.Simple;
                    closeImg.preserveAspect = true;
                    closeImg.color = Color.white;
                }
                AttachTactile(closeButton.gameObject, 0.88f);
            }
        }

        private void StylePillButton(Button button, TMP_Text label, Sprite sprite, Color labelColor, float pressScale)
        {
            if (button == null) return;
            var img = button.GetComponent<Image>();
            if (img != null)
            {
                img.sprite = sprite;
                img.type = Image.Type.Sliced;
                img.color = Color.white;
            }
            if (label != null)
            {
                if (cleanTextMaterial != null) label.fontSharedMaterial = cleanTextMaterial;
                var rt = label.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.offsetMin = new Vector2(20f, 8f);
                rt.offsetMax = new Vector2(-20f, -8f);
                label.alignment = TextAlignmentOptions.Center;
                label.fontStyle = FontStyles.Bold;
                label.enableWordWrapping = false;
                label.enableAutoSizing = true;
                label.fontSizeMin = 28f;
                label.fontSizeMax = 38f;
                label.fontSize = 38f;
                label.color = labelColor;
                label.raycastTarget = false;
                label.UpdateMeshPadding();
            }
            AttachTactile(button.gameObject, pressScale);
        }

        private void ApplyResponsiveLayout(bool hasSecondary)
        {
            float panelW = panelRect != null && panelRect.rect.width > 100f ? panelRect.rect.width : 1080f;
            lastPanelWidth = panelW;

            float cardW = Mathf.Clamp(panelW - 110f, 740f, 880f);
            float cardH = CardBaseHeight;
            float halfW = cardW * 0.5f;
            float halfH = cardH * 0.5f;

            if (bgRect != null)
            {
                bgRect.anchorMin = bgRect.anchorMax = bgRect.pivot = new Vector2(0.5f, 0.5f);
                bgRect.anchoredPosition = new Vector2(0f, CardCenterY);
                bgRect.sizeDelta = new Vector2(cardW, cardH);
            }

            if (closeButton != null && closeButton.transform is RectTransform closeRect)
            {
                closeRect.anchorMin = closeRect.anchorMax = closeRect.pivot = new Vector2(0.5f, 0.5f);
                closeRect.sizeDelta = new Vector2(76f, 76f);
                closeRect.anchoredPosition = new Vector2(halfW - 60f, CardCenterY + halfH - 60f);
                closeRect.SetAsLastSibling();
            }

            if (titleText != null)
            {
                var tr = titleText.rectTransform;
                tr.anchorMin = tr.anchorMax = tr.pivot = new Vector2(0.5f, 0.5f);
                tr.sizeDelta = new Vector2(cardW - 180f, 76f);
                tr.anchoredPosition = new Vector2(0f, CardCenterY + halfH - 76f);
            }

            if (messageText != null)
            {
                var mr = messageText.rectTransform;
                mr.anchorMin = mr.anchorMax = mr.pivot = new Vector2(0.5f, 0.5f);
                mr.sizeDelta = new Vector2(cardW - 116f, 212f);
                mr.anchoredPosition = new Vector2(0f, CardCenterY + 14f);
            }

            float btnY = CardCenterY - halfH + 92f;
            const float btnH = 104f;
            if (hasSecondary && secondaryButton != null)
            {
                const float gap = 26f;
                float btnW = (cardW - 112f - gap) * 0.5f;
                float offsetX = btnW * 0.5f + gap * 0.5f;

                if (secondaryButton.transform is RectTransform secRect)
                {
                    secRect.anchorMin = secRect.anchorMax = secRect.pivot = new Vector2(0.5f, 0.5f);
                    secRect.sizeDelta = new Vector2(btnW, btnH);
                    secRect.anchoredPosition = new Vector2(-offsetX, btnY);
                }
                if (primaryButton != null && primaryButton.transform is RectTransform priRect)
                {
                    priRect.anchorMin = priRect.anchorMax = priRect.pivot = new Vector2(0.5f, 0.5f);
                    priRect.sizeDelta = new Vector2(btnW, btnH);
                    priRect.anchoredPosition = new Vector2(offsetX, btnY);
                }
            }
            else if (primaryButton != null && primaryButton.transform is RectTransform priRect)
            {
                priRect.anchorMin = priRect.anchorMax = priRect.pivot = new Vector2(0.5f, 0.5f);
                priRect.sizeDelta = new Vector2(Mathf.Min(540f, cardW - 140f), btnH);
                priRect.anchoredPosition = new Vector2(0f, btnY);
            }
        }

        private void BeginEntranceAnimation()
        {
            enterAnimActive = true;
            enterAnimElapsed = 0f;
            ApplyEntranceFrame(0f);
        }

        private void ApplyEntranceFrame(float elapsed)
        {
            float spU = Mathf.Clamp01(elapsed / EnterSpatialSeconds);
            float fxU = Mathf.Clamp01(elapsed / EnterOpacitySeconds);
            float invSp = 1f - spU;
            float spEase = 1f - invSp * invSp * invSp * invSp * invSp; // OutQuint: crisp, zero wobble!
            float invFx = 1f - fxU;
            float fxEase = 1f - invFx * invFx * invFx;

            if (panelRect != null)
            {
                float s = 0.92f + 0.08f * spEase;
                panelRect.localScale = new Vector3(s, s, 1f);
            }
            if (panelCanvasGroup != null)
            {
                panelCanvasGroup.alpha = fxEase;
                panelCanvasGroup.blocksRaycasts = true;
                panelCanvasGroup.interactable = true;
            }
            if (backdropImage != null)
            {
                var c = backdropImage.color;
                c.a = 0.58f * fxEase;
                backdropImage.color = c;
            }
            if (spU >= 1f && fxU >= 1f) enterAnimActive = false;
        }

        private void Update()
        {
            if (enterAnimActive)
            {
                enterAnimElapsed += Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.05f);
                ApplyEntranceFrame(enterAnimElapsed);
            }
            if (styled && panelRect != null && panelRect.rect.width > 100f
                && Mathf.Abs(panelRect.rect.width - lastPanelWidth) > 2f)
            {
                ApplyResponsiveLayout(currentHasSecondary);
            }
        }

        private void Retry()
        {
            if (panelCanvasGroup != null) { panelCanvasGroup.blocksRaycasts = false; panelCanvasGroup.interactable = false; }
            pending?.TrySetResult(true);
        }

        private void Edit()
        {
            if (panelCanvasGroup != null) { panelCanvasGroup.blocksRaycasts = false; panelCanvasGroup.interactable = false; }
            pending?.TrySetResult(false);
        }

        public void Unbind()
        {
            enterAnimActive = false;
            pending?.TrySetCanceled();
        }

        private void OnDestroy()
        {
            Unbind();
            if (cleanTextMaterial != null)
            {
                Destroy(cleanTextMaterial);
                cleanTextMaterial = null;
            }
        }

        // ---------------------------------------------------------------------
        // Static Procedural 9-Sliced Frosted-Glass UI Atlas (Generated Once!)
        // ---------------------------------------------------------------------
        private static void EnsureSharedProceduralSprites()
        {
            if (sharedUiTexture != null && sharedCardSprite != null) return;

            const int size = 128;
            sharedUiTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "PopupModernGlassAtlas",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color32[size * size];

            // Q0 (0..63, 0..63): Frosted Deep Sky-Navy Modal Card (border = 20)
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    float px = x + 0.5f - 32f;
                    float py = y + 0.5f - 32f;
                    float sdf = SdRoundedBox(px, py, 30.5f, 30.5f, 14f);
                    float bodyA = 1f - SmoothStep(-0.6f, 0.6f, sdf);
                    float rimA = (1f - SmoothStep(0.0f, 1.4f, Mathf.Abs(sdf + 1.0f))) * bodyA;
                    float topGloss = Mathf.Clamp01((py + 30f) / 60f);

                    Color col = Color.Lerp(
                        new Color(0.055f, 0.125f, 0.285f, 0.93f),
                        new Color(0.095f, 0.205f, 0.420f, 0.93f),
                        topGloss);
                    col = Color.Lerp(col, new Color(0.86f, 0.94f, 1f, 0.96f), rimA * 0.42f);
                    col.a *= bodyA;
                    pixels[y * size + x] = ToColor32(col);
                }
            }

            // Q1 (64..127, 0..63): Circular Frosted Close Button ("03 外环留隙" + crisp white X)
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    float px = x + 0.5f - 32f;
                    float py = y + 0.5f - 32f;
                    float r = Mathf.Sqrt(px * px + py * py);

                    float outerRing = 1f - SmoothStep(0.6f, 1.3f, Mathf.Abs(r - 28.5f));
                    float innerDisc = 1f - SmoothStep(24.0f, 25.0f, r);
                    float ax = Mathf.Abs(px), ay = Mathf.Abs(py);
                    float d1 = Mathf.Abs(ax - ay) * 0.70710678f;
                    float dCap = Mathf.Max(ax, ay) - 9.2f;
                    float xMask = (1f - SmoothStep(1.4f, 2.2f, d1)) * (1f - SmoothStep(-0.6f, 0.6f, dCap));

                    Color col = new Color(0f, 0f, 0f, 0f);
                    col = BlendOver(col, new Color(1f, 1f, 1f, outerRing * 0.72f));
                    col = BlendOver(col, new Color(0.86f, 0.93f, 1f, innerDisc * 0.18f));
                    col = BlendOver(col, new Color(1f, 1f, 1f, xMask * 0.95f));
                    pixels[y * size + (x + 64)] = ToColor32(col);
                }
            }

            // Q2 (0..63, 64..127): Vibrant Mint-Lime Primary Pill Button (#A6FF52 -> #62E66B)
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    float px = x + 0.5f - 32f;
                    float py = y + 0.5f - 32f;
                    float sdf = SdRoundedBox(px, py, 30.5f, 29.5f, 22f);
                    float bodyA = 1f - SmoothStep(-0.6f, 0.6f, sdf);
                    float gradY = Mathf.Clamp01((py + 29f) / 58f);
                    float topHighlight = (1f - SmoothStep(0f, 1.8f, Mathf.Abs(sdf + 1.5f))) * Mathf.Clamp01((py - 4f) / 22f);

                    Color col = Color.Lerp(
                        new Color(0.384f, 0.902f, 0.420f, 1f),
                        new Color(0.651f, 1.000f, 0.322f, 1f),
                        gradY);
                    col = Color.Lerp(col, new Color(1f, 1f, 0.95f, 1f), topHighlight * 0.45f);
                    col.a = bodyA;
                    pixels[(y + 64) * size + x] = ToColor32(col);
                }
            }

            // Q3 (64..127, 64..127): Frosted Translucent Glass Secondary Pill Button
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    float px = x + 0.5f - 32f;
                    float py = y + 0.5f - 32f;
                    float sdf = SdRoundedBox(px, py, 30.5f, 29.5f, 22f);
                    float bodyA = 1f - SmoothStep(-0.6f, 0.6f, sdf);
                    float rimA = (1f - SmoothStep(0.0f, 1.5f, Mathf.Abs(sdf + 1.1f))) * bodyA;

                    Color col = new Color(1f, 1f, 1f, 0.16f * bodyA);
                    col = BlendOver(col, new Color(1f, 1f, 1f, rimA * 0.44f));
                    pixels[(y + 64) * size + (x + 64)] = ToColor32(col);
                }
            }

            sharedUiTexture.SetPixels32(pixels);
            sharedUiTexture.Apply(false, true);

            sharedCardSprite = Sprite.Create(sharedUiTexture, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(20, 20, 20, 20));
            sharedCloseCircleSprite = Sprite.Create(sharedUiTexture, new Rect(64, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f);
            sharedPrimaryPillSprite = Sprite.Create(sharedUiTexture, new Rect(0, 64, 64, 64), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(26, 20, 26, 20));
            sharedSecondaryPillSprite = Sprite.Create(sharedUiTexture, new Rect(64, 64, 64, 64), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(26, 20, 26, 20));
        }

        private static float SdRoundedBox(float px, float py, float bx, float by, float r)
        {
            float qx = Mathf.Abs(px) - (bx - r);
            float qy = Mathf.Abs(py) - (by - r);
            return Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f))
                + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        private static float SmoothStep(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        private static Color BlendOver(Color dst, Color src)
        {
            float outA = src.a + dst.a * (1f - src.a);
            if (outA <= 0.0001f) return new Color(0f, 0f, 0f, 0f);
            float inv = 1f / outA;
            return new Color(
                (src.r * src.a + dst.r * dst.a * (1f - src.a)) * inv,
                (src.g * src.a + dst.g * dst.a * (1f - src.a)) * inv,
                (src.b * src.a + dst.b * dst.a * (1f - src.a)) * inv,
                outA);
        }

        private static Color32 ToColor32(Color c) => new Color32(
            (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(c.a * 255f), 0, 255));

        private static void AttachTactile(GameObject go, float pressScale)
        {
            var t = go.GetComponent<PopupTactileButton>();
            if (t == null) t = go.AddComponent<PopupTactileButton>();
            t.PressScale = pressScale;
        }

        [AddComponentMenu("")]
        private sealed class PopupTactileButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
        {
            public float PressScale = 0.94f;
            private bool pressed;
            private float fromScale = 1f, toScale = 1f, duration = 0.055f, progress = 1f;

            public void OnPointerDown(PointerEventData eventData)
            {
                pressed = true;
                fromScale = transform.localScale.x;
                toScale = PressScale;
                duration = 0.055f;
                progress = 0f;
            }

            public void OnPointerUp(PointerEventData eventData) => Release();
            public void OnPointerExit(PointerEventData eventData) => Release();

            private void Release()
            {
                if (!pressed) return;
                pressed = false;
                fromScale = transform.localScale.x;
                toScale = 1f;
                duration = 0.185f;
                progress = 0f;
            }

            private void Update()
            {
                if (progress >= 1f) return;
                progress = Mathf.Min(1f, progress + Time.unscaledDeltaTime / Mathf.Max(0.01f, duration));
                float inv = 1f - progress;
                float eased = 1f - inv * inv * inv * inv * inv;
                float s = Mathf.LerpUnclamped(fromScale, toScale, eased);
                transform.localScale = new Vector3(s, s, 1f);
            }

            private void OnDisable()
            {
                pressed = false;
                progress = 1f;
                transform.localScale = Vector3.one;
            }
        }
    }
}
