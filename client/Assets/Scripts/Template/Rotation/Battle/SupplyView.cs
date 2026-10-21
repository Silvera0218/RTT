using System;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Ads;
using MiniGameKit.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    public enum RotationSupplyAction { Select, Confirm, Refresh, Next, Store }
    public readonly struct RotationSupplyChoice
    {
        public RotationSupplyAction Action { get; }
        public string ItemId { get; }
        public RotationSupplyChoice(RotationSupplyAction action, string id = null) { Action = action; ItemId = id; }
    }
    [DisallowMultipleComponent]
    public sealed class SupplyView : MonoBehaviour, IUIViewLifecycle
    {
        [SerializeField] private RotationItemSlot[] options;
        [SerializeField] private Button confirmButton, refreshButton, nextButton, storeButton;
        [SerializeField] private GameObject coinArea;
        [SerializeField] private CanvasGroup interaction;
        [SerializeField] private TMP_Text coinCount, refreshText;
        [SerializeField] private RewardedAdSettings adSettings;
        private readonly CancellationTokenSource closed = new CancellationTokenSource();
        private TaskCompletionSource<RotationSupplyChoice> pending;
        private bool focused, paused, busy;
        public RewardedAdSettings AdSettings => adSettings;
        public CancellationToken ClosedToken => closed.Token;
        private void Awake() { focused = Application.isFocused; }
        public void ValidateBindings()
        {
            if (options == null || options.Length != 3 || confirmButton == null || refreshButton == null || nextButton == null || coinCount == null || refreshText == null || adSettings == null || storeButton == null || coinArea == null || interaction == null)
                throw new InvalidOperationException("SupplyView requires serialized bindings.");
            foreach (var slot in options) { if (slot == null) throw new InvalidOperationException("Supply option missing."); slot.ValidateBindings(true, requireCount: false); }
            foreach (var button in new[] { confirmButton, refreshButton, nextButton })
                if (button.targetGraphic == null || !button.targetGraphic.raycastTarget) throw new InvalidOperationException("Supply button graphic missing.");
        }
        public void Render(RotationSupplyState state, int coins, RotationItemCatalog catalog, RotationAtlasSprites sprites, bool isBusy = false)
        {
            ValidateBindings(); busy = isBusy; coinCount.text = coins.ToString();
            coinArea.SetActive(catalog.ShopEnabled); storeButton.gameObject.SetActive(catalog.ShopEnabled); storeButton.interactable = !busy;
            for (int i = 0; i < 3; i++)
            {
                var item = catalog.IsVisible(state.options[i]) ? catalog.Get(state.options[i]) : null;
                options[i].Render(item, 1, sprites, Select, !busy && !state.claimed,
                    item?.Id == (state.claimed ? state.received : state.selected), item != null && item.UnlockStage == state.levelIndex, showQuantity: false);
            }
            confirmButton.gameObject.SetActive(!state.claimed); refreshButton.gameObject.SetActive(!state.claimed); nextButton.gameObject.SetActive(state.claimed);
            confirmButton.interactable = !busy && !string.IsNullOrEmpty(state.selected);
            refreshButton.interactable = !busy && (state.freeRefreshes > 0 || state.adRefreshes > 0); nextButton.interactable = !busy;
            refreshText.text = state.freeRefreshes > 0 ? "免费刷新（" + state.freeRefreshes + "）" : "广告刷新（" + state.adRefreshes + "）";
        }
        public async Task<RotationSupplyChoice> WaitForActionAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var request = new TaskCompletionSource<RotationSupplyChoice>(); pending = request;
            confirmButton.onClick.AddListener(Confirm); refreshButton.onClick.AddListener(Refresh); nextButton.onClick.AddListener(Next); storeButton.onClick.AddListener(Store);
            try { using (token.Register(() => request.TrySetCanceled())) return await request.Task; }
            finally { confirmButton.onClick.RemoveListener(Confirm); refreshButton.onClick.RemoveListener(Refresh); nextButton.onClick.RemoveListener(Next); storeButton.onClick.RemoveListener(Store); pending = null; }
        }
        public void SetInteraction(bool enabled) { interaction.interactable = enabled; interaction.blocksRaycasts = enabled; }
        private void Store() { if (!busy && storeButton.gameObject.activeSelf) pending?.TrySetResult(new RotationSupplyChoice(RotationSupplyAction.Store)); }
        private void Select(string id) { if (!busy) pending?.TrySetResult(new RotationSupplyChoice(RotationSupplyAction.Select, id)); }
        private void Confirm() { if (!busy) pending?.TrySetResult(new RotationSupplyChoice(RotationSupplyAction.Confirm)); }
        private void Refresh() { if (!busy) pending?.TrySetResult(new RotationSupplyChoice(RotationSupplyAction.Refresh)); }
        private void Next() { if (!busy) pending?.TrySetResult(new RotationSupplyChoice(RotationSupplyAction.Next)); }
        public async Task WaitForForegroundAsync(CancellationToken token)
        { while (!focused || paused || !isActiveAndEnabled) { token.ThrowIfCancellationRequested(); await Task.Yield(); } token.ThrowIfCancellationRequested(); }
        private void OnApplicationFocus(bool value) { focused = value; }
        private void OnApplicationPause(bool value) { paused = value; }
        public void Unbind() { if (!closed.IsCancellationRequested) closed.Cancel(); pending?.TrySetCanceled(); }
        private void OnDisable() => Unbind();
        private void OnDestroy() { Unbind(); closed.Dispose(); }
    }
}
