using System;
using System.Globalization;
using MiniGameKit.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    [DisallowMultipleComponent]
    public sealed class BattleView : MonoBehaviour, IUIViewLifecycle
    {
        [SerializeField] private RotationBattlePresentation presentation;
        [SerializeField] private RectTransform boardRoot;
        [SerializeField] private Image cellTemplate;
        [SerializeField] private RectTransform currentPreview;
        [SerializeField] private RectTransform nextPreview;
        [SerializeField] private TMP_Text totalScore, levelScore, goalScore, coinCount, dropCount;
        [SerializeField] private Slider progress;
        [SerializeField] private Image[] hearts;
        [SerializeField] private Button pauseButton;
        [SerializeField] private RotationBattleCommandButton[] commandButtons;
        [SerializeField] private GameObject itemGroup, bagButton;
        private RotationBattleController controller;
        private BoardPresenter board;
        private BlockPreviewPresenter current, next;
        private bool styledScore;
        private readonly RotationResourceDiagnostics resources = new RotationResourceDiagnostics("UIPrefab/BattleView");
        public RotationBattlePresentation Presentation => presentation;
        public RectTransform BoardArea => boardRoot;
        public void ValidateBindings()
        {
            if (presentation == null || boardRoot == null || cellTemplate == null || currentPreview == null || nextPreview == null
                || totalScore == null || levelScore == null || goalScore == null || coinCount == null || dropCount == null || progress == null
                || pauseButton == null || hearts == null || hearts.Length != 3 || Array.Exists(hearts, h => h == null)
                || commandButtons == null || commandButtons.Length != 5 || itemGroup == null || bagButton == null)
                throw new InvalidOperationException("BattleView serialized bindings are missing.");
            var seen = new System.Collections.Generic.HashSet<RotationBattleCommand>();
            foreach (var button in commandButtons)
                if (button == null || !seen.Add(button.Command)) throw new InvalidOperationException("BattleView command bindings are invalid.");
            presentation.Validate();
        }
        public void Bind(RotationBattleController owner)
        {
            ValidateRuntimeBindings(); Unbind(); controller = owner;
            if (itemGroup != null) itemGroup.SetActive(false);
            if (bagButton != null) bagButton.SetActive(false);
            cellTemplate.gameObject.SetActive(false);
            styledScore = resources.PrepareScore(presentation.ScoreStyle, totalScore);
            if (totalScore != null) totalScore.enabled = styledScore;
            board = new BoardPresenter(boardRoot, cellTemplate, presentation);
            if (currentPreview != null) current = new BlockPreviewPresenter(currentPreview, cellTemplate, presentation);
            if (nextPreview != null) next = new BlockPreviewPresenter(nextPreview, cellTemplate, presentation);
            if (pauseButton != null) pauseButton.onClick.AddListener(Pause);
            if (commandButtons != null) foreach (var button in commandButtons) if (button != null)
            { button.Pressed += Press; button.Released += Release; }
        }
        public void ValidateRuntimeBindings()
        {
            if (presentation == null || boardRoot == null || cellTemplate == null)
                throw new InvalidOperationException("BattleView requires presentation, boardRoot and cellTemplate to mount the battle.");
            presentation.ValidateRuntime();
            resources.Check(currentPreview, nameof(currentPreview)); resources.Check(nextPreview, nameof(nextPreview));
            resources.Check(totalScore, nameof(totalScore)); resources.Check(levelScore, nameof(levelScore));
            resources.Check(goalScore, nameof(goalScore)); resources.Check(coinCount, nameof(coinCount));
            resources.Check(dropCount, nameof(dropCount)); resources.Check(progress, nameof(progress));
            resources.Check(pauseButton, nameof(pauseButton));
            if (hearts == null || hearts.Length != 3) resources.Error("hearts", "Expected three heart Images; missing displays are skipped.");
            if (hearts != null) for (int i = 0; i < hearts.Length; i++) resources.Check(hearts[i], "hearts[" + i + "]");
            if (commandButtons == null || commandButtons.Length != 5) resources.Error("commandButtons", "Missing command buttons; available gestures and keys remain active.");
            if (commandButtons != null) for (int i = 0; i < commandButtons.Length; i++) resources.Check(commandButtons[i], "commandButtons[" + i + "]");
        }
        public void Render(RotationBattleSimulation model, RotationBattleEvent animation = null, float animationProgress = 1, RotationBattleVisualFrame visual = null)
        {
            var state = model.Snapshot;
            if (totalScore != null && styledScore) totalScore.text = presentation.ColoredScore(state.totalScore);
            if (levelScore != null) levelScore.text = state.levelScore.ToString(CultureInfo.InvariantCulture);
            if (goalScore != null) goalScore.text = model.Goal.ToString(CultureInfo.InvariantCulture);
            if (coinCount != null) coinCount.text = state.coins.ToString(CultureInfo.InvariantCulture);
            if (dropCount != null) dropCount.text = model.DropsRemaining.ToString(CultureInfo.InvariantCulture);
            if (progress != null) { progress.minValue = 0; progress.maxValue = model.Goal; progress.SetValueWithoutNotify(Mathf.Clamp(state.levelScore, 0, model.Goal)); }
            if (hearts != null) for (int i = 0; i < hearts.Length; i++) if (hearts[i] != null) hearts[i].enabled = i < state.lives;
            current?.Render(visual != null && visual.Resolving ? null : state.current);
            string nextType = visual != null && visual.Resolving ? visual.NextPreview : state.next;
            next?.Render(new RotationPiece { type = nextType, color = nextType, shape = RotationShapes.Get(nextType) });
            board.Render(model, animation, animationProgress, visual);
        }
        public void ResetPresses() { if (commandButtons != null) foreach (var button in commandButtons) if (button != null) button.ResetPress(); }
        private void Update() => controller?.Tick(Time.unscaledDeltaTime);
        private void Pause() => controller?.Pause(true);
        private void Press(RotationBattleCommandButton button, int pointer) => controller?.Press(button, pointer);
        private void Release(RotationBattleCommandButton button) => controller?.Release(button);
        public void Unbind()
        {
            pauseButton?.onClick.RemoveListener(Pause);
            if (commandButtons != null) foreach (var button in commandButtons) if (button != null)
            { button.Pressed -= Press; button.Released -= Release; button.ResetPress(); }
            controller = null;
            board?.Dispose(); current?.Dispose(); next?.Dispose(); board = null; current = next = null;
        }
        private void OnDestroy() => Unbind();
        private void OnApplicationFocus(bool focused) { if (!focused) controller?.Pause(true); }
    }
}
