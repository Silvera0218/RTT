using System;
using TMPro;
using Rotation.Levels;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    /// <summary>Serialized guide overlay; input and progression remain owned by the controller/model.</summary>
    [DisallowMultipleComponent]
    public sealed class RotationTutorialView : MonoBehaviour
    {
        [SerializeField] private TMP_Text stepText, titleText, copyText;
        [SerializeField] private Image retryTipBackground;
        [SerializeField] private Button nextButton;
        [SerializeField] private RectTransform dropGuideA, blockGuide, fingerGuide;
        [SerializeField] private RectTransform swipeLeftGuide, swipeRightGuide, swipeDownGuide;
        // One control ring follows the active button, with separate sizing for movement and drop controls.
        [SerializeField, Min(.01f)] private float moveGuideScale = 236.4564f / 188.1f;
        [SerializeField, Min(.01f)] private float dropGuideScale = 204f / 168f;
        // Match the white ring centerlines, including each authored sprite's transparent padding:
        // item_ring_background: 248/256; tutorial_action_guide: 168/204.
        [SerializeField, Min(.01f)] private float itemGuideScale = (248f / 256f) / (168f / 204f);
        [SerializeField, Min(1f)] private float coachFingerSize = 92f;
        // Normalized sprite point at the tip of the authored pointing finger (bottom-left origin).
        [SerializeField] private Vector2 fingerTip = new Vector2(.06f, .96f);
        [SerializeField] private GameObject[] normalHud;
        private RectTransform guideTarget;
        private Image guideTargetImage;
        private RotationBattleController controller;
        private Canvas boardCanvas;
        private GuideProjection leftProjection, rightProjection, downProjection;
        private GuideProjection activeProjection;
        private int fingerAnimationFrame = -1;

        // Cached hierarchy and projection inputs. Shape contents are compared because rotations
        // mutate the model array in place. No allocations occur on the refresh path.
        private sealed class GuideProjection
        {
            public readonly RectTransform Arrow, Parent;
            public readonly Canvas Canvas;
            private readonly RotationCell[] shape = new RotationCell[RotationShapes.MaxPieceCells];
            private int shapeCount, x, y, screenWidth, screenHeight;
            private float offset;
            private Vector3 origin, horizontal, vertical;
            private Matrix4x4 parentMatrix, sourceMatrix, targetMatrix;
            private Rect parentRect, sourceViewport, targetViewport;
            private Camera sourceCamera, targetCamera;
            public bool Valid;

            public GuideProjection(RectTransform arrow)
            {
                Arrow = arrow;
                Parent = (RectTransform)arrow.parent;
                Canvas = arrow.GetComponentInParent<Canvas>().rootCanvas;
            }

            public bool Refresh(BoardPresenter board, RotationPiece piece, float activeOffsetY, Camera source, Camera target)
            {
                Vector3 o = board.CellWorldPosition(0, 0), h = board.CellWorldPosition(1, 0), v = board.CellWorldPosition(0, 1);
                Matrix4x4 parent = Parent.worldToLocalMatrix;
                Matrix4x4 sm = source != null ? source.projectionMatrix * source.worldToCameraMatrix : Matrix4x4.identity;
                Matrix4x4 tm = target != null ? target.projectionMatrix * target.worldToCameraMatrix : Matrix4x4.identity;
                Rect sv = source != null ? source.pixelRect : default, tv = target != null ? target.pixelRect : default;
                bool changed = !Valid || x != piece.x || y != piece.y || offset != activeOffsetY
                    || !origin.Equals(o) || !horizontal.Equals(h) || !vertical.Equals(v)
                    || !parentMatrix.Equals(parent) || !parentRect.Equals(Parent.rect)
                    || sourceCamera != source || targetCamera != target || !sourceMatrix.Equals(sm) || !targetMatrix.Equals(tm)
                    || !sourceViewport.Equals(sv) || !targetViewport.Equals(tv)
                    || screenWidth != Screen.width || screenHeight != Screen.height || shapeCount != piece.shape.Length;
                for (int i = 0; !changed && i < shapeCount; i++) changed = !shape[i].Equals(piece.shape[i]);
                if (!changed) return false;
                x = piece.x; y = piece.y; offset = activeOffsetY; origin = o; horizontal = h; vertical = v;
                parentMatrix = parent; parentRect = Parent.rect; sourceMatrix = sm; targetMatrix = tm;
                sourceCamera = source; targetCamera = target; sourceViewport = sv; targetViewport = tv;
                screenWidth = Screen.width; screenHeight = Screen.height; shapeCount = piece.shape.Length;
                Array.Copy(piece.shape, shape, shapeCount);
                Valid = true;
                return true;
            }
        }
        private int renderedStep = -1, renderedRetries = -1;
        private RotationOnboardingCoach renderedCoach;
        private string renderedDebutBanner;
        private RectTransform coachButtonTarget;
        private bool tipDefaultsCaptured;
        private bool floatingTipVisualsApplied;
        private Vector2 bannerMin, bannerMax, bannerPos, bannerSize, copyMin, copyMax, copyPos, copySize;
        private Vector3 bannerScale = Vector3.one, copyScale = Vector3.one;
        private bool copyAutoSize, copyWordWrap;
        private float copyFontSize, copyMinSize, copyMaxSize;
        private FontStyles copyFontStyle;
        private Material copyDefaultMaterial, tipTextMaterial;
        private RotationFloatingTipGraphic floatingScrim;
        private float lastTipParentWidth = -1f;
        private bool pendingTipRefit;
        private float coachTipStartedAt = -1f;
        private bool completionRetry;
        private const float FingerSlideSeconds = .9f, FingerPauseSeconds = .2f;
        private const float FingerFadeInSeconds = .15f, FingerFadeOutSeconds = .18f;
        private const float TipHeight = 74f;
        private const float CoachTipAnchorY = .842f;
        private const float CoachTipEnterSeconds = .26f;
        private const float RetryTipEnterSeconds = .16f;
        private RectTransform fingerArrow;
        private Image fingerImage;
        private Color fingerColor;
        private Image controlGuideImage;
        private Color controlGuideColor;
        private int coachAnimationFrame = -1;
        private Vector2 fingerStart, fingerEnd;
        private float fingerAnimationStartedAt;
        private const float RetryTipSeconds = 1.3f;
        private float retryTipStartedAt = -1;
        private Color retryTipBackgroundColor;
        public TMP_FontAsset UIFont => titleText != null ? titleText.font : null;

        public void ValidateBindings()
        {
            if (stepText == null || titleText == null || copyText == null || retryTipBackground == null || nextButton == null
                || dropGuideA == null || blockGuide == null || fingerGuide == null
                || swipeLeftGuide == null || swipeRightGuide == null || swipeDownGuide == null
                || !ValidScale(moveGuideScale) || !ValidScale(dropGuideScale)
                || !ValidScale(itemGuideScale) || !ValidScale(coachFingerSize)
                || normalHud == null || normalHud.Length == 0 || Array.Exists(normalHud, h => h == null || h == gameObject))
                throw new InvalidOperationException("Tutorial overlay serialized bindings are missing.");
            if (stepText.raycastTarget || titleText.raycastTarget || copyText.raycastTarget || retryTipBackground.raycastTarget
                || nextButton.targetGraphic == null || !nextButton.targetGraphic.raycastTarget)
                throw new InvalidOperationException("Tutorial copy must pass input through; exit buttons require raycast targets.");
            ValidateGuide(dropGuideA);
            ValidateGuide(blockGuide); ValidateGuide(fingerGuide);
            ValidateGuide(swipeLeftGuide); ValidateGuide(swipeRightGuide); ValidateGuide(swipeDownGuide);
        }
        private static bool ValidScale(float value) => value > 0 && !float.IsNaN(value) && !float.IsInfinity(value);
        private void ValidateGuide(RectTransform guide)
        {
            var image = guide.GetComponent<Image>();
            if (!guide.IsChildOf(transform) || image == null || image.sprite == null || image.raycastTarget
                || guide.GetComponent<UnityEngine.UI.Selectable>() != null)
                throw new InvalidOperationException("Tutorial guides require authored non-interactive sprite Images.");
        }
        public void Bind(RotationBattleController owner, Canvas sourceCanvas)
        {
            ValidateBindings(); Unbind(); controller = owner;
            CaptureTipDefaultsIfNeeded();
            boardCanvas = sourceCanvas != null ? sourceCanvas.rootCanvas : null;
            if (owner.IsTutorial)
            {
                leftProjection = new GuideProjection(swipeLeftGuide);
                rightProjection = new GuideProjection(swipeRightGuide);
                downProjection = new GuideProjection(swipeDownGuide);
            }
            fingerImage = fingerGuide.GetComponent<Image>();
            fingerColor = fingerImage.color;
            controlGuideImage = dropGuideA.GetComponent<Image>();
            controlGuideColor = controlGuideImage.color;
            stepText.text = copyText.text = titleText.text = string.Empty;
            SetVisible(stepText.gameObject, false); SetVisible(copyText.gameObject, false);
            SetVisible(titleText.gameObject, false);
            dropGuideA.anchorMin = dropGuideA.anchorMax = new Vector2(.5f, .5f);
            dropGuideA.localScale = Vector3.one;
            nextButton.onClick.AddListener(Complete);
            HideGuides(); SetVisible(nextButton.gameObject, false); completionRetry = false;
            foreach (var hud in normalHud) SetVisible(hud, !owner.IsTutorial);
            renderedStep = renderedRetries = -1;
            renderedCoach = RotationOnboardingCoach.None;
            renderedDebutBanner = null;
            coachButtonTarget = null;
            coachTipStartedAt = -1f;
            pendingTipRefit = false;
            SetVisible(gameObject, owner.IsTutorial);
        }
        public void Render(RotationBattleSimulation model, bool resolving, BoardPresenter board,
            RotationBattleCommandButton[] commands, float activeOffsetY, RotationItemSlot[] itemSlots)
        {
            if (controller == null) return;
            if (!model.IsTutorial)
            {
                RenderFormalOnboarding(model, resolving, commands, itemSlots);
                return;
            }
            bool visible = !controller.Paused;
            SetVisible(gameObject, visible);
            if (!visible) return;
            // The model has already settled. Present its new instruction only after the corresponding motion finishes.
            int step = resolving ? model.TutorialStep == RotationTutorialStep.Done ? 3 : 1
                : model.TutorialStep == RotationTutorialStep.Rotate ? 0 : model.TutorialStep == RotationTutorialStep.Fill ? 2 : 4;
            if (renderedStep != step || renderedRetries != model.TutorialRetries)
            {
                ResetFingerAnimation();
                // Action steps are taught by the button/finger and swipe stickers together.
                titleText.text = step == 1 ? "旋转" : step == 2 ? "将虚线区域填满即可消除" : step == 3 ? "消除" : step == 4 ? "开始闯关" : string.Empty;
                SetVisible(titleText.gameObject, titleText.text.Length > 0);
                renderedStep = step; renderedRetries = model.TutorialRetries;
            }
            SetVisible(nextButton.gameObject, step == 4 && completionRetry);
            if (nextButton.interactable != controller.CanCompleteTutorial) nextButton.interactable = controller.CanCompleteTutorial;
            bool guide = (step == 0 || step == 2) && !controller.HasPendingMotion && model.Status == RotationRunStatus.Playing;
            var piece = model.PresentationState.current;
            if (!guide || piece == null || piece.shape == null || piece.shape.Length == 0) { HideGuides(); return; }
            bool first = model.TutorialStep == RotationTutorialStep.Rotate;
            // Transform both footprint edges into the guide's local axes; do not assume uniform Canvas scale.
            Fit(blockGuide, board.CellWorldPosition(first ? .5f : -1.5f, .5f),
                board.CellWorldPosition(first ? 2.5f : .5f, .5f), board.CellWorldPosition(first ? .5f : -1.5f, 2.5f), Vector2.zero);
            SetVisible(blockGuide.gameObject, true);
            var command = model.TutorialGuideCommand;
            ShowSwipeGuide(command, board, piece, activeOffsetY);
            foreach (var button in commands)
            {
                if (button == null || button.Command != command || !button.gameObject.activeInHierarchy) continue;
                var rect = (RectTransform)button.transform;
                FitControlGuide(rect, command == RotationBattleCommand.HardDrop ? dropGuideScale : moveGuideScale);
                SetVisible(dropGuideA.gameObject, true);
                return;
            }
            // A missing/inactive target must not leave the previous instruction pointing at another button.
            SetVisible(dropGuideA.gameObject, false);
        }
        private void RenderFormalOnboarding(RotationBattleSimulation model, bool resolving,
            RotationBattleCommandButton[] commands, RotationItemSlot[] itemSlots)
        {
            if (controller.Paused || model.Status != RotationRunStatus.Playing)
            {
                coachButtonTarget = null;
                renderedCoach = RotationOnboardingCoach.None;
                renderedDebutBanner = null;
                HideCoachTip();
                HideGuides();
                SetVisible(gameObject, false);
                return;
            }
            if (!model.IsOnboardingProtected)
            {
                coachButtonTarget = null;
                renderedCoach = RotationOnboardingCoach.None;
                string debut = resolving || controller.HasPendingMotion || retryTipStartedAt >= 0 ? string.Empty : model.DebutBannerMessage;
                if (string.IsNullOrEmpty(debut))
                {
                    renderedDebutBanner = null;
                    HideCoachTip();
                    HideGuides();
                    SetVisible(gameObject, false);
                    return;
                }
                SetVisible(gameObject, true);
                SetVisible(titleText.gameObject, false);
                SetVisible(stepText.gameObject, false);
                SetVisible(nextButton.gameObject, false);
                HideGuides();
                if (renderedDebutBanner != debut || !copyText.gameObject.activeSelf)
                {
                    EnsureFloatingTipVisuals(CoachTipAnchorY, 26f, 36f);
                    copyText.text = debut;
                    copyText.color = Color.white;
                    retryTipBackground.transform.SetAsLastSibling();
                    copyText.transform.SetAsLastSibling();
                    SetVisible(retryTipBackground.gameObject, true);
                    SetVisible(copyText.gameObject, true);
                    FitFloatingScrimToText();
                    pendingTipRefit = true;
                    coachTipStartedAt = Time.unscaledTime;
                    ApplyCoachTipAnimation();
                    renderedDebutBanner = debut;
                }
                return;
            }
            renderedDebutBanner = null;

            var coach = resolving || controller.HasPendingMotion
                ? RotationOnboardingCoach.None : model.ActiveOnboardingCoach;
            if (coach == RotationOnboardingCoach.None && retryTipStartedAt < 0)
            {
                coachButtonTarget = null;
                renderedCoach = RotationOnboardingCoach.None;
            renderedDebutBanner = null;
                HideCoachTip();
                HideGuides();
                SetVisible(gameObject, false);
                return;
            }

            SetVisible(gameObject, true);
            SetVisible(titleText.gameObject, false);
            SetVisible(stepText.gameObject, false);
            SetVisible(nextButton.gameObject, false);
            SetVisible(blockGuide.gameObject, false);
            SetVisible(swipeLeftGuide.gameObject, false);
            SetVisible(swipeRightGuide.gameObject, false);
            SetVisible(swipeDownGuide.gameObject, false);

            if (retryTipStartedAt < 0)
            {
                string message = CoachMessage(coach);
                if (!string.IsNullOrEmpty(message))
                {
                    if (renderedCoach != coach || !copyText.gameObject.activeSelf)
                    {
                        EnsureFloatingTipVisuals(CoachTipAnchorY, 28f, 38f);
                        copyText.text = message;
                        copyText.color = Color.white;
                        retryTipBackground.transform.SetAsLastSibling();
                        copyText.transform.SetAsLastSibling();
                        SetVisible(retryTipBackground.gameObject, true);
                        SetVisible(copyText.gameObject, true);
                        FitFloatingScrimToText();
                        pendingTipRefit = true;
                        coachTipStartedAt = Time.unscaledTime;
                        ApplyCoachTipAnimation();
                    }
                }
                else
                {
                    HideCoachTip();
                }
            }
            renderedCoach = coach;

            RectTransform targetButton = ResolveCoachTarget(coach, commands, itemSlots);
            if (coachButtonTarget != targetButton) coachAnimationFrame = -1;
            coachButtonTarget = targetButton;
            if (targetButton != null && targetButton.gameObject.activeInHierarchy)
            {
                FitControlGuide(targetButton, coach == RotationOnboardingCoach.RotatePiece ? dropGuideScale : itemGuideScale);
                SetVisible(dropGuideA.gameObject, true);
                // Mirror the hand toward the right-side control from inside the screen.
                fingerGuide.localScale = new Vector3(-1f, 1f, 1f);
                SetSizeDelta(fingerGuide, Vector2.one * coachFingerSize);
                if (fingerImage != null) fingerImage.color = fingerColor;
                fingerGuide.SetAsLastSibling();
                SetVisible(fingerGuide.gameObject, true);
                ApplyCoachFingerTap();
            }
            else
            {
                SetVisible(dropGuideA.gameObject, false);
                SetVisible(fingerGuide.gameObject, false);
            }
        }

        private static string CoachMessage(RotationOnboardingCoach coach)
        {
            switch (coach)
            {
                case RotationOnboardingCoach.RotatePiece: return "点右侧 <color=#FFE36E>旋转键</color> 或轻点屏幕，调整方向";
                case RotationOnboardingCoach.AlignBestSpot: return "左右对准 <color=#7CF9E2>闪烁框</color>，点 <color=#FFE36E>快降</color> 放置";
                case RotationOnboardingCoach.TorqueTurn: return "落到右侧 <color=#FFE36E>闪烁框</color>，压动转盘旋转！";
                case RotationOnboardingCoach.UseBomb: return "点右侧 <color=#FFE36E>炸弹</color>，一键清空最多同色块！";
                case RotationOnboardingCoach.UseTrim: return "框外多余块，点 <color=#7CF9E2>铲除</color> 一键清光！";
                case RotationOnboardingCoach.UseSpread: return "点 <color=#7CF9E2>补充</color>，沿外围扩充一整圈方块！";
                default: return string.Empty;
            }
        }

        private void CaptureTipDefaultsIfNeeded()
        {
            if (tipDefaultsCaptured) return;
            tipDefaultsCaptured = true;
            retryTipBackgroundColor = retryTipBackground.color;
            var banner = retryTipBackground.rectTransform;
            var copy = copyText.rectTransform;
            bannerMin = banner.anchorMin; bannerMax = banner.anchorMax;
            bannerPos = banner.anchoredPosition; bannerSize = banner.sizeDelta; bannerScale = banner.localScale;
            copyMin = copy.anchorMin; copyMax = copy.anchorMax;
            copyPos = copy.anchoredPosition; copySize = copy.sizeDelta; copyScale = copy.localScale;
            copyFontSize = copyText.fontSize; copyAutoSize = copyText.enableAutoSizing;
            copyMinSize = copyText.fontSizeMin; copyMaxSize = copyText.fontSizeMax;
            copyFontStyle = copyText.fontStyle; copyWordWrap = copyText.enableWordWrapping;
            copyDefaultMaterial = copyText.fontSharedMaterial;
        }

        private Material EnsureFloatingTipTextMaterial()
        {
            if (tipTextMaterial != null) return tipTextMaterial;
            Material sourceMat = copyDefaultMaterial != null ? copyDefaultMaterial
                : copyText != null ? copyText.fontSharedMaterial : null;
            if (sourceMat == null) return null;
            tipTextMaterial = new Material(sourceMat)
            {
                name = "RotationFloatingTipGlowSdf",
                hideFlags = HideFlags.DontSave
            };
            tipTextMaterial.SetFloat(ShaderUtilities.ID_OutlineWidth, 0f);
            tipTextMaterial.SetFloat(ShaderUtilities.ID_OutlineSoftness, 0f);
            tipTextMaterial.EnableKeyword(ShaderUtilities.Keyword_Underlay);
            tipTextMaterial.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(.016f, .133f, .329f, .72f));
            tipTextMaterial.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
            tipTextMaterial.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -.32f);
            tipTextMaterial.SetFloat(ShaderUtilities.ID_UnderlayDilate, .10f);
            tipTextMaterial.SetFloat(ShaderUtilities.ID_UnderlaySoftness, .34f);
            return tipTextMaterial;
        }

        private void EnsureFloatingTipVisuals(float anchorY, float minFontSize, float maxFontSize)
        {
            CaptureTipDefaultsIfNeeded();
            floatingTipVisualsApplied = true;

            // Hide the raw solid rectangle while keeping retryTipBackground as the layout/visibility host.
            retryTipBackground.color = new Color(1f, 1f, 1f, 0f);
            if (floatingScrim == null)
            {
                floatingScrim = retryTipBackground.GetComponentInChildren<RotationFloatingTipGraphic>(true);
                if (floatingScrim == null)
                {
                    var node = new GameObject("FloatingTipScrim", typeof(RectTransform), typeof(CanvasRenderer));
                    node.layer = retryTipBackground.gameObject.layer;
                    var rect = (RectTransform)node.transform;
                    rect.SetParent(retryTipBackground.transform, false);
                    rect.anchorMin = Vector2.zero;
                    rect.anchorMax = Vector2.one;
                    rect.offsetMin = rect.offsetMax = Vector2.zero;
                    rect.localScale = Vector3.one;
                    floatingScrim = node.AddComponent<RotationFloatingTipGraphic>();
                    floatingScrim.raycastTarget = false;
                }
            }
            floatingScrim.color = Color.white;
            SetVisible(floatingScrim.gameObject, true);

            var banner = retryTipBackground.rectTransform;
            banner.anchorMin = banner.anchorMax = new Vector2(.5f, anchorY);
            banner.pivot = new Vector2(.5f, .5f);

            var copy = copyText.rectTransform;
            copy.anchorMin = new Vector2(.06f, anchorY);
            copy.anchorMax = new Vector2(.94f, anchorY);
            copy.pivot = new Vector2(.5f, .5f);
            copy.sizeDelta = new Vector2(0f, TipHeight);

            copyText.richText = true;
            copyText.overrideColorTags = false;
            copyText.fontStyle = FontStyles.Bold;
            copyText.enableWordWrapping = false;
            copyText.enableAutoSizing = true;
            copyText.fontSizeMin = minFontSize;
            copyText.fontSizeMax = maxFontSize;
            copyText.alignment = TextAlignmentOptions.Center;
            var glowMat = EnsureFloatingTipTextMaterial();
            if (glowMat != null && copyText.fontSharedMaterial != glowMat)
            {
                copyText.fontSharedMaterial = glowMat;
                copyText.UpdateMeshPadding();
            }
        }

        private void FitFloatingScrimToText()
        {
            if (copyText == null || retryTipBackground == null) return;
            float parentWidth = retryTipBackground.rectTransform.parent is RectTransform pr && pr.rect.width > 100f
                ? pr.rect.width : 1080f;
            lastTipParentWidth = parentWidth;
            copyText.ForceMeshUpdate(false, false);
            float maxTextWidth = copyText.rectTransform.rect.width;
            if (maxTextWidth <= 1f) maxTextWidth = parentWidth * .88f;
            float textWidth = copyText.renderedWidth;
            if (textWidth <= 1f || float.IsNaN(textWidth) || float.IsInfinity(textWidth))
                textWidth = copyText.GetPreferredValues(copyText.text).x;
            textWidth = Mathf.Clamp(textWidth, 120f, maxTextWidth);
            float scrimWidth = Mathf.Clamp(textWidth + 280f, 400f, parentWidth * .96f);
            SetSizeDelta(retryTipBackground.rectTransform, new Vector2(scrimWidth, TipHeight));
            floatingScrim?.SetTextWidth(textWidth);
        }

        private void ApplyTipTransform(float yOffset, float scale)
        {
            var pos = new Vector2(0f, yOffset);
            var s = new Vector3(scale, scale, 1f);
            if (retryTipBackground != null)
            {
                var br = retryTipBackground.rectTransform;
                if (!br.anchoredPosition.Equals(pos)) br.anchoredPosition = pos;
                if (!br.localScale.Equals(s)) br.localScale = s;
            }
            if (copyText != null)
            {
                var cr = copyText.rectTransform;
                if (!cr.anchoredPosition.Equals(pos)) cr.anchoredPosition = pos;
                if (!cr.localScale.Equals(s)) cr.localScale = s;
            }
        }

        private void ApplyCoachTipAnimation()
        {
            if (coachTipStartedAt < 0f || retryTipStartedAt >= 0f) return;
            if (copyText == null || !copyText.gameObject.activeInHierarchy) return;
            float elapsed = Mathf.Max(0f, Time.unscaledTime - coachTipStartedAt);
            float alpha, yOffset, scale;
            if (elapsed < CoachTipEnterSeconds)
            {
                float t = elapsed / CoachTipEnterSeconds;
                float inv = 1f - t;
                float ease = 1f - inv * inv * inv;
                alpha = ease;
                yOffset = Mathf.Lerp(-12f, 0f, ease);
                scale = Mathf.Lerp(.95f, 1f, ease);
            }
            else
            {
                float idle = elapsed - CoachTipEnterSeconds;
                alpha = 1f;
                yOffset = Mathf.Sin(idle * 2.4f) * 3.5f;
                scale = 1f;
            }
            float sparkPulse = .80f + .20f * Mathf.Sin(elapsed * 3.2f);
            if (!Mathf.Approximately(copyText.alpha, alpha)) copyText.alpha = alpha;
            floatingScrim?.SetVisualState(alpha, sparkPulse);
            ApplyTipTransform(yOffset, scale);
        }

        private void HideCoachTip()
        {
            coachTipStartedAt = -1f;
            pendingTipRefit = false;
            if (retryTipStartedAt >= 0f) return;
            if (copyText != null) { SetVisible(copyText.gameObject, false); copyText.alpha = 1f; }
            if (retryTipBackground != null) SetVisible(retryTipBackground.gameObject, false);
            floatingScrim?.SetVisualState(1f, 1f);
            ApplyTipTransform(0f, 1f);
        }

        private static RectTransform ResolveCoachTarget(RotationOnboardingCoach coach,
            RotationBattleCommandButton[] commands, RotationItemSlot[] itemSlots)
        {
            if (coach == RotationOnboardingCoach.RotatePiece && commands != null)
            {
                foreach (var button in commands)
                    if (button != null && button.Command == RotationBattleCommand.Rotate && button.gameObject.activeInHierarchy)
                        return (RectTransform)button.transform;
            }
            if (itemSlots != null)
            {
                int slot = coach == RotationOnboardingCoach.UseTrim ? 0
                    : coach == RotationOnboardingCoach.UseBomb ? 1
                    : coach == RotationOnboardingCoach.UseSpread ? 2 : -1;
                if (slot >= 0 && slot < itemSlots.Length && itemSlots[slot] != null && itemSlots[slot].gameObject.activeInHierarchy)
                    return itemSlots[slot].GuideTarget;
            }
            return null;
        }

        private void ApplyCoachFingerTap()
        {
            if (coachButtonTarget == null || !coachButtonTarget.gameObject.activeInHierarchy) return;
            if (coachAnimationFrame == Time.frameCount) return;
            coachAnimationFrame = Time.frameCount;
            float wave = .5f + .5f * Mathf.Sin(Time.unscaledTime * 3.2f);
            // Point at the upper-left rim. The palm stays left of the icon and its label.
            Rect bounds = coachButtonTarget.rect;
            Vector2 touch = bounds.center + Vector2.Scale(bounds.size, new Vector2(-.48f, .25f));
            Vector3 offset = coachButtonTarget.TransformVector(new Vector3(-3f, 3f, 0f) * wave);
            var tip = Vector2.Scale(fingerTip - fingerGuide.pivot, fingerGuide.rect.size);
            SetPosition(fingerGuide, coachButtonTarget.TransformPoint(touch) + offset - fingerGuide.TransformVector(tip));
            // Only opacity breathes: the circle must stay concentric and keep a fixed diameter.
            var color = controlGuideColor;
            color.a *= .45f + .2f * wave;
            if (!controlGuideImage.color.Equals(color)) controlGuideImage.color = color;
        }

        private void ShowSwipeGuide(RotationBattleCommand command, BoardPresenter board, RotationPiece piece, float activeOffsetY)
        {
            bool down = command == RotationBattleCommand.HardDrop;
            bool right = command == RotationBattleCommand.Right;
            var projection = down ? downProjection : right ? rightProjection : leftProjection;
            var arrow = projection.Arrow;
            bool switched = fingerArrow != arrow;
            if (switched)
            {
                ResetFingerAnimation();
                SetVisible(swipeLeftGuide.gameObject, arrow == swipeLeftGuide);
                SetVisible(swipeRightGuide.gameObject, arrow == swipeRightGuide);
                SetVisible(swipeDownGuide.gameObject, arrow == swipeDownGuide);
                fingerArrow = arrow;
                fingerAnimationStartedAt = Time.unscaledTime;
                fingerStart = down ? new Vector2(.5f, .88f) : new Vector2(right ? .12f : .88f, .15f);
                fingerEnd = down ? new Vector2(.5f, .12f) : new Vector2(right ? .88f : .12f, .15f);
                fingerGuide.localScale = new Vector3(!down && !right ? -1 : 1, 1, 1);
                fingerGuide.SetAsLastSibling();
                SetVisible(fingerGuide.gameObject, true);
                projection.Valid = false;
            }
            activeProjection = projection;
            var parent = projection.Parent;
            var sourceCamera = CanvasCamera(boardCanvas);
            var targetCamera = CanvasCamera(projection.Canvas);
            if (!projection.Refresh(board, piece, activeOffsetY, sourceCamera, targetCamera)) return;
            Vector2 Project(float x, float y)
            {
                var screen = RectTransformUtility.WorldToScreenPoint(sourceCamera, board.CellWorldPosition(x, y));
                RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, targetCamera, out var local);
                return local;
            }

            // Use the active footprint and the same visual fall offset as BoardPresenter.
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (var cell in piece.shape)
                for (int corner = 0; corner < 4; corner++)
                {
                    var point = Project(piece.x + cell.x + ((corner & 1) == 0 ? -.5f : .5f),
                        piece.y + cell.y + activeOffsetY + ((corner & 2) == 0 ? -.5f : .5f));
                    min = Vector2.Min(min, point); max = Vector2.Max(max, point);
                }
            var origin = Project(piece.x, piece.y + activeOffsetY);
            var cellSize = new Vector2((Project(piece.x + 1, piece.y + activeOffsetY) - origin).magnitude,
                (Project(piece.x, piece.y + activeOffsetY + 1) - origin).magnitude);
            var size = Vector2.Scale(cellSize, down ? new Vector2(1, 2) : new Vector2(2, 1));
            var center = (min + max) * .5f;
            if (down) center.y = min.y - cellSize.y * .25f - size.y * .5f;
            else center.x = right ? max.x + cellSize.x * .25f + size.x * .5f
                : min.x - cellSize.x * .25f - size.x * .5f;
            SetSize(arrow, size);
            SetPosition(arrow, parent.TransformPoint(center) - arrow.TransformVector(arrow.rect.center));

            // Point just below the swipe start, leaving its dots visible; mirror onto the instructed side.
            var handSize = fingerGuide.InverseTransformVector(parent.TransformVector(cellSize * 1.4f));
            SetSize(fingerGuide, new Vector2(Mathf.Abs(handSize.x), Mathf.Abs(handSize.y)));
            // Match the remote view immediately when its projection changes. LateUpdate
            // advances the animation when geometry is stable, without a same-frame duplicate.
            ApplyFingerAnimation(projectionChanged: true);
        }

        private void LateUpdate()
        {
            if (controller != null && !controller.Paused
                && retryTipBackground != null && retryTipBackground.gameObject.activeInHierarchy
                && copyText != null && copyText.gameObject.activeInHierarchy)
            {
                float parentWidth = retryTipBackground.rectTransform.parent is RectTransform pr && pr.rect.width > 100f
                    ? pr.rect.width : lastTipParentWidth;
                if (pendingTipRefit || (parentWidth > 100f && !Mathf.Approximately(parentWidth, lastTipParentWidth)))
                {
                    pendingTipRefit = false;
                    FitFloatingScrimToText();
                }
            }
            ApplyRetryTipAnimation();
            if (controller != null && !controller.Paused)
                ApplyCoachTipAnimation();
            if (coachButtonTarget != null)
            {
                if (fingerGuide.gameObject.activeInHierarchy && dropGuideA.gameObject.activeInHierarchy)
                    ApplyCoachFingerTap();
                return;
            }
            if (fingerArrow == null) return;
            if (!fingerGuide.gameObject.activeInHierarchy || !fingerArrow.gameObject.activeInHierarchy)
            {
                ResetFingerAnimation();
                return;
            }
            ApplyFingerAnimation();
        }
        public void ShowInputRetry() => ShowFloatingTip("请再试一次");
        private void ShowFloatingTip(string message)
        {
            if (controller == null || !controller.IsTutorial || controller.Paused) return;
            // Reuse the authored banner: consecutive failures restart one timer instead of queuing tips.
            EnsureFloatingTipVisuals(bannerMin.y > 0f ? bannerMin.y : .76f, 28f, 36f);
            copyText.text = message;
            copyText.color = Color.white;
            retryTipBackground.transform.SetAsLastSibling();
            copyText.transform.SetAsLastSibling();
            SetVisible(retryTipBackground.gameObject, true);
            SetVisible(copyText.gameObject, true);
            FitFloatingScrimToText();
            pendingTipRefit = true;
            coachTipStartedAt = -1f;
            retryTipStartedAt = Time.unscaledTime;
            ApplyRetryTipAnimation();
        }
        private void ApplyRetryTipAnimation()
        {
            if (retryTipStartedAt < 0) return;
            float elapsed = Mathf.Max(0f, Time.unscaledTime - retryTipStartedAt);
            float progress = elapsed / RetryTipSeconds;
            if (progress >= 1f) { HideRetryTip(); return; }
            float alpha, yOffset, scale;
            if (elapsed < RetryTipEnterSeconds)
            {
                float t = elapsed / RetryTipEnterSeconds;
                float inv = 1f - t;
                float ease = 1f - inv * inv * inv;
                alpha = ease;
                yOffset = Mathf.Lerp(-10f, 0f, ease);
                scale = Mathf.Lerp(.94f, 1f, ease);
            }
            else
            {
                float fadeT = Mathf.Clamp01((progress - .35f) / .65f);
                alpha = 1f - fadeT * fadeT;
                yOffset = fadeT * 18f;
                scale = 1f;
            }
            float sparkPulse = .80f + .20f * Mathf.Sin(elapsed * 4.2f);
            if (!Mathf.Approximately(copyText.alpha, alpha)) copyText.alpha = alpha;
            if (floatingScrim != null) floatingScrim.SetVisualState(alpha, sparkPulse);
            else
            {
                var color = retryTipBackgroundColor;
                color.a *= copyText.alpha;
                if (!retryTipBackground.color.Equals(color)) retryTipBackground.color = color;
            }
            ApplyTipTransform(yOffset, scale);
        }
        private void HideRetryTip()
        {
            retryTipStartedAt = -1f;
            pendingTipRefit = false;
            if (copyText != null) { SetVisible(copyText.gameObject, false); copyText.alpha = 1f; }
            if (retryTipBackground != null)
            {
                SetVisible(retryTipBackground.gameObject, false);
                // Keep the authored opacity when Unbind runs before the first Bind.
                if (!floatingTipVisualsApplied && retryTipBackgroundColor.a > 0f)
                    retryTipBackground.color = retryTipBackgroundColor;
            }
            floatingScrim?.SetVisualState(1f, 1f);
            ApplyTipTransform(0f, 1f);
        }
        private void ApplyFingerAnimation(bool projectionChanged = false)
        {
            if (!projectionChanged && fingerAnimationFrame == Time.frameCount) return;
            fingerAnimationFrame = Time.frameCount;
            // Follow the latest arrow transform without restarting the unscaled animation clock.
            float elapsed = Mathf.Repeat(Time.unscaledTime - fingerAnimationStartedAt, FingerSlideSeconds + FingerPauseSeconds);
            float progress = Mathf.Clamp01(elapsed / FingerSlideSeconds);
            var touchPoint = Vector2.Lerp(fingerStart, fingerEnd, progress);
            var touch = fingerArrow.TransformPoint(fingerArrow.rect.min + Vector2.Scale(fingerArrow.rect.size, touchPoint));
            var tip = Vector2.Scale(fingerTip - fingerGuide.pivot, fingerGuide.rect.size);
            SetPosition(fingerGuide, touch - fingerGuide.TransformVector(tip));
            var color = fingerColor;
            color.a *= Mathf.Min(Mathf.Clamp01(elapsed / FingerFadeInSeconds),
                Mathf.Clamp01((FingerSlideSeconds - elapsed) / FingerFadeOutSeconds));
            if (!fingerImage.color.Equals(color)) fingerImage.color = color;
        }
        private void ResetFingerAnimation()
        {
            fingerAnimationFrame = -1;
            coachAnimationFrame = -1;
            if (controlGuideImage != null && !controlGuideImage.color.Equals(controlGuideColor))
                controlGuideImage.color = controlGuideColor;
            if (activeProjection != null) activeProjection.Valid = false;
            activeProjection = null;
            fingerArrow = null;
            fingerAnimationStartedAt = 0;
            if (fingerImage != null && !fingerImage.color.Equals(fingerColor)) fingerImage.color = fingerColor;
            if (fingerGuide != null) SetVisible(fingerGuide.gameObject, false);
        }
        private static Camera CanvasCamera(Canvas canvas)
        {
            // Bind caches the root canvases; re-read only the camera assignment/render mode.
            return canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        }
        private void FitControlGuide(RectTransform target, float relativeSize)
        {
            if (guideTarget != target)
            {
                guideTarget = target;
                guideTargetImage = target.GetComponent<Image>();
            }
            Rect bounds = guideTargetImage != null ? guideTargetImage.GetPixelAdjustedRect() : target.rect;
            Sprite sprite = guideTargetImage != null ? guideTargetImage.overrideSprite : null;
            if (guideTargetImage != null && guideTargetImage.preserveAspect && sprite != null
                && sprite.rect.width > 0 && sprite.rect.height > 0 && bounds.width > 0 && bounds.height > 0)
            {
                float ratio = sprite.rect.width / sprite.rect.height;
                if (ratio > bounds.width / bounds.height)
                {
                    float height = bounds.width / ratio;
                    bounds.y += (bounds.height - height) * target.pivot.y;
                    bounds.height = height;
                }
                else
                {
                    float width = bounds.height * ratio;
                    bounds.x += (bounds.width - width) * target.pivot.x;
                    bounds.width = width;
                }
            }
            Vector3 widthVector = dropGuideA.InverseTransformVector(target.TransformVector(Vector3.right * bounds.width));
            Vector3 heightVector = dropGuideA.InverseTransformVector(target.TransformVector(Vector3.up * bounds.height));
            float diameter = Mathf.Max(widthVector.magnitude, heightVector.magnitude) * relativeSize;
            SetSizeDelta(dropGuideA, Vector2.one * diameter);
            SetPosition(dropGuideA, target.TransformPoint(bounds.center));
        }
        private static void Fit(RectTransform marker, Vector3 bottomLeft, Vector3 bottomRight, Vector3 topLeft, Vector2 padding)
        {
            var a = marker.InverseTransformVector(bottomRight - bottomLeft);
            var b = marker.InverseTransformVector(topLeft - bottomLeft);
            SetSizeDelta(marker, new Vector2(Mathf.Abs(a.x), Mathf.Abs(b.y)) + padding * 2);
            SetPosition(marker, (bottomRight + topLeft) * .5f);
        }
        private static void SetVisible(GameObject node, bool visible)
        {
            if (node.activeSelf != visible) node.SetActive(visible);
        }
        private static void SetPosition(RectTransform rect, Vector3 position)
        {
            if (!rect.position.Equals(position)) rect.position = position;
        }
        private static void SetSizeDelta(RectTransform rect, Vector2 size)
        {
            if (!rect.sizeDelta.Equals(size)) rect.sizeDelta = size;
        }
        private static void SetSize(RectTransform rect, Vector2 size)
        {
            if (rect.rect.width != size.x) rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, size.x);
            if (rect.rect.height != size.y) rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, size.y);
        }
        private void HideGuides()
        {
            ResetFingerAnimation();
            SetVisible(dropGuideA.gameObject, false);
            SetVisible(blockGuide.gameObject, false); SetVisible(fingerGuide.gameObject, false);
            SetVisible(swipeLeftGuide.gameObject, false); SetVisible(swipeRightGuide.gameObject, false);
            SetVisible(swipeDownGuide.gameObject, false);
        }
        public void ShowCompletionRetry() { completionRetry = true; }
        private void Complete() => controller?.RequestTutorialCompletion();
        public void Unbind()
        {
            if (floatingTipVisualsApplied)
            {
                floatingTipVisualsApplied = false;
                if (floatingScrim != null) SetVisible(floatingScrim.gameObject, false);
                var banner = retryTipBackground.rectTransform;
                var copy = copyText.rectTransform;
                banner.anchorMin = bannerMin; banner.anchorMax = bannerMax;
                banner.anchoredPosition = bannerPos; banner.sizeDelta = bannerSize; banner.localScale = bannerScale;
                if (retryTipBackgroundColor.a > 0f) retryTipBackground.color = retryTipBackgroundColor;
                copy.anchorMin = copyMin; copy.anchorMax = copyMax;
                copy.anchoredPosition = copyPos; copy.sizeDelta = copySize; copy.localScale = copyScale;
                copyText.fontSize = copyFontSize; copyText.enableAutoSizing = copyAutoSize;
                copyText.fontSizeMin = copyMinSize; copyText.fontSizeMax = copyMaxSize;
                copyText.fontStyle = copyFontStyle; copyText.enableWordWrapping = copyWordWrap;
                if (copyDefaultMaterial != null) { copyText.fontSharedMaterial = copyDefaultMaterial; copyText.UpdateMeshPadding(); }
            }
            coachButtonTarget = null;
            coachTipStartedAt = -1f;
            pendingTipRefit = false;
            lastTipParentWidth = -1f;
            renderedDebutBanner = null;
            ResetFingerAnimation();
            HideRetryTip();
            nextButton?.onClick.RemoveListener(Complete);
            guideTarget = null; guideTargetImage = null;
            boardCanvas = null;
            leftProjection = rightProjection = downProjection = activeProjection = null;
            controller = null; SetVisible(gameObject, false);
        }
        private void OnDisable() { ResetFingerAnimation(); HideRetryTip(); HideCoachTip(); }
        private void OnDestroy()
        {
            Unbind();
            if (tipTextMaterial != null) { Destroy(tipTextMaterial); tipTextMaterial = null; }
        }
    }

    /// <summary>
    /// Frameless feathered optical glow backdrop for floating tutorial/onboarding tips:
    /// soft 2D-feathered deep-sky translucent scrim + top/bottom fading ice-white hairlines
    /// + symmetric ice-cyan diamond sparks hugging the rendered text width.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class RotationFloatingTipGraphic : MaskableGraphic
    {
        private static readonly float[] ScrimU = { 0f, .09f, .19f, .50f, .81f, .91f, 1f };
        private static readonly float[] ScrimAlphaX = { 0f, .34f, .92f, 1f, .92f, .34f, 0f };
        private static readonly float[] ScrimV = { 0f, .17f, .50f, .83f, 1f };
        private static readonly float[] ScrimAlphaY = { 0f, .84f, 1f, .84f, 0f };
        private static readonly float[] LineU = { .08f, .24f, .50f, .76f, .92f };
        private static readonly float[] LineAlpha = { 0f, .54f, 1f, .54f, 0f };
        private const float PeakScrimAlpha = .48f;
        private const float PeakLineAlpha = .48f;
        private const float LineThickness = 2f;
        private const float SparkGap = 28f;
        private const float SparkHaloRadius = 12.5f;
        private const float SparkCoreRadius = 5.5f;

        private float visualAlpha = 1f;
        private float sparkPulse = 1f;
        private float textWidth;

        public void SetTextWidth(float width)
        {
            float clamped = Mathf.Max(0f, width);
            if (Mathf.Abs(textWidth - clamped) < .5f) return;
            textWidth = clamped;
            SetVerticesDirty();
        }

        public void SetVisualState(float alpha, float pulse)
        {
            float a = Mathf.Clamp01(alpha);
            float p = Mathf.Clamp01(pulse);
            if (Mathf.Abs(visualAlpha - a) < .002f && Mathf.Abs(sparkPulse - p) < .004f) return;
            visualAlpha = a;
            sparkPulse = p;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            float masterAlpha = visualAlpha * color.a;
            if (masterAlpha <= .001f) return;
            Rect r = GetPixelAdjustedRect();
            if (r.width <= 1f || r.height <= 1f) return;

            AddFeatheredScrim(vh, r, masterAlpha);
            AddHairline(vh, r, r.yMax - LineThickness - 1f, r.yMax - 1f, masterAlpha);
            AddHairline(vh, r, r.yMin + 1f, r.yMin + LineThickness + 1f, masterAlpha);

            if (textWidth > 1f && r.width > 160f)
            {
                float halfOffset = Mathf.Min(textWidth * .5f + SparkGap, r.width * .44f);
                if (halfOffset > 24f)
                {
                    float cx = r.center.x, cy = r.center.y;
                    float sparkAlpha = masterAlpha * sparkPulse;
                    AddDiamondSpark(vh, cx - halfOffset, cy, sparkAlpha);
                    AddDiamondSpark(vh, cx + halfOffset, cy, sparkAlpha);
                }
            }
        }

        private static void AddFeatheredScrim(VertexHelper vh, Rect r, float masterAlpha)
        {
            int cols = ScrimU.Length, rows = ScrimV.Length;
            int start = vh.currentVertCount;
            for (int row = 0; row < rows; row++)
            {
                float y = r.yMin + r.height * ScrimV[row];
                float ay = ScrimAlphaY[row];
                for (int col = 0; col < cols; col++)
                {
                    float x = r.xMin + r.width * ScrimU[col];
                    byte a = ToByte(PeakScrimAlpha * ScrimAlphaX[col] * ay * masterAlpha);
                    vh.AddVert(new Vector3(x, y), new Color32(8, 52, 114, a), Vector2.zero);
                }
            }
            for (int row = 0; row < rows - 1; row++)
            {
                for (int col = 0; col < cols - 1; col++)
                {
                    int bl = start + row * cols + col;
                    int tl = bl + cols;
                    vh.AddTriangle(bl, tl, tl + 1);
                    vh.AddTriangle(bl, tl + 1, bl + 1);
                }
            }
        }

        private static void AddHairline(VertexHelper vh, Rect r, float y0, float y1, float masterAlpha)
        {
            int cols = LineU.Length;
            int start = vh.currentVertCount;
            for (int i = 0; i < cols; i++)
            {
                float x = r.xMin + r.width * LineU[i];
                byte a = ToByte(PeakLineAlpha * LineAlpha[i] * masterAlpha);
                var c = new Color32(219, 242, 255, a);
                vh.AddVert(new Vector3(x, y0), c, Vector2.zero);
                vh.AddVert(new Vector3(x, y1), c, Vector2.zero);
            }
            for (int i = 0; i < cols - 1; i++)
            {
                int a = start + i * 2;
                vh.AddTriangle(a, a + 1, a + 3);
                vh.AddTriangle(a, a + 3, a + 2);
            }
        }

        private static void AddDiamondSpark(VertexHelper vh, float cx, float cy, float alpha)
        {
            // Soft outer cyan halo fading to transparent at the tips.
            AddDiamondFan(vh, cx, cy, SparkHaloRadius,
                new Color32(124, 235, 255, ToByte(.50f * alpha)),
                new Color32(124, 235, 255, 0));
            // Crisp bright ice-cyan jewel core.
            AddDiamondFan(vh, cx, cy, SparkCoreRadius,
                new Color32(236, 254, 255, ToByte(.98f * alpha)),
                new Color32(158, 248, 255, ToByte(.86f * alpha)));
        }

        private static void AddDiamondFan(VertexHelper vh, float cx, float cy, float radius, Color32 center, Color32 edge)
        {
            int start = vh.currentVertCount;
            vh.AddVert(new Vector3(cx, cy), center, Vector2.zero);
            vh.AddVert(new Vector3(cx, cy + radius), edge, Vector2.zero);
            vh.AddVert(new Vector3(cx + radius, cy), edge, Vector2.zero);
            vh.AddVert(new Vector3(cx, cy - radius), edge, Vector2.zero);
            vh.AddVert(new Vector3(cx - radius, cy), edge, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
            vh.AddTriangle(start, start + 3, start + 4);
            vh.AddTriangle(start, start + 4, start + 1);
        }

        private static byte ToByte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
    }
}
