using System;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.UI;
using MiniGameKit.UI.Controls;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    public enum RotationStoreAction { BuyTab, SellTab, Product, Return }
    public readonly struct RotationStoreChoice
    {
        public RotationStoreAction Action { get; }
        public string ItemId { get; }
        public RotationStoreChoice(RotationStoreAction action, string id = null) { Action = action; ItemId = id; }
    }
    public sealed class StoreView : MonoBehaviour, IUIViewLifecycle
    {
        [SerializeField] private LoopScrollView list;
        [SerializeField] private RotationStoreItem itemTemplate;
        [SerializeField] private Button buyTab, sellTab, returnButton;
        [SerializeField] private Image buyBackground, sellBackground;
        [SerializeField] private TMP_Text coins;
        [SerializeField] private CanvasGroup interaction;
        private TaskCompletionSource<RotationStoreChoice> pending;
        private readonly CancellationTokenSource closed = new CancellationTokenSource();
        private bool listBound;
        public CancellationToken ClosedToken => closed.Token;
        public void ValidateBindings()
        {
            if (list == null || itemTemplate == null || buyTab == null || sellTab == null || returnButton == null
                || buyBackground == null || sellBackground == null || coins == null || interaction == null
                || itemTemplate.GetComponent<TemplateRootCell>() == null)
                throw new InvalidOperationException("StoreView requires serialized page/list bindings.");
            itemTemplate.ValidateBindings();
        }
        public void Render(RotationBattleController owner, RotationAtlasSprites itemSprites, RotationAtlasSprites storeSprites, bool selling, bool keepPosition)
        {
            ValidateBindings(); itemTemplate.gameObject.SetActive(false);
            coins.text = owner.Snapshot.coins.ToString();
            SetBackground(buyBackground, storeSprites.Get(selling ? "tab_unselected" : "tab_selected"));
            SetBackground(sellBackground, storeSprites.Get(selling ? "tab_selected" : "tab_unselected"));
            var products = selling ? Array.Empty<RotationItemDefinition>() : owner.ShopItems;
            list.SetItemCount(products.Length, (root, index) => Cell(root).Render(products[index], owner, itemSprites, Product), root => Cell(root).Clear(), keepPosition);
            listBound = true;
        }
        private static RotationStoreItem Cell(RectTransform root) => root.GetComponent<RotationStoreItem>()
            ?? throw new InvalidOperationException("Store template is missing RotationStoreItem.");
        private static void SetBackground(Image image, Sprite sprite) { image.sprite = sprite; image.enabled = sprite != null; }
        public void SetInteraction(bool enabled) { interaction.interactable = enabled; interaction.blocksRaycasts = enabled; }
        public async Task<RotationStoreChoice> WaitForActionAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); var request = new TaskCompletionSource<RotationStoreChoice>(); pending = request;
            buyTab.onClick.AddListener(Buy); sellTab.onClick.AddListener(Sell); returnButton.onClick.AddListener(Return);
            try { using (token.Register(() => request.TrySetCanceled())) return await request.Task; }
            finally { buyTab.onClick.RemoveListener(Buy); sellTab.onClick.RemoveListener(Sell); returnButton.onClick.RemoveListener(Return); pending = null; }
        }
        private void Buy() => pending?.TrySetResult(new RotationStoreChoice(RotationStoreAction.BuyTab));
        private void Sell() => pending?.TrySetResult(new RotationStoreChoice(RotationStoreAction.SellTab));
        private void Return() => pending?.TrySetResult(new RotationStoreChoice(RotationStoreAction.Return));
        private void Product(string id) => pending?.TrySetResult(new RotationStoreChoice(RotationStoreAction.Product, id));
        public void Unbind()
        {
            if (!closed.IsCancellationRequested) closed.Cancel(); pending?.TrySetCanceled();
            if (listBound && list != null) list.Clear(); listBound = false;
        }
        private void OnDisable() => Unbind();
        private void OnDestroy() { Unbind(); closed.Dispose(); }
    }
}
