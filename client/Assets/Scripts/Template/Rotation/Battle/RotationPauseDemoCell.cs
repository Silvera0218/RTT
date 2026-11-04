using System;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    [DisallowMultipleComponent]
    public sealed class RotationPauseDemoCell : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private Image background, icon;
        private string id;
        private Action<string> selected;
        private bool listening;
        public void ValidateBindings()
        {
            if (button == null || background == null || icon == null || button.targetGraphic != background || !background.raycastTarget || icon.raycastTarget)
                throw new InvalidOperationException("Pause demo cell bindings are missing.");
        }
        public void Bind(RotationPauseEntry item, RotationAtlasSprites sprites, RotationBattlePresentation presentation, bool isSelected,
            Sprite selectedSprite, Sprite unselectedSprite, Action<string> onSelected)
        {
            id = item.Id; selected = onSelected;
            background.sprite = isSelected ? selectedSprite : unselectedSprite;
            icon.sprite = item.Block == RotationPauseBlock.Cement ? presentation.Sprite(RotationShapes.CementColor)
                : item.Block == RotationPauseBlock.Water ? presentation.Sprite(RotationShapes.WaterColor)
                : item.Block == RotationPauseBlock.Giant ? presentation.Sprite("O", true) : sprites.Get(item.Item.SpriteName);
            icon.enabled = icon.sprite != null;
            if (!listening) { button.onClick.AddListener(Click); listening = true; }
        }
        private void Click() => selected?.Invoke(id);
        public void Clear() { id = null; selected = null; icon.sprite = null; icon.enabled = false; }
        private void OnDestroy() { if (listening) button.onClick.RemoveListener(Click); selected = null; }
    }
}
