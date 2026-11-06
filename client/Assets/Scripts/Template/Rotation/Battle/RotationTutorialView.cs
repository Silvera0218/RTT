using System;
using TMPro;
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
        // Normalized sprite point at the tip of the authored pointing finger (bottom-left origin).
        [SerializeField] private Vector2 fingerTip = new Vector2(.06f, .96f);
        [SerializeField] private GameObject[] normalHud;
        private RectTransform guideTarget;
        private Image guideTargetImage;
        private RotationBattleController controller;
        private Canvas boardCanvas;
        private int renderedStep = -1, renderedRetries = -1;
        private bool completionRetry;
        private const float FingerSlideSeconds = .9f, FingerPauseSeconds = .2f;
        private const float FingerFadeInSeconds = .15f, FingerFadeOutSeconds = .18f;
        private RectTransform fingerArrow;
        private Image fingerImage;
        private Color fingerColor;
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
            boardCanvas = sourceCanvas;
            stepText.text = copyText.text = titleText.text = string.Empty;
            stepText.gameObject.SetActive(false); copyText.gameObject.SetActive(false);
            titleText.gameObject.SetActive(false);
            dropGuideA.anchorMin = dropGuideA.anchorMax = new Vector2(.5f, .5f);
            dropGuideA.localScale = Vector3.one;
            nextButton.onClick.AddListener(Complete);
            HideGuides(); nextButton.gameObject.SetActive(false); completionRetry = false;
            foreach (var hud in normalHud) hud.SetActive(!owner.IsTutorial);
            renderedStep = renderedRetries = -1; gameObject.SetActive(owner.IsTutorial);
        }
        public void Render(RotationBattleSimulation model, bool resolving, BoardPresenter board,
            RotationBattleCommandButton[] commands, float activeOffsetY)
        {
            if (controller == null || !model.IsTutorial) return;
            bool visible = !controller.Paused;
            gameObject.SetActive(visible);
            if (!visible) return;
            // The model has already settled. Present its new instruction only after the corresponding motion finishes.
            int step = resolving ? model.TutorialStep == RotationTutorialStep.Done ? 3 : 1
                : model.TutorialStep == RotationTutorialStep.Rotate ? 0 : model.TutorialStep == RotationTutorialStep.Fill ? 2 : 4;
            if (renderedStep != step || renderedRetries != model.TutorialRetries)
            {
                ResetFingerAnimation();
                // Action steps are taught by the button/finger and swipe stickers together.
                titleText.text = step == 1 ? "旋转" : step == 2 ? "将虚线区域填满即可消除" : step == 3 ? "消除" : step == 4 ? "开始闯关" : string.Empty;
                titleText.gameObject.SetActive(titleText.text.Length > 0);
                renderedStep = step; renderedRetries = model.TutorialRetries;
            }
            nextButton.gameObject.SetActive(step == 4 && completionRetry);
            nextButton.interactable = controller.CanCompleteTutorial;
            bool guide = (step == 0 || step == 2) && !controller.HasPendingMotion && model.Status == RotationRunStatus.Playing;
            var piece = model.PresentationState.current;
            if (!guide || piece == null || piece.shape == null || piece.shape.Length == 0) { HideGuides(); return; }
            bool first = model.TutorialStep == RotationTutorialStep.Rotate;
            // Transform both footprint edges into the guide's local axes; do not assume uniform Canvas scale.
            Fit(blockGuide, board.CellWorldPosition(first ? .5f : -1.5f, .5f),
                board.CellWorldPosition(first ? 2.5f : .5f, .5f), board.CellWorldPosition(first ? .5f : -1.5f, 2.5f), Vector2.zero);
            blockGuide.gameObject.SetActive(true);
            var command = model.TutorialGuideCommand;
            ShowSwipeGuide(command, board, piece, activeOffsetY);
            foreach (var button in commands)
            {
                if (button == null || button.Command != command || !button.gameObject.activeInHierarchy) continue;
                var rect = (RectTransform)button.transform;
                FitControlGuide(rect, command == RotationBattleCommand.HardDrop ? dropGuideScale : moveGuideScale);
                dropGuideA.gameObject.SetActive(true);
                return;
            }
            // A missing/inactive target must not leave the previous instruction pointing at another button.
            dropGuideA.gameObject.SetActive(false);
        }
        private void ShowSwipeGuide(RotationBattleCommand command, BoardPresenter board, RotationPiece piece, float activeOffsetY)
        {
            bool down = command == RotationBattleCommand.HardDrop;
            bool right = command == RotationBattleCommand.Right;
            var arrow = down ? swipeDownGuide : command == RotationBattleCommand.Right ? swipeRightGuide : swipeLeftGuide;
            swipeLeftGuide.gameObject.SetActive(arrow == swipeLeftGuide);
            swipeRightGuide.gameObject.SetActive(arrow == swipeRightGuide);
            swipeDownGuide.gameObject.SetActive(arrow == swipeDownGuide);
            var parent = (RectTransform)arrow.parent;
            var targetCanvas = arrow.GetComponentInParent<Canvas>().rootCanvas;
            var sourceCamera = CanvasCamera(boardCanvas);
            var targetCamera = CanvasCamera(targetCanvas);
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
            arrow.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, size.x);
            arrow.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, size.y);
            arrow.position = parent.TransformPoint(center) - arrow.TransformVector(arrow.rect.center);

            // Point just below the swipe start, leaving its dots visible; mirror onto the instructed side.
            fingerGuide.localScale = new Vector3(!down && !right ? -1 : 1, 1, 1);
            var handSize = fingerGuide.InverseTransformVector(parent.TransformVector(cellSize * 1.4f));
            fingerGuide.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Abs(handSize.x));
            fingerGuide.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Abs(handSize.y));
            if (fingerArrow != arrow)
            {
                ResetFingerAnimation();
                if (fingerImage == null)
                {
                    fingerImage = fingerGuide.GetComponent<Image>();
                    fingerColor = fingerImage.color;
                }
                fingerArrow = arrow;
                fingerAnimationStartedAt = Time.unscaledTime;
            }
            fingerStart = down ? new Vector2(.5f, .88f) : new Vector2(right ? .12f : .88f, .15f);
            fingerEnd = down ? new Vector2(.5f, .12f) : new Vector2(right ? .88f : .12f, .15f);
            fingerGuide.SetAsLastSibling();
            fingerGuide.gameObject.SetActive(true);
            ApplyFingerAnimation();
        }
        private void LateUpdate()
        {
            ApplyRetryTipAnimation();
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
            retryTipBackground.gameObject.SetActive(true);
            copyText.gameObject.SetActive(true);
            retryTipStartedAt = Time.unscaledTime;
            ApplyRetryTipAnimation();
        }
        private void ApplyRetryTipAnimation()
        {
            if (retryTipStartedAt < 0) return;
            float progress = (Time.unscaledTime - retryTipStartedAt) / RetryTipSeconds;
            if (progress >= 1) { HideRetryTip(); return; }
            copyText.alpha = 1 - Mathf.Clamp01((progress - .35f) / .65f);
            var color = retryTipBackgroundColor;
            color.a *= copyText.alpha;
            retryTipBackground.color = color;
        }
        private void HideRetryTip()
        {
            retryTipStartedAt = -1;
            if (copyText != null) { copyText.gameObject.SetActive(false); copyText.alpha = 1; }
            if (retryTipBackground != null)
            {
                retryTipBackground.gameObject.SetActive(false);
                // Keep the authored opacity when Unbind runs before the first Bind.
                if (retryTipBackgroundColor.a > 0) retryTipBackground.color = retryTipBackgroundColor;
            }
        }
        private void ApplyFingerAnimation()
        {
            // Follow the latest arrow transform without restarting the unscaled animation clock.
            float elapsed = Mathf.Repeat(Time.unscaledTime - fingerAnimationStartedAt, FingerSlideSeconds + FingerPauseSeconds);
            float progress = Mathf.Clamp01(elapsed / FingerSlideSeconds);
            var touchPoint = Vector2.Lerp(fingerStart, fingerEnd, progress);
            var touch = fingerArrow.TransformPoint(fingerArrow.rect.min + Vector2.Scale(fingerArrow.rect.size, touchPoint));
            var tip = Vector2.Scale(fingerTip - fingerGuide.pivot, fingerGuide.rect.size);
            fingerGuide.position = touch - fingerGuide.TransformVector(tip);
            var color = fingerColor;
            color.a *= Mathf.Min(Mathf.Clamp01(elapsed / FingerFadeInSeconds),
                Mathf.Clamp01((FingerSlideSeconds - elapsed) / FingerFadeOutSeconds));
            fingerImage.color = color;
        }
        private void ResetFingerAnimation()
        {
            if (fingerArrow != null && fingerGuide != null)
            {
                var touch = fingerArrow.TransformPoint(fingerArrow.rect.min + Vector2.Scale(fingerArrow.rect.size, fingerStart));
                var tip = Vector2.Scale(fingerTip - fingerGuide.pivot, fingerGuide.rect.size);
                fingerGuide.position = touch - fingerGuide.TransformVector(tip);
            }
            fingerArrow = null;
            fingerAnimationStartedAt = 0;
            if (fingerImage != null) fingerImage.color = fingerColor;
            if (fingerGuide != null) fingerGuide.gameObject.SetActive(false);
        }
        private static Camera CanvasCamera(Canvas canvas)
        {
            var root = canvas != null ? canvas.rootCanvas : null;
            return root == null || root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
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
            dropGuideA.sizeDelta = Vector2.one * diameter;
            dropGuideA.position = target.TransformPoint(bounds.center);
        }
        private static void Fit(RectTransform marker, Vector3 bottomLeft, Vector3 bottomRight, Vector3 topLeft, Vector2 padding)
        {
            var a = marker.InverseTransformVector(bottomRight - bottomLeft);
            var b = marker.InverseTransformVector(topLeft - bottomLeft);
            marker.sizeDelta = new Vector2(Mathf.Abs(a.x), Mathf.Abs(b.y)) + padding * 2;
            marker.position = (bottomRight + topLeft) * .5f;
        }
        private void HideGuides()
        {
            ResetFingerAnimation();
            dropGuideA.gameObject.SetActive(false);
            blockGuide.gameObject.SetActive(false); fingerGuide.gameObject.SetActive(false);
            swipeLeftGuide.gameObject.SetActive(false); swipeRightGuide.gameObject.SetActive(false);
            swipeDownGuide.gameObject.SetActive(false);
        }
        public void ShowCompletionRetry() { completionRetry = true; }
        private void Complete() => controller?.RequestTutorialCompletion();
        public void Unbind()
        {
            ResetFingerAnimation();
            HideRetryTip();
            nextButton?.onClick.RemoveListener(Complete);
            guideTarget = null; guideTargetImage = null;
            boardCanvas = null;
            controller = null; gameObject.SetActive(false);
        }
        private void OnDisable() { ResetFingerAnimation(); HideRetryTip(); }
        private void OnDestroy() => Unbind();
    }
}
