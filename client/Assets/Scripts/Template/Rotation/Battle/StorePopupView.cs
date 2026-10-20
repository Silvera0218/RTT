using System;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    public sealed class StorePopupView : MonoBehaviour, IUIViewLifecycle
    {
        [SerializeField] private Image icon, mask;
        [SerializeField] private TMP_Text itemName, description, ownedCount, cost;
        [SerializeField] private Button buyButton, closeButton;
        private TaskCompletionSource<bool> pending;
        private bool busy;
        private readonly CancellationTokenSource closed = new CancellationTokenSource();
        public CancellationToken ClosedToken => closed.Token;
        public void ValidateBindings()
        {
            if (icon == null || mask == null || !mask.raycastTarget || itemName == null || description == null || ownedCount == null || cost == null
                || buyButton == null || closeButton == null || buyButton.targetGraphic == null || closeButton.targetGraphic == null
                || !buyButton.targetGraphic.raycastTarget || !closeButton.targetGraphic.raycastTarget)
                throw new InvalidOperationException("StorePopupView requires serialized bindings and input mask.");
        }
        public void Render(string id, RotationBattleController owner, RotationAtlasSprites sprites)
        {
            ValidateBindings(); icon.enabled = false; icon.sprite = null;
            var item = owner.Items.Get(id) ?? throw new InvalidOperationException("Unknown store item: " + id);
            itemName.text = item.Name; description.text = item.Description; ownedCount.text = owner.OwnedItemCount(id).ToString();
            cost.text = owner.TryGetBuyPrice(id, out int price) ? price.ToString() : "价格超限";
            buyButton.interactable = owner.CanBuyItem(id); closeButton.interactable = true; busy = false;
            var sprite = sprites?.Get(item.SpriteName); if (sprite != null) { icon.sprite = sprite; icon.enabled = true; }
        }
        public async Task<bool> WaitForChoiceAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); var request = new TaskCompletionSource<bool>(); pending = request;
            buyButton.onClick.AddListener(Buy); closeButton.onClick.AddListener(Close);
            try { using (token.Register(() => request.TrySetCanceled())) return await request.Task; }
            finally { buyButton.onClick.RemoveListener(Buy); closeButton.onClick.RemoveListener(Close); pending = null; }
        }
        private void Buy()
        {
            if (busy || !buyButton.interactable || pending == null) return;
            busy = true; buyButton.interactable = closeButton.interactable = false; pending.TrySetResult(true);
        }
        private void Close() { if (!busy) pending?.TrySetResult(false); }
        public void Unbind()
        { if (!closed.IsCancellationRequested) closed.Cancel(); pending?.TrySetCanceled(); if (icon != null) { icon.enabled = false; icon.sprite = null; } }
        private void OnDisable() => Unbind();
        private void OnDestroy() { Unbind(); closed.Dispose(); }
    }
}
