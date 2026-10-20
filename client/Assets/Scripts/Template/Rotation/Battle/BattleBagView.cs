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
    [DisallowMultipleComponent]
    public sealed class BattleBagView : MonoBehaviour, IUIViewLifecycle
    {
        [SerializeField] private Button background, closeButton;
        [SerializeField] private RotationItemSlot[] quickSlots;
        [SerializeField] private RotationItemSlot reserveTemplate;
        [SerializeField] private ScrollRect scroll;
        [SerializeField] private LoopScrollView reserveList;
        [SerializeField] private TMP_Text quickCount, reserveCount, emptyText;
        private bool listBound;
        private TaskCompletionSource<bool> completion;
        public void ValidateBindings()
        {
            if (background == null || closeButton == null || quickSlots == null || quickSlots.Length != 3
                || reserveTemplate == null || reserveList == null || scroll == null || scroll.content == null || scroll.viewport == null
                || quickCount == null || reserveCount == null)
                throw new InvalidOperationException("BattleBagView requires serialized bindings.");
            foreach (var button in new[] { background, closeButton })
                if (button.targetGraphic == null || !button.targetGraphic.raycastTarget) throw new InvalidOperationException("Bag close raycast missing.");
            foreach (var slot in quickSlots) { if (slot == null) throw new InvalidOperationException("Bag quick slot missing."); slot.ValidateBindings(); }
            reserveTemplate.ValidateBindings();
            if (reserveTemplate.GetComponent<TemplateRootCell>() == null)
                throw new InvalidOperationException("Bag reserve template requires a serialized TemplateRootCell.");
        }
        public void Render(RotationInventoryEntry[] inventory, RotationItemCatalog catalog, RotationAtlasSprites sprites)
        {
            ValidateBindings(); reserveTemplate.gameObject.SetActive(false);
            quickCount.text = Math.Min(3, inventory.Length) + "/3"; reserveCount.text = Math.Max(0, inventory.Length - 3) + "种";
            if (emptyText != null) { emptyText.gameObject.SetActive(inventory.Length <= 3); emptyText.text = "暂无暂存道具"; }
            for (int i = 0; i < 3; i++) quickSlots[i].Render(i < inventory.Length ? catalog.Get(inventory[i].id) : null, i < inventory.Length ? inventory[i].count : 0, sprites);
            int required = Math.Max(0, inventory.Length - 3);
            reserveList.SetItemCount(required, (root, index) =>
            {
                var entry = inventory[index + 3];
                ReserveSlot(root).Render(catalog.Get(entry.id), entry.count, sprites);
            }, root => ReserveSlot(root).Clear(), keepPosition: false);
            listBound = true;
        }
        public async Task WaitForCloseAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var pending = new TaskCompletionSource<bool>(); completion = pending;
            background.onClick.AddListener(Close); closeButton.onClick.AddListener(Close);
            try { using (token.Register(() => pending.TrySetCanceled())) await pending.Task; }
            finally { background.onClick.RemoveListener(Close); closeButton.onClick.RemoveListener(Close); completion = null; }
        }
        private void Close() => completion?.TrySetResult(true);
        private static RotationItemSlot ReserveSlot(RectTransform root) => root.GetComponent<RotationItemSlot>()
            ?? throw new InvalidOperationException("LoopScrollView reserve cell is missing RotationItemSlot.");
        public void Unbind()
        {
            completion?.TrySetCanceled();
            if (listBound && reserveList != null) reserveList.Clear();
            listBound = false;
        }
        private void OnDisable() => Unbind();
        private void OnDestroy() => Unbind();
    }
}
