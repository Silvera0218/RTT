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
        [SerializeField] private RotationBattleEffects effects;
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
        [SerializeField] private RotationBattleCommandButton[] commandButtons;
        [SerializeField] private GameObject itemGroup;
        [SerializeField] private Button bagButton;
        [SerializeField] private RotationItemSlot[] itemSlots;
        public RotationAtlasSprites ItemSprites { get; set; }
        private RotationBattleController controller;
        private BoardPresenter board;
        private BlockPreviewPresenter current, next;
        private bool styledScore;
        private readonly RotationResourceDiagnostics resources = new RotationResourceDiagnostics("UIPrefab/BattleView");
        public RotationBattlePresentation Presentation => presentation;
        public RectTransform BoardArea => boardRoot;
        public void ValidateBindings()
        {
            if (effects == null) throw new InvalidOperationException("Battle effect presenter is missing.");
            effects.ValidateBindings();
            if (presentation == null || boardRoot == null || cellTemplate == null || currentPreview == null || nextPreview == null
                || totalScore == null || levelScore == null || goalScore == null || coinCount == null || dropCount == null || progress == null
                || pauseButton == null || hearts == null || hearts.Length != 3 || Array.Exists(hearts, h => h == null)
                || commandButtons == null || commandButtons.Length != 5 || itemGroup == null || bagButton == null || itemSlots == null || itemSlots.Length != 3)
                throw new InvalidOperationException("BattleView serialized bindings are missing.");
            var seen = new System.Collections.Generic.HashSet<RotationBattleCommand>();
            foreach (var button in commandButtons)
                if (button == null || !seen.Add(button.Command)) throw new InvalidOperationException("BattleView command bindings are invalid.");
            foreach (var slot in itemSlots) { if (slot == null) throw new InvalidOperationException("Missing battle item slot."); slot.ValidateBindings(true); }
            presentation.Validate();
            if (!(cellTemplate is RotationCellImage)) throw new InvalidOperationException("Battle cellTemplate requires RotationCellImage for tiled outline joins.");
        }
        public void Bind(RotationBattleController owner)
        {
            ValidateRuntimeBindings(); Unbind(); controller = owner;
            useItem = owner.UseItem;
            effects.Bind();
            if (itemSlots != null) foreach (var slot in itemSlots) if (slot != null) slot.SourceClicked += UseItemFromSlot;
            if (itemGroup != null) itemGroup.SetActive(false);
            if (bagButton != null) bagButton.gameObject.SetActive(false);
            cellTemplate.gameObject.SetActive(false);
            styledScore = resources.PrepareScore(presentation.ScoreStyle, totalScore);
            if (totalScore != null) totalScore.enabled = styledScore;
            board = new BoardPresenter(boardRoot, cellTemplate, presentation, owner.Items, ItemSprites);
            if (currentPreview != null) current = new BlockPreviewPresenter(currentPreview, cellTemplate, presentation, owner.Items, ItemSprites);
            if (nextPreview != null) next = new BlockPreviewPresenter(nextPreview, cellTemplate, presentation);
            if (bagButton != null) bagButton.onClick.AddListener(OpenBag);
            if (pauseButton != null) pauseButton.onClick.AddListener(Pause);
            if (commandButtons != null) foreach (var button in commandButtons) if (button != null)
            { button.Pressed += Press; button.Released += Release; }
        }
        public void ValidateRuntimeBindings()
        {
            if (effects == null) throw new InvalidOperationException("BattleView.effects is missing. Run Rotation/Effects/Setup And Validate.");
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
            var inventory = model.Inventory;
            if (itemGroup != null) itemGroup.SetActive(inventory.Length > 0);
            if (bagButton != null) { bagButton.gameObject.SetActive(inventory.Length > 0); bagButton.interactable = controller.CanOpenBag; }
            if (itemSlots != null) for (int i = 0; i < itemSlots.Length; i++) if (itemSlots[i] != null)
                itemSlots[i].Render(i < inventory.Length ? model.Items.Get(inventory[i].id) : null,
                    i < inventory.Length ? inventory[i].count : 0, ItemSprites, useItem,
                    i < inventory.Length && controller.CanUseItem(inventory[i].id));
            if (totalScore != null && styledScore) totalScore.text = presentation.ColoredScore(state.totalScore);
            if (levelScore != null) levelScore.text = state.levelScore.ToString(CultureInfo.InvariantCulture);
            if (goalScore != null) goalScore.text = model.Goal.ToString(CultureInfo.InvariantCulture);
            if (coinDisplays != null) foreach (var display in coinDisplays) if (display != null) display.SetActive(model.ShopEnabled);
            if (coinCount != null) { coinCount.gameObject.SetActive(model.ShopEnabled); coinCount.text = state.coins.ToString(CultureInfo.InvariantCulture); }
            if (dropCount != null) dropCount.text = model.DropsRemaining.ToString(CultureInfo.InvariantCulture);
            if (progress != null) { progress.minValue = 0; progress.maxValue = model.Goal; progress.SetValueWithoutNotify(Mathf.Clamp(state.levelScore, 0, model.Goal)); }
            effects.RefreshScore();
            if (hearts != null) for (int i = 0; i < hearts.Length; i++) if (hearts[i] != null) hearts[i].enabled = i < state.lives;
            current?.Render(visual != null && visual.Resolving ? null : state.current);
            string nextType = visual != null && visual.Resolving ? visual.NextPreview : state.next;
            next?.Render(new RotationPiece { type = nextType, color = nextType, shape = RotationShapes.Get(nextType) });
            board.Render(model, animation, animationProgress, visual);
        }
        public void ResetPresses() { if (commandButtons != null) foreach (var button in commandButtons) if (button != null) button.ResetPress(); }
        public void PlayClearEffects(RotationBattleEvent entry) => effects.Clear(entry, board);
        public void PlayHpLoss(int before, int after) => effects.HpLoss(before, after);
        private void UseItemFromSlot(RotationItemSlot slot, string id)
        {
            var position = effects.CaptureItemPosition(slot.IconTransform);
            if (controller != null && controller.TryUseItem(id)) effects.ItemUsed(position);
        }
        private void Update() => controller?.Tick(Time.unscaledDeltaTime);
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
            useItem = null; effects?.Unbind();
            board?.Dispose(); current?.Dispose(); next?.Dispose(); board = null; current = next = null;
        }
        private void OnDestroy() => Unbind();
        private void OnApplicationFocus(bool focused) { if (!focused) controller?.Pause(true); }
    }
}
