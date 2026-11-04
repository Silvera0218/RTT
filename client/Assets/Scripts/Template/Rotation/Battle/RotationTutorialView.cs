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
        [SerializeField] private Button nextButton;
        [SerializeField] private RectTransform rightGuide, leftGuide, dropGuideA, dropGuideB, blockGuide, fingerGuide;
        // Normalized sprite point at the tip of the authored pointing finger (bottom-left origin).
        [SerializeField] private Vector2 fingerTip = new Vector2(.06f, .96f);
        [SerializeField] private GameObject[] normalHud;
        private readonly Vector3[] corners = new Vector3[4];
        private RotationBattleController controller;
        private int renderedStep = -1, renderedRetries = -1;
        private bool completionRetry;
        public TMP_FontAsset UIFont => titleText != null ? titleText.font : null;

        public void ValidateBindings()
        {
            if (stepText == null || titleText == null || copyText == null || nextButton == null
                || rightGuide == null || leftGuide == null || dropGuideA == null || dropGuideB == null || blockGuide == null || fingerGuide == null
                || normalHud == null || normalHud.Length == 0 || Array.Exists(normalHud, h => h == null || h == gameObject))
                throw new InvalidOperationException("Tutorial overlay serialized bindings are missing.");
            if (stepText.raycastTarget || titleText.raycastTarget || copyText.raycastTarget
                || nextButton.targetGraphic == null || !nextButton.targetGraphic.raycastTarget)
                throw new InvalidOperationException("Tutorial copy must pass input through; exit buttons require raycast targets.");
            ValidateGuide(rightGuide); ValidateGuide(leftGuide); ValidateGuide(dropGuideA); ValidateGuide(dropGuideB);
            ValidateGuide(blockGuide); ValidateGuide(fingerGuide);
        }
        private void ValidateGuide(RectTransform guide)
        {
            var image = guide.GetComponent<Image>();
            if (!guide.IsChildOf(transform) || image == null || image.sprite == null || image.raycastTarget
                || guide.GetComponent<UnityEngine.UI.Selectable>() != null)
                throw new InvalidOperationException("Tutorial guides require authored non-interactive sprite Images.");
        }
        public void Bind(RotationBattleController owner)
        {
            ValidateBindings(); Unbind(); controller = owner;
            nextButton.onClick.AddListener(Complete);
            HideGuides(); nextButton.gameObject.SetActive(false); completionRetry = false;
            foreach (var hud in normalHud) hud.SetActive(!owner.IsTutorial);
            renderedStep = renderedRetries = -1; gameObject.SetActive(owner.IsTutorial);
        }
        public void Render(RotationBattleSimulation model, bool resolving, BoardPresenter board,
            RotationBattleCommandButton[] commands, BattleLayout layout)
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
                stepText.text = step < 2 ? "第0关 · 01 / 02 · 重心与旋转" : step < 4 ? "第0关 · 02 / 02 · 填满与消除" : "第0关 · 两步完成";
                switch (step)
                {
                    case 0:
                        titleText.text = "把方块放到右边";
                        copyText.text = model.TutorialRetries > 0 ? "再试一次：右滑一次，对齐发光位置后下滑。" : "右滑一次，再下滑快降。也可使用方向和下落按钮。"; break;
                    case 1:
                        titleText.text = "重心偏右，结构就转了";
                        copyText.text = "留意左侧的缺口，它正在转到上方。"; break;
                    case 2:
                        titleText.text = "把上方的缺口补满";
                        copyText.text = renderedStep == step && renderedRetries != model.TutorialRetries
                            ? "再试一次：左滑一次，对齐上方缺口后下滑。" : "现在左滑一次，再下滑快降，补满上方缺口。"; break;
                    case 3:
                        titleText.text = "填满虚线，消除！";
                        copyText.text = "最后一块补齐了缺口，这一圈就会消除。"; break;
                    default:
                        titleText.text = "即将进入正式关卡";
                        copyText.text = "正式关卡：单击旋转，左右滑动移动，下滑快降。"; break;
                }
                renderedStep = step; renderedRetries = model.TutorialRetries;
            }
            nextButton.gameObject.SetActive(step == 4 && completionRetry);
            nextButton.interactable = controller.CanCompleteTutorial;
            bool guide = !controller.HasPendingMotion && model.Status == RotationRunStatus.Playing;
            if (!guide) { HideGuides(); return; }
            bool first = model.TutorialStep == RotationTutorialStep.Rotate;
            // Transform both footprint edges into the guide's local axes; do not assume uniform Canvas scale.
            Fit(blockGuide, board.CellWorldPosition(first ? .5f : -1.5f, .5f),
                board.CellWorldPosition(first ? 2.5f : .5f, .5f), board.CellWorldPosition(first ? .5f : -1.5f, 2.5f), Vector2.zero);
            blockGuide.gameObject.SetActive(true);
            var command = model.PresentationState.current.x == (first ? 1 : -1) ? RotationBattleCommand.HardDrop
                : first ? RotationBattleCommand.Right : RotationBattleCommand.Left;
            foreach (var button in commands)
            {
                if (button == null || button.Command != command || !button.gameObject.activeInHierarchy) continue;
                var rect = (RectTransform)button.transform;
                var marker = command == RotationBattleCommand.HardDrop ? layout == BattleLayout.A ? dropGuideA : dropGuideB
                    : command == RotationBattleCommand.Right ? rightGuide : leftGuide;
                rect.GetWorldCorners(corners);
                Fit(marker, corners[0], corners[3], corners[1], Vector2.one * 18);
                rightGuide.gameObject.SetActive(marker == rightGuide); leftGuide.gameObject.SetActive(marker == leftGuide);
                dropGuideA.gameObject.SetActive(marker == dropGuideA); dropGuideB.gameObject.SetActive(marker == dropGuideB);
                // Keep the hand inside the screen when pointing at the right-edge fast drop.
                var scale = fingerGuide.localScale;
                scale.x = Mathf.Abs(scale.x) * (command == RotationBattleCommand.HardDrop && layout == BattleLayout.A ? -1 : 1);
                fingerGuide.localScale = scale;
                var tip = new Vector3((fingerTip.x - fingerGuide.pivot.x) * fingerGuide.rect.width,
                    (fingerTip.y - fingerGuide.pivot.y) * fingerGuide.rect.height, 0);
                fingerGuide.position = rect.TransformPoint(rect.rect.center) - fingerGuide.TransformVector(tip);
                fingerGuide.gameObject.SetActive(true);
                break;
            }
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
            rightGuide.gameObject.SetActive(false); leftGuide.gameObject.SetActive(false);
            dropGuideA.gameObject.SetActive(false); dropGuideB.gameObject.SetActive(false);
            blockGuide.gameObject.SetActive(false); fingerGuide.gameObject.SetActive(false);
        }
        public void ShowCompletionRetry() { completionRetry = true; }
        private void Complete() => controller?.RequestTutorialCompletion();
        public void Unbind()
        {
            nextButton?.onClick.RemoveListener(Complete);
            controller = null; gameObject.SetActive(false);
        }
        private void OnDestroy() => Unbind();
    }
}
