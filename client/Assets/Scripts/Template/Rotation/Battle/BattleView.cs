using System;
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
        [SerializeField] private RotationBattleEffects effects;
        [SerializeField] private RotationScoreFeedback scoreFeedback;
        [SerializeField] private RotationTutorialView tutorial;
        public RotationScoreFeedback ScoreFeedback => scoreFeedback;
        public RotationBattleEffects Effects => effects;
        private Action<string> useItem;
        [SerializeField] private RectTransform boardRoot;
        [SerializeField] private Image cellTemplate;
        [SerializeField] private RectTransform currentPreview;
        [SerializeField] private RectTransform nextPreview;
        [SerializeField] private TMP_Text totalScore, levelScore, goalScore, coinCount, dropCount;
        [SerializeField] private Slider progress;
        [SerializeField] private GameObject[] coinDisplays;
        [SerializeField] private Image[] hearts;
        [SerializeField] private Button pauseButton;
        [SerializeField] private RotationBattleCommandButton[] sharedCommands;
        [SerializeField] private RotationBattleCommandButton fastDropA, fastDropB;
        [SerializeField] private GameObject itemGroup;
        [SerializeField] private Button bagButton;
        [SerializeField] private RotationItemSlot[] itemSlots;
        private readonly RotationBattleCommandButton[] commandButtons = new RotationBattleCommandButton[5];
        private BattleLayout activeLayout;
        public RotationAtlasSprites ItemSprites { get; set; }
        private RotationBattleController controller;
        private BoardPresenter board;
        private BlockPreviewPresenter current, next;
        private bool styledScore;
        private bool hudReady;
        private int renderedTotal, renderedLevel, renderedGoal, renderedCoins, renderedDrops, renderedLives;
        private readonly char[] scoreBuffer = new char[240];
        private readonly char[] numberBuffer = new char[11];
        private readonly RotationResourceDiagnostics resources = new RotationResourceDiagnostics("UIPrefab/BattleView");
        public RotationBattlePresentation Presentation => presentation;
        public RectTransform BoardArea => boardRoot;
        public void ValidateBindings()
        {
            if (tutorial == null) throw new InvalidOperationException("Battle tutorial overlay is missing.");
            tutorial.ValidateBindings();
            if (effects == null) throw new InvalidOperationException("Battle effect presenter is missing.");
            effects.ValidateBindings();
            if (scoreFeedback == null) throw new InvalidOperationException("Battle score feedback is missing.");
            scoreFeedback.ValidateBindings();
            if (presentation == null || boardRoot == null || cellTemplate == null || currentPreview == null || nextPreview == null
                || totalScore == null || levelScore == null || goalScore == null || dropCount == null || progress == null
                || pauseButton == null || hearts == null || hearts.Length != 3 || Array.Exists(hearts, h => h == null)
                || itemGroup == null || bagButton == null)
                throw new InvalidOperationException("BattleView serialized bindings are missing.");
            ValidateLayouts();
            presentation.Validate();
            if (!(cellTemplate is RotationCellImage)) throw new InvalidOperationException("Battle cellTemplate requires RotationCellImage for tiled outline joins.");
        }
        private void ValidateLayouts()
        {
            if (sharedCommands == null || sharedCommands.Length != 4 || fastDropA == null || fastDropB == null
                || fastDropA == fastDropB || fastDropA.Command != RotationBattleCommand.HardDrop || fastDropB.Command != RotationBattleCommand.HardDrop
                || itemGroup == null || bagButton == null || itemSlots == null || itemSlots.Length != 3)
                throw new InvalidOperationException("BattleView requires four shared commands, two fast drops and one inventory.");
            var seen = new System.Collections.Generic.HashSet<RotationBattleCommand>();
            foreach (var button in sharedCommands)
                if (button == null || !button.transform.IsChildOf(transform) || button.Command == RotationBattleCommand.HardDrop
                    || !Enum.IsDefined(typeof(RotationBattleCommand), button.Command) || !seen.Add(button.Command))
                    throw new InvalidOperationException("BattleView shared command bindings are invalid.");
            if (!fastDropA.transform.IsChildOf(transform) || !fastDropB.transform.IsChildOf(transform))
                throw new InvalidOperationException("BattleView fast drop buttons must belong to the view.");
            var slots = new System.Collections.Generic.HashSet<RotationItemSlot>();
            foreach (var slot in itemSlots)
            {
                if (slot == null || !slots.Add(slot) || !slot.transform.IsChildOf(itemGroup.transform))
                    throw new InvalidOperationException("BattleView item slot bindings are invalid.");
                slot.ValidateBindings(true);
            }
        }
        public void Bind(RotationBattleController owner, BattleLayout layout = BattleLayout.A)
        {
            ValidateRuntimeBindings(); Unbind();
            if (layout != BattleLayout.A && layout != BattleLayout.B) throw new ArgumentOutOfRangeException(nameof(layout));
            activeLayout = layout;
            Array.Copy(sharedCommands, commandButtons, sharedCommands.Length);
            commandButtons[4] = layout == BattleLayout.A ? fastDropA : fastDropB;
            fastDropA.gameObject.SetActive(layout == BattleLayout.A); fastDropB.gameObject.SetActive(layout == BattleLayout.B);
            controller = owner;
            if (pauseButton != null) pauseButton.gameObject.SetActive(!owner.IsTutorial);
            useItem = owner.UseItem;
            effects.Bind(!owner.IsTutorial);
            tutorial.Bind(owner);
            if (itemSlots != null) foreach (var slot in itemSlots) if (slot != null) slot.SourceClicked += UseItemFromSlot;
            if (itemGroup != null) itemGroup.SetActive(false);
            if (bagButton != null) bagButton.gameObject.SetActive(false);
            cellTemplate.gameObject.SetActive(false);
            styledScore = resources.PrepareScore(presentation.ScoreStyle, totalScore);
            hudReady = false;
            if (totalScore != null) totalScore.enabled = styledScore;
            board = new BoardPresenter(boardRoot, cellTemplate, presentation, owner.Items, ItemSprites, verticalOffsetCells: 2);
            if (currentPreview != null) current = new BlockPreviewPresenter(currentPreview, cellTemplate, presentation, owner.Items, ItemSprites);
            if (nextPreview != null) next = new BlockPreviewPresenter(nextPreview, cellTemplate, presentation);
            if (bagButton != null) bagButton.onClick.AddListener(OpenBag);
            if (pauseButton != null) pauseButton.onClick.AddListener(Pause);
            if (commandButtons != null) foreach (var button in commandButtons) if (button != null)
            {
                button.gameObject.SetActive(!owner.IsTutorial || button.Command != RotationBattleCommand.Down && button.Command != RotationBattleCommand.Rotate);
                button.Pressed += Press; button.Released += Release;
            }
        }
        internal void Prewarm(RotationBattleSimulation model)
        { board.Prewarm(model); scoreFeedback.BeginSession(model.PresentationState.levelScore, model.Goal, model.BoardCapacity); }
        public void ValidateRuntimeBindings()
        {
            if (tutorial == null) throw new InvalidOperationException("BattleView.tutorial is missing. Rebind Rotation/Battle prefabs.");
            tutorial.ValidateBindings();
            if (effects == null) throw new InvalidOperationException("BattleView.effects is missing. Run Rotation/Effects/Setup And Validate.");
            if (scoreFeedback == null) throw new InvalidOperationException("BattleView.scoreFeedback is missing. Run Rotation/Audio/Setup And Validate.");
            scoreFeedback.ValidateBindings();
            if (presentation == null)
                throw new InvalidOperationException("BattleView.presentation is missing. Rebind the RotationBattlePresentation asset.");
            if (boardRoot == null)
                throw new InvalidOperationException("BattleView.boardRoot is missing. Rebind Panel/BoardRoot.");
            if (cellTemplate == null)
                throw new InvalidOperationException("BattleView.cellTemplate is missing. Restore the inactive CellTemplate/RotationCellImage and run MiniGameKit/Rotation/Battle/Rebind Prefabs.");
            if (!(cellTemplate is RotationCellImage)) throw new InvalidOperationException("Rebind BattleView: cellTemplate requires RotationCellImage.");
            presentation.ValidateRuntime();
            resources.Check(currentPreview, nameof(currentPreview)); resources.Check(nextPreview, nameof(nextPreview));
            resources.Check(totalScore, nameof(totalScore)); resources.Check(levelScore, nameof(levelScore));
            resources.Check(goalScore, nameof(goalScore));
            resources.Check(dropCount, nameof(dropCount)); resources.Check(progress, nameof(progress));
            resources.Check(pauseButton, nameof(pauseButton));
            if (hearts == null || hearts.Length != 3) resources.Error("hearts", "Expected three heart Images; missing displays are skipped.");
            if (hearts != null) for (int i = 0; i < hearts.Length; i++) resources.Check(hearts[i], "hearts[" + i + "]");
            ValidateLayouts();
        }
        public void Render(RotationBattleSimulation model, RotationBattleEvent animation = null, float animationProgress = 1, RotationBattleVisualFrame visual = null)
        {
            var state = model.PresentationState;
            int inventoryCount = model.VisibleInventoryCount;
            if (itemGroup != null) itemGroup.SetActive(inventoryCount > 0);
            if (bagButton != null) { bagButton.gameObject.SetActive(inventoryCount > 0); bagButton.interactable = controller.CanOpenBag; }
            if (itemSlots != null) for (int i = 0; i < itemSlots.Length; i++) if (itemSlots[i] != null)
            {
                var entry = model.VisibleInventoryAt(i);
                itemSlots[i].Render(entry != null ? model.Items.Get(entry.id) : null, entry?.count ?? 0,
                    ItemSprites, useItem, entry != null && controller.CanUseItem(entry.id));
            }
            if (totalScore != null && styledScore && (!hudReady || renderedTotal != state.totalScore))
                totalScore.SetCharArray(scoreBuffer, 0, presentation.ScoreStyle.Format(state.totalScore, scoreBuffer));
            if (levelScore != null && (!hudReady || renderedLevel != state.levelScore)) RotationScoreStyle.SetNumber(levelScore, state.levelScore, numberBuffer);
            if (goalScore != null && (!hudReady || renderedGoal != model.Goal)) RotationScoreStyle.SetNumber(goalScore, model.Goal, numberBuffer);
            if (!hudReady)
            {
                if (coinDisplays != null) foreach (var display in coinDisplays) if (display != null) display.SetActive(model.ShopEnabled);
                if (coinCount != null) coinCount.gameObject.SetActive(model.ShopEnabled);
            }
            if (coinCount != null && (!hudReady || renderedCoins != state.coins)) RotationScoreStyle.SetNumber(coinCount, state.coins, numberBuffer);
            if (dropCount != null && (!hudReady || renderedDrops != model.DropsRemaining)) RotationScoreStyle.SetNumber(dropCount, model.DropsRemaining, numberBuffer);
            effects.RefreshScore();
            if (hearts != null && (!hudReady || renderedLives != state.lives))
                for (int i = 0; i < hearts.Length; i++) if (hearts[i] != null) hearts[i].enabled = i < state.lives;
            renderedTotal = state.totalScore; renderedLevel = state.levelScore; renderedGoal = model.Goal;
            renderedCoins = state.coins; renderedDrops = model.DropsRemaining; renderedLives = state.lives; hudReady = true;
            current?.Render(visual != null && visual.Resolving ? null : state.current);
            string nextType = visual != null && visual.Resolving ? visual.NextPreview : state.next;
            next?.RenderNext(nextType);
            board.Render(model, animation, animationProgress, visual);
            tutorial.Render(model, visual != null && visual.Resolving, board, commandButtons, activeLayout);
        }
        public void ResetPresses() { if (commandButtons != null) foreach (var button in commandButtons) if (button != null) button.ResetPress(); }
        public void PlayClearEffects(RotationBattleEvent entry)
        { effects.Clear(entry, board); if (controller?.IsTutorial != true) scoreFeedback.BeginClear(entry, board, presentation); }
        public void PlayHpLoss(int before, int after) => effects.HpLoss(before, after);
        public void ShowTutorialCompletionRetry() => tutorial.ShowCompletionRetry();
        private void UseItemFromSlot(RotationItemSlot slot, string id)
        {
            var position = effects.CaptureItemPosition(slot.IconTransform);
            if (controller != null && controller.TryUseItem(id)) effects.ItemUsed(position);
        }
        private void Update() => controller?.Tick(Time.unscaledDeltaTime);
        private void OnRectTransformDimensionsChange() => controller?.InvalidateLayout();
        private void OpenBag() => controller?.RequestBag();
        private void Pause() => controller?.Pause(true);
        private void Press(RotationBattleCommandButton button, int pointer) => controller?.Press(button, pointer);
        private void Release(RotationBattleCommandButton button) => controller?.Release(button);
        public void Unbind()
        {
            pauseButton?.onClick.RemoveListener(Pause);
            bagButton?.onClick.RemoveListener(OpenBag);
            if (itemSlots != null) foreach (var slot in itemSlots) if (slot != null) { slot.SourceClicked -= UseItemFromSlot; slot.Clear(); }
            if (commandButtons != null) foreach (var button in commandButtons) if (button != null)
            { button.Pressed -= Press; button.Released -= Release; button.ResetPress(); }
            controller = null;
            tutorial?.Unbind();
            scoreFeedback?.Cancel();
            useItem = null; effects?.Unbind();
            board?.Dispose(); current?.Dispose(); next?.Dispose(); board = null; current = next = null;
            Array.Clear(commandButtons, 0, commandButtons.Length);
        }
        private void OnDestroy() => Unbind();
        private void OnApplicationFocus(bool focused) => controller?.SetApplicationFocus(focused);
        private void OnApplicationPause(bool paused) => controller?.SetApplicationPaused(paused);
    }
}
