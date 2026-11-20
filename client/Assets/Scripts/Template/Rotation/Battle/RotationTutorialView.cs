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
        private RectTransform coachButtonTarget;
        private bool coachLayoutApplied;
        private Vector2 bannerMin, bannerMax, bannerSize, copyMin, copyMax, copySize;
        private bool copyAutoSize;
        private float copyMinSize, copyMaxSize;
        private bool completionRetry;
        private const float FingerSlideSeconds = .9f, FingerPauseSeconds = .2f;
        private const float FingerFadeInSeconds = .15f, FingerFadeOutSeconds = .18f;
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
            retryTipBackgroundColor = retryTipBackground.color;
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
            coachButtonTarget = null;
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
            if (!model.IsOnboardingProtected || controller.Paused || model.Status != RotationRunStatus.Playing)
            {
                coachButtonTarget = null;
                renderedCoach = RotationOnboardingCoach.None;
                HideGuides();
                SetVisible(gameObject, false);
                return;
            }

            var coach = resolving || controller.HasPendingMotion
                ? RotationOnboardingCoach.None : model.ActiveOnboardingCoach;
            if (coach == RotationOnboardingCoach.None && retryTipStartedAt < 0)
            {
                coachButtonTarget = null;
                renderedCoach = RotationOnboardingCoach.None;
                HideGuides();
                SetVisible(gameObject, false);
                return;
            }

            SetVisible(gameObject, true);
            ApplyCoachLayout();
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
                        copyText.text = message;
                        copyText.color = Color.white;
                        copyText.alpha = 1f;
                        if (retryTipBackgroundColor.a > 0) retryTipBackground.color = retryTipBackgroundColor;
                        retryTipBackground.transform.SetAsLastSibling();
                        copyText.transform.SetAsLastSibling();
                        SetVisible(retryTipBackground.gameObject, true);
                        SetVisible(copyText.gameObject, true);
                    }
                }
                else
                {
                    SetVisible(retryTipBackground.gameObject, false);
                    SetVisible(copyText.gameObject, false);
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
                case RotationOnboardingCoach.RotatePiece: return "点击右侧旋转键（或轻点棋盘）调整方块方向";
                case RotationOnboardingCoach.AlignBestSpot: return "左右移动对准闪烁框，再点快降放置";
                case RotationOnboardingCoach.TorqueTurn: return "放在右侧闪烁框，压动中心转盘旋转！";
                case RotationOnboardingCoach.UseBomb: return "点击右侧【炸弹】，一键清空最多同色块！";
                case RotationOnboardingCoach.UseTrim: return "虚线框外有多余块？点【铲除】一键清光！";
                case RotationOnboardingCoach.UseSpread: return "点击【补充】，沿外围扩充一整圈方块！";
                default: return string.Empty;
            }
        }

        private void ApplyCoachLayout()
        {
            if (coachLayoutApplied) return;
            coachLayoutApplied = true;
            var banner = retryTipBackground.rectTransform;
            var copy = copyText.rectTransform;
            bannerMin = banner.anchorMin; bannerMax = banner.anchorMax; bannerSize = banner.sizeDelta;
            copyMin = copy.anchorMin; copyMax = copy.anchorMax; copySize = copy.sizeDelta;
            copyAutoSize = copyText.enableAutoSizing; copyMinSize = copyText.fontSizeMin; copyMaxSize = copyText.fontSizeMax;
            banner.anchorMin = copy.anchorMin = new Vector2(.08f, .845f);
            banner.anchorMax = copy.anchorMax = new Vector2(.92f, .845f);
            banner.sizeDelta = copy.sizeDelta = new Vector2(0f, 70f);
            copyText.enableAutoSizing = true;
            copyText.fontSizeMin = 24f; copyText.fontSizeMax = 36f;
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
            ApplyRetryTipAnimation();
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
            copyText.text = message;
            copyText.color = Color.white;
            retryTipBackground.transform.SetAsLastSibling();
            copyText.transform.SetAsLastSibling();
            SetVisible(retryTipBackground.gameObject, true);
            SetVisible(copyText.gameObject, true);
            retryTipStartedAt = Time.unscaledTime;
            ApplyRetryTipAnimation();
        }
        private void ApplyRetryTipAnimation()
        {
            if (retryTipStartedAt < 0) return;
            float progress = (Time.unscaledTime - retryTipStartedAt) / RetryTipSeconds;
            if (progress >= 1) { HideRetryTip(); return; }
            float alpha = 1 - Mathf.Clamp01((progress - .35f) / .65f);
            if (copyText.alpha != alpha) copyText.alpha = alpha;
            var color = retryTipBackgroundColor;
            color.a *= copyText.alpha;
            if (!retryTipBackground.color.Equals(color)) retryTipBackground.color = color;
        }
        private void HideRetryTip()
        {
            retryTipStartedAt = -1;
            if (copyText != null) { SetVisible(copyText.gameObject, false); copyText.alpha = 1; }
            if (retryTipBackground != null)
            {
                SetVisible(retryTipBackground.gameObject, false);
                // Keep the authored opacity when Unbind runs before the first Bind.
                if (retryTipBackgroundColor.a > 0) retryTipBackground.color = retryTipBackgroundColor;
            }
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
            if (coachLayoutApplied)
            {
                coachLayoutApplied = false;
                var banner = retryTipBackground.rectTransform;
                var copy = copyText.rectTransform;
                banner.anchorMin = bannerMin; banner.anchorMax = bannerMax; banner.sizeDelta = bannerSize;
                copy.anchorMin = copyMin; copy.anchorMax = copyMax; copy.sizeDelta = copySize;
                copyText.enableAutoSizing = copyAutoSize; copyText.fontSizeMin = copyMinSize; copyText.fontSizeMax = copyMaxSize;
            }
            coachButtonTarget = null;
            ResetFingerAnimation();
            HideRetryTip();
            nextButton?.onClick.RemoveListener(Complete);
            guideTarget = null; guideTargetImage = null;
            boardCanvas = null;
            leftProjection = rightProjection = downProjection = activeProjection = null;
            controller = null; SetVisible(gameObject, false);
        }
        private void OnDisable() { ResetFingerAnimation(); HideRetryTip(); }
        private void OnDestroy() => Unbind();
    }
}
