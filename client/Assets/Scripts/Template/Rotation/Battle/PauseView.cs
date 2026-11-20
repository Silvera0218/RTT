using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.UI;
using MiniGameKit.UI.Controls;
using Rotation.Levels;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    public enum PauseAction { Continue, ReturnHall, Close }

    [DisallowMultipleComponent]
    public sealed class PauseView : MonoBehaviour, IUIViewLifecycle
    {
        [SerializeField] private Button continueButton, returnButton, closeButton;
        [SerializeField] private Image mask;
        [SerializeField] private Button itemTab, specialTab;
        [SerializeField] private Image itemTabImage, specialTabImage;
        [SerializeField] private Sprite tabSelected, tabUnselected, cellSelected, cellUnselected;
        [SerializeField] private ScrollRect scroll;
        [SerializeField] private LoopScrollView list;
        [SerializeField] private RotationPauseDemoCell itemTemplate;
        [SerializeField] private TMP_Text itemName, description, demoStatus;
        [SerializeField] private RectTransform demoRoot;
        [SerializeField] private RectMask2D demoClip;
        [SerializeField] private Image cellTemplate;
        private readonly string[] remembered = new string[2];
        private readonly Dictionary<RectTransform, RotationPauseDemoCell> cells = new Dictionary<RectTransform, RotationPauseDemoCell>();
        private RotationPauseEntry[][] categories;
        private RotationBattlePresentation presentation;
        private RotationAtlasSprites itemSprites;
        private RotationPauseDemoController demo;
        private string selectedId;
        private int category;
        private bool focused = true, background, skipDelta = true;
        private TaskCompletionSource<PauseAction> pending;

        public void ValidateBindings()
        {
            if (continueButton == null || returnButton == null || closeButton == null || mask == null || !mask.raycastTarget)
                throw new InvalidOperationException("PauseView requires serialized buttons and input mask.");
            foreach (var button in new[] { continueButton, returnButton, closeButton })
                if (button.targetGraphic == null || !button.targetGraphic.raycastTarget)
                    throw new InvalidOperationException("PauseView button raycast missing: " + button.name);
            if (continueButton == returnButton || continueButton == closeButton || returnButton == closeButton)
                throw new InvalidOperationException("PauseView buttons must have distinct bindings.");
            if (itemTab == null || specialTab == null || itemTabImage == null || specialTabImage == null
                || itemTab.targetGraphic != itemTabImage || specialTab.targetGraphic != specialTabImage
                || !itemTabImage.raycastTarget || !specialTabImage.raycastTarget
                || tabSelected == null || tabUnselected == null || cellSelected == null || cellUnselected == null
                || scroll == null || list == null || itemTemplate == null || itemName == null || description == null
                || demoStatus == null || demoRoot == null || demoClip == null || !demoRoot.IsChildOf(demoClip.transform)
                || cellTemplate == null || !(cellTemplate is RotationCellImage) || cellTemplate.raycastTarget || cellTemplate.gameObject.activeSelf
                || itemTemplate.gameObject.activeSelf || !scroll.horizontal || scroll.vertical)
                throw new InvalidOperationException("PauseView demo bindings are missing or invalid.");
            itemTemplate.ValidateBindings();
        }

        public void BindDemo(RotationLevelDocument levels, RotationBattleRules rules, RotationItemCatalog items,
            int stage, RotationAtlasSprites sprites, RotationBattlePresentation presentation)
        {
            ValidateBindings(); StopDemo();
            demoStatus.text = ""; demoStatus.gameObject.SetActive(false);
            itemSprites = sprites ?? throw new ArgumentNullException(nameof(sprites));
            this.presentation = presentation;
            categories = new[] { RotationPauseEntry.Tools(items), RotationPauseEntry.Blocks(levels, stage) };
            specialTab.gameObject.SetActive(categories[1].Length > 0);
            remembered[0] = remembered[1] = null;
            itemName.enableWordWrapping = false; itemName.overflowMode = TextOverflowModes.Overflow;
            description.enableWordWrapping = true; description.enableAutoSizing = true;
            description.fontSizeMin = 30; description.fontSizeMax = 48;
            var board = new BoardPresenter(demoRoot, cellTemplate, presentation, items, sprites);
            demo = new RotationPauseDemoController(board, levels, rules, items, presentation, stage);
            itemTab.onClick.AddListener(ShowItems); specialTab.onClick.AddListener(ShowSpecial);
            focused = Application.isFocused; background = false; skipDelta = true; ShowCategory(0);
        }
        private void ShowItems() => ShowCategory(0);
        private void ShowSpecial() => ShowCategory(1);
        private void ShowCategory(int value)
        {
            if (demo == null) return;
            category = value;
            itemTabImage.sprite = value == 0 ? tabSelected : tabUnselected;
            specialTabImage.sprite = value == 1 ? tabSelected : tabUnselected;
            var entries = categories[value];
            selectedId = remembered[value] ?? (entries.Length > 0 ? entries[0].Id : null);
            list.SetItemCount(entries.Length, BindCell, RecycleCell, false);
            scroll.StopMovement();
            if (selectedId == null)
            { demo.Stop(); demoRoot.gameObject.SetActive(false); itemName.text = ""; description.text = "暂无已解锁内容"; return; }
            SelectItem(selectedId);
            list.ScrollToIndex(Array.FindIndex(entries, i => i.Id == selectedId), true);
        }
        private RotationPauseDemoCell Cell(RectTransform root)
        {
            if (!cells.TryGetValue(root, out var cell))
            {
                cell = root.GetComponent<RotationPauseDemoCell>();
                if (cell == null) throw new InvalidOperationException("Pause list cell is missing RotationPauseDemoCell.");
                cells.Add(root, cell);
            }
            return cell;
        }
        private void BindCell(RectTransform root, int index)
            => Cell(root).Bind(categories[category][index], itemSprites, presentation, categories[category][index].Id == selectedId,
                cellSelected, cellUnselected, SelectItem);
        private void RecycleCell(RectTransform root) => Cell(root).Clear();
        private void SelectItem(string id)
        {
            if (demo == null) return;
            var entry = Array.Find(categories[category], i => i.Id == id);
            if (entry == null) return;
            selectedId = remembered[category] = id; itemName.text = entry.Name; description.text = entry.Description;
            list.SetItemCount(categories[category].Length, BindCell, RecycleCell, true);
            demoRoot.gameObject.SetActive(entry.Block != RotationPauseBlock.None || RotationPauseDemoScene.RequiresBoardDemo(entry.Item));
            try { demo.Select(entry); }
            catch (Exception error)
            { FailDemo(error); }
        }
        private void Update()
        {
            if (demo == null || background || !focused) return;
            float delta = skipDelta ? 0 : Mathf.Min(Time.unscaledDeltaTime, .1f); skipDelta = false;
            try { demo.Tick(delta); }
            catch (Exception error) { FailDemo(error); return; }
        }
        private void FailDemo(Exception error)
        { demo.Stop(); demoRoot.gameObject.SetActive(false); description.text += "\n演示暂不可用"; Debug.LogError("[Rotation.Pause.Demo] " + selectedId + ": " + error); }
        private void OnApplicationPause(bool paused) { background = paused; skipDelta = true; }
        private void OnApplicationFocus(bool hasFocus) { focused = hasFocus; skipDelta = true; }
        private void OnRectTransformDimensionsChange() { demo?.Invalidate(); }
        private void StopDemo()
        {
            itemTab?.onClick.RemoveListener(ShowItems); specialTab?.onClick.RemoveListener(ShowSpecial);
            if (categories != null) list.SetItemCount(0, BindCell, RecycleCell, false);
            demo?.Dispose(); demo = null; categories = null; itemSprites = null; presentation = null; selectedId = null;
            foreach (var cell in cells.Values) if (cell != null) cell.Clear();
            cells.Clear();
        }

        public async Task<PauseAction> WaitForActionAsync(CancellationToken token)
        {
            ValidateBindings(); token.ThrowIfCancellationRequested();
            if (pending != null) throw new InvalidOperationException("PauseView already has a pending action.");
            var request = new TaskCompletionSource<PauseAction>(); pending = request;
            continueButton.onClick.AddListener(Continue);
            returnButton.onClick.AddListener(Return);
            closeButton.onClick.AddListener(Close);
            try { using (token.Register(() => request.TrySetCanceled())) return await request.Task; }
            finally
            {
                continueButton.onClick.RemoveListener(Continue);
                returnButton.onClick.RemoveListener(Return);
                closeButton.onClick.RemoveListener(Close);
                pending = null;
            }
        }
        private void Continue() => pending?.TrySetResult(PauseAction.Continue);
        private void Return() => pending?.TrySetResult(PauseAction.ReturnHall);
        private void Close() => pending?.TrySetResult(PauseAction.Close);
        public void Unbind() { StopDemo(); pending?.TrySetCanceled(); }
        private void OnDisable() => Unbind();
        private void OnDestroy() => Unbind();
    }
}
