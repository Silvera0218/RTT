using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    public sealed class RotationStoreItem : MonoBehaviour
    {
        [SerializeField] private Image icon;
        [SerializeField] private TMP_Text itemName, price, ownedCount;
        [SerializeField] private Button button;
        private Action<string> clicked;
        private string id;
        public void ValidateBindings()
        {
            if (icon == null || itemName == null || price == null || ownedCount == null || button == null
                || button.targetGraphic == null || !button.targetGraphic.raycastTarget)
                throw new InvalidOperationException("Store item serialized bindings are missing.");
        }
        public void Render(RotationItemDefinition item, RotationBattleController owner, RotationAtlasSprites sprites, Action<string> onClick)
        {
            ValidateBindings(); Clear(); id = item.Id; clicked = onClick;
            itemName.text = item.Name; ownedCount.text = owner.OwnedItemCount(id).ToString();
            price.text = owner.TryGetBuyPrice(id, out int value) ? value.ToString() : "价格超限";
            var sprite = sprites?.Get(item.SpriteName); if (sprite != null) { icon.sprite = sprite; icon.enabled = true; }
            button.onClick.AddListener(Click);
        }
        private void Click() => clicked?.Invoke(id);
        public void Clear()
        { clicked = null; id = null; if (button != null) button.onClick.RemoveListener(Click); if (icon != null) { icon.enabled = false; icon.sprite = null; } }
        private void OnDestroy() => Clear();
    }
}
