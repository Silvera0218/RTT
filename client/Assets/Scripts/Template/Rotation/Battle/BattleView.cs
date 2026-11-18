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
        [SerializeField] private RotationItemRewardFeedback itemReward;
        [SerializeField] private RotationTutorialView tutorial;
        public RotationScoreFeedback ScoreFeedback => scoreFeedback;
        public RotationItemRewardFeedback ItemReward => itemReward;
        public RotationBattleEffects Effects => effects;
        private readonly Action<string>[] useItems = new Action<string>[3];
        [SerializeField] private RectTransform boardRoot;
        [SerializeField] private Image cellTemplate;
        [SerializeField] private RectTransform currentPreview;
        [SerializeField] private RectTransform nextPreview;
        [SerializeField] private TMP_Text totalScore, levelScore, goalScore, dropCount;
        [SerializeField] private Slider progress;
        [SerializeField] private Image[] hearts;
        [SerializeField] private Button pauseButton;
        [SerializeField] private RotationBattleCommandButton[] sharedCommands;
        [SerializeField] private RotationBattleCommandButton fastDropA, fastDropB;
        [SerializeField] private GameObject itemGroup;
        [SerializeField] private RotationItemSlot[] itemSlots;
        private readonly RotationBattleCommandButton[] commandButtons = new RotationBattleCommandButton[4];
        private BattleLayout activeLayout;
        public RotationAtlasSprites ItemSprites { get; set; }
        private RotationBattleController controller;
        private BoardPresenter board;
        private BlockPreviewPresenter current, next;
        private bool styledScore;
        private bool hudReady;
        private Color dropCountBaseColor = Color.white;
        private bool dropCountColorCached;
        private Vector3 dropCountBasePos;
        private bool dropCountBasePosCached;
        private float dropCountShakeUntil = -1f;
        private const float DropCountWarnBelow = 5f;
        private const float DropCountShakeSeconds = 0.28f;
        private int rewardSlot = -1;
        private int renderedTotal, renderedLevel, renderedGoal, renderedDrops, renderedLives;
        private readonly char[] scoreBuffer = new char[240];
        private readonly char[] numberBuffer = new char[11];
        private readonly RotationResourceDiagnostics resources = new RotationResourceDiagnostics("UIPrefab/BattleView");
        public RotationBattlePresentation Presentation => presentation;
        public RectTransform BoardArea => boardRoot;
        public TMP_FontAsset UIFont => tutorial != null ? tutorial.UIFont : null;
        public void ValidateBindings()
        {
            if (tutorial == null) throw new InvalidOperationException("Battle tutorial overlay is missing.");
            tutorial.ValidateBindings();
            if (effects == null) throw new InvalidOperationException("Battle effect presenter is missing.");
            effects.ValidateBindings();
            if (scoreFeedback == null) throw new InvalidOperationException("Battle score feedback is missing.");
            scoreFeedback.ValidateBindings();
            if (itemReward == null) throw new InvalidOperationException("Battle item reward feedback is missing.");
            itemReward.ValidateBindings();
            if (presentation == null || boardRoot == null || cellTemplate == null || currentPreview == null || nextPreview == null
                || totalScore == null || levelScore == null || goalScore == null || dropCount == null || progress == null
                || pauseButton == null || hearts == null || hearts.Length != 3 || Array.Exists(hearts, h => h == null)
                || itemGroup == null)
                throw new InvalidOperationException("BattleView serialized bindings are missing.");
            ValidateLayouts();
            presentation.Validate();
            if (!(cellTemplate is RotationCellImage)) throw new InvalidOperationException("Battle cellTemplate requires RotationCellImage for tiled outline joins.");
        }
        private void ValidateLayouts()
        {
            if (sharedCommands == null || sharedCommands.Length != 3 || fastDropA == null || fastDropB == null
                || fastDropA == fastDropB || fastDropA.Command != RotationBattleCommand.HardDrop || fastDropB.Command != RotationBattleCommand.HardDrop
                || itemGroup == null || itemSlots == null || itemSlots.Length != 3)
                throw new InvalidOperationException("BattleView requires left, right and rotate commands, two fast drops and one inventory.");
            var seen = new System.Collections.Generic.HashSet<RotationBattleCommand>();
            foreach (var button in sharedCommands)
                if (button == null || !button.transform.IsChildOf(transform)
                    || (button.Command != RotationBattleCommand.Left && button.Command != RotationBattleCommand.Right && button.Command != RotationBattleCommand.Rotate)
                    || !Enum.IsDefined(typeof(RotationBattleCommand), button.Command) || !seen.Add(button.Command))
                    throw new InvalidOperationException("BattleView shared command bindings are invalid.");
            if (!fastDropA.transform.IsChildOf(transform) || !fastDropB.transform.IsChildOf(transform))
                throw new InvalidOperationException("BattleView fast drop buttons must belong to the view.");
            var slots = new System.Collections.Generic.HashSet<RotationItemSlot>();
            foreach (var slot in itemSlots)
            {
                if (slot == null || !slots.Add(slot) || !slot.transform.IsChildOf(itemGroup.transform))
                    throw new InvalidOperationException("BattleView item slot bindings are invalid.");
                slot.ValidateBindings(true, requireUsage: true);
            }
        }
        public void Bind(RotationBattleController owner, BattleLayout layout = BattleLayout.A)
        {
            ValidateRuntimeBindings(); Unbind();
            if (layout != BattleLayout.A && layout != BattleLayout.B) throw new ArgumentOutOfRangeException(nameof(layout));
            activeLayout = layout;
            Array.Copy(sharedCommands, commandButtons, sharedCommands.Length);
            commandButtons[3] = layout == BattleLayout.A ? fastDropA : fastDropB;
            fastDropA.gameObject.SetActive(layout == BattleLayout.A); fastDropB.gameObject.SetActive(layout == BattleLayout.B);
            controller = owner;
            if (pauseButton != null) pauseButton.gameObject.SetActive(!owner.IsTutorial);
            effects.Bind(!owner.IsTutorial);
            tutorial.Bind(owner, boardRoot.GetComponentInParent<Canvas>());
            for (int i = 0; i < itemSlots.Length; i++)
            {
                int index = i;
                useItems[i] = _ => controller?.UseItem(index);
            }
            if (itemGroup != null) itemGroup.SetActive(false);
            cellTemplate.gameObject.SetActive(false);
            styledScore = resources.PrepareScore(presentation.ScoreStyle, totalScore);
            hudReady = false;
            if (totalScore != null) totalScore.enabled = styledScore;
            board = new BoardPresenter(boardRoot, cellTemplate, presentation, owner.Items, ItemSprites, verticalOffsetCells: 5);
            if (currentPreview != null) current = new BlockPreviewPresenter(currentPreview, cellTemplate, presentation, owner.Items, ItemSprites);
            if (nextPreview != null) next = new BlockPreviewPresenter(nextPreview, cellTemplate, presentation);
            if (pauseButton != null) pauseButton.onClick.AddListener(Pause);
            if (commandButtons != null) foreach (var button in commandButtons) if (button != null)
            {
                button.gameObject.SetActive(!owner.IsTutorial || button.Command != RotationBattleCommand.Rotate);
                button.Pressed += Press; button.Released += Release;
            }
        }
        internal void Prewarm(RotationBattleSimulation model)
        {
            board.Prewarm(model); scoreFeedback.BeginSession(model.PresentationState.levelScore, model.Goal, model.BoardCapacity);
            RotationItemSlot.PrewarmHint();
            if (model.ItemsEnabled) itemReward.Prewarm();
        }
        public void ValidateRuntimeBindings()
        {
            if (tutorial == null) throw new InvalidOperationException("BattleView.tutorial is missing. Rebind Rotation/Battle prefabs.");
            tutorial.ValidateBindings();
            if (effects == null) throw new InvalidOperationException("BattleView.effects is missing. Run Rotation/Effects/Setup And Validate.");
            if (scoreFeedback == null) throw new InvalidOperationException("BattleView.scoreFeedback is missing. Run Rotation/Audio/Setup And Validate.");
            scoreFeedback.ValidateBindings();
            if (itemReward == null) throw new InvalidOperationException("BattleView.itemReward is missing. Rebind Rotation/Items prefabs.");
            itemReward.ValidateBindings();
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
            if (itemGroup != null) itemGroup.SetActive(model.ItemsEnabled);
            int itemAdVisibleMask = 0;
            if (model.ItemsEnabled && itemSlots != null) for (int i = 0; i < itemSlots.Length; i++) if (itemSlots[i] != null)
            {
                var item = model.Items.AtSlot(i);
                int quantity = item == null ? 0 : model.ItemCount(item.Id);
                if (item != null) quantity = itemReward.DisplayCount(item.Id, quantity);
                itemSlots[i].Render(item, quantity, ItemSprites, useItems[i], controller.CanUseItem(i),
                    showQuantity: false, showUsage: true, adRetry: controller.HasItemAdRetry(item?.Id));
                if (item != null && quantity <= 0 && !controller.HasItemAdRetry(item.Id)
                    && itemSlots[i].gameObject.activeInHierarchy)
                    itemAdVisibleMask |= 1 << i;
            }
            controller.ObserveItemAdPlacement(itemAdVisibleMask);
            // The model settles the whole chain before its animations play. Keep pending
            // awards out of both HUD numbers until their score particles arrive.
            int displayedLevel = visual != null && visual.Resolving ? scoreFeedback.DisplayedScore : state.levelScore;
            int displayedTotal = state.totalScore - state.levelScore + displayedLevel;
            if (totalScore != null && styledScore && (!hudReady || renderedTotal != displayedTotal))
                totalScore.SetCharArray(scoreBuffer, 0, presentation.ScoreStyle.Format(displayedTotal, scoreBuffer));
            if (levelScore != null && (!hudReady || renderedLevel != displayedLevel)) RotationScoreStyle.SetNumber(levelScore, displayedLevel, numberBuffer);
            if (goalScore != null && (!hudReady || renderedGoal != model.Goal)) RotationScoreStyle.SetNumber(goalScore, model.Goal, numberBuffer);
            if (dropCount != null && (!hudReady || renderedDrops != model.DropsRemaining))
            {
                int drops = model.DropsRemaining;
                RotationScoreStyle.SetNumber(dropCount, drops, numberBuffer);
                if (!dropCountColorCached) { dropCountBaseColor = dropCount.color; dropCountColorCached = true; }
                dropCount.color = drops < DropCountWarnBelow ? new Color(1f, 0.22f, 0.22f, dropCountBaseColor.a) : dropCountBaseColor;
                if (hudReady && renderedDrops != drops) BeginDropCountShake();
            }
            TickDropCountShake();
            effects.RefreshScore();
            if (hearts != null && (!hudReady || renderedLives != state.lives))
                for (int i = 0; i < hearts.Length; i++) if (hearts[i] != null) hearts[i].enabled = i < state.lives;
            renderedTotal = displayedTotal; renderedLevel = displayedLevel; renderedGoal = model.Goal;
            renderedDrops = model.DropsRemaining; renderedLives = state.lives; hudReady = true;
            current?.Render(visual != null && visual.Resolving ? null : state.current);
            string nextType = visual != null && visual.Resolving ? visual.NextPreview : state.next;
            next?.RenderNext(nextType,
                visual != null && visual.Resolving ? visual.NextPreviewColor : state.nextColor);
            board.Render(model, animation, animationProgress, visual);
            tutorial.Render(model, visual != null && visual.Resolving, board, commandButtons, visual?.ActiveOffsetY ?? 0);
        }
        private void BeginDropCountShake()
        {
            if (dropCount == null) return;
            if (!dropCountBasePosCached)
            {
                dropCountBasePos = dropCount.rectTransform.anchoredPosition3D;
                dropCountBasePosCached = true;
            }
            dropCountShakeUntil = Time.unscaledTime + DropCountShakeSeconds;
        }

        private void TickDropCountShake()
        {
            if (dropCount == null || !dropCountBasePosCached || dropCountShakeUntil < 0) return;
            float remain = dropCountShakeUntil - Time.unscaledTime;
            if (remain <= 0f)
            {
                dropCount.rectTransform.anchoredPosition3D = dropCountBasePos;
                dropCountShakeUntil = -1f;
                return;
            }
            float t = 1f - remain / DropCountShakeSeconds;
            float amp = (1f - t) * 10f;
            float wobble = Mathf.Sin(t * 42f) * amp;
            dropCount.rectTransform.anchoredPosition3D = dropCountBasePos + new Vector3(wobble, Mathf.Cos(t * 35f) * amp * 0.35f, 0f);
        }
        public bool TickProjection(float delta) => board != null && board.TickProjection(delta);
        internal void RefreshParticles() => board?.RefreshParticles();
        internal void BeginAxisTurn(bool successful) => board?.BeginAxisTurn(successful);
        internal void CompleteAxisTurn() => board?.CompleteAxisTurn();
        internal void CancelAxisFeedback() => board?.CancelAxisFeedback();
        internal void CaptureFall(RotationBattleSimulation model, float offset) => board?.CaptureFall(model, offset);
        internal void PlayLandingParticles(RotationBattleEvent entry, int distance) => board?.PlayLandingParticles(entry, distance);
        public void ResetFallEffects() => board?.ResetFallEffects();
        public bool AdjustZoom(float factor) => board != null && board.AdjustZoom(factor);
        public void PlayItemReward(string id)
        {
            StopItemFeedback(); rewardSlot = -1;
            if (string.IsNullOrEmpty(id) || controller == null || !controller.ItemsEnabled) return;
            // First unlock happens on entering level 2; prepare the reward only now.
            if (itemGroup != null) itemGroup.SetActive(true);
            itemReward.Prewarm();
            for (int i = 0; i < itemSlots.Length; i++)
            {
                var item = controller.Items.AtSlot(i);
                if (item?.Id == id)
                {
                    if (itemReward.Begin(id, ItemSprites?.Get(item.SpriteName), itemSlots[i].IconTransform)) rewardSlot = i;
                    return;
                }
            }
        }
        internal void ItemRewardArrived()
        {
            // Only the committed reward flight can trigger a pop: binding, restoring a save,
            // ad retry credit and failed-save rollback must never masquerade as acquisition.
            if (rewardSlot >= 0 && itemSlots != null && rewardSlot < itemSlots.Length)
                itemSlots[rewardSlot]?.PlayQuantityReward();
            rewardSlot = -1;
        }
        internal void SetItemHint(int slot, float scale)
        {
            if (itemSlots == null) return;
            if (itemReward != null && itemReward.IsBusy) slot = -1;
            for (int i = 0; i < itemSlots.Length; i++) itemSlots[i]?.SetHintScale(i == slot ? scale : 0);
        }
        internal void TickItemFeedback(float delta)
        { if (itemSlots != null) foreach (var slot in itemSlots) slot?.TickItemFeedback(delta); }
        internal void StopItemFeedback()
        { if (itemSlots != null) foreach (var slot in itemSlots) slot?.StopItemFeedback(); }
        public void ResetPresses() { if (commandButtons != null) foreach (var button in commandButtons) if (button != null) button.ResetPress(); }
        public void PlayClearEffects(RotationBattleEvent entry)
        {
            board?.PlayClearDots(entry); effects.Clear(entry, board);
            if (controller?.IsTutorial != true) scoreFeedback.BeginClear(entry, board, presentation);
        }
        internal void FollowClearEffects() => effects.FollowClear(board);
        public void PlayHpLoss(int before, int after) => effects.HpLoss(before, after);
        public void ShowTutorialCompletionRetry() => tutorial.ShowCompletionRetry();
        public void ShowTutorialInputRetry() => tutorial.ShowInputRetry();
        public void PlayItemUsed(string id)
        {
            if (string.IsNullOrEmpty(id) || controller == null || !controller.ItemsEnabled) return;
            for (int i = 0; i < itemSlots.Length; i++)
            {
                if (controller.Items.AtSlot(i)?.Id != id || itemSlots[i] == null) continue;
                effects.ItemUsed(effects.CaptureItemPosition(itemSlots[i].IconTransform));
                return;
            }
        }
        // EventSystem gathers all pointer callbacks in Update; resolve them before this frame renders.
        private void LateUpdate() => controller?.Tick(Time.unscaledDeltaTime);
        private void OnRectTransformDimensionsChange() => controller?.InvalidateLayout();
        private void Pause() => controller?.RequestPause();
        private void Press(RotationBattleCommandButton button, int pointer) => controller?.Press(button, pointer);
        private void Release(RotationBattleCommandButton button) => controller?.Release(button);
        public void Unbind()
        {
            if (dropCount != null && dropCountColorCached) dropCount.color = dropCountBaseColor;
            if (dropCount != null && dropCountBasePosCached) dropCount.rectTransform.anchoredPosition3D = dropCountBasePos;
            dropCountColorCached = dropCountBasePosCached = false;
            dropCountShakeUntil = -1f;
            hudReady = false;
            rewardSlot = -1;
            pauseButton?.onClick.RemoveListener(Pause);
            if (itemSlots != null) foreach (var slot in itemSlots) if (slot != null) slot.Clear();
            if (commandButtons != null) foreach (var button in commandButtons) if (button != null)
            { button.Pressed -= Press; button.Released -= Release; button.ResetPress(); }
            controller = null;
            itemReward?.Cancel();
            tutorial?.Unbind();
            scoreFeedback?.Cancel();
            Array.Clear(useItems, 0, useItems.Length); effects?.Unbind();
            board?.Dispose(); current?.Dispose(); next?.Dispose(); board = null; current = next = null;
            Array.Clear(commandButtons, 0, commandButtons.Length);
        }
        private void OnDestroy() => Unbind();
        private void OnDisable() { rewardSlot = -1; controller?.SuspendItemHints(); }
        private void OnApplicationFocus(bool focused) => controller?.SetApplicationFocus(focused);
        private void OnApplicationPause(bool paused) => controller?.SetApplicationPaused(paused);
    }
}
