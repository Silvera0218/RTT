using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    [DisallowMultipleComponent]
    public sealed class RotationItemSlot : MonoBehaviour
    {
        [SerializeField] private Image icon;
        [SerializeField] private TMP_Text itemName, count, description;
        [SerializeField] private Button button;
        [SerializeField] private GameObject selected, newTag;
        private string id;
        private Action<string> clicked;
        public event Action<RotationItemSlot, string> SourceClicked;
        public RectTransform IconTransform => icon.rectTransform;
        private bool listening;
        private void Awake() { EnsureListener(); }
        private void EnsureListener()
        {
            if (!listening && button != null) { button.onClick.AddListener(Click); listening = true; }
        }
        public void ValidateBindings(bool interactive = false)
        {
            if (icon == null || itemName == null || count == null || interactive && (button == null || button.targetGraphic == null || !button.targetGraphic.raycastTarget))
                throw new InvalidOperationException("Item slot bindings missing: " + name);
        }
        public void Render(RotationItemDefinition item, int quantity, RotationAtlasSprites sprites, Action<string> onClick = null,
            bool enabled = true, bool isSelected = false, bool isNew = false)
        {
            ValidateBindings(onClick != null); Clear(); id = item?.Id; clicked = onClick;
            gameObject.SetActive(item != null);
            if (item == null) return;
            icon.sprite = sprites?.Get(item.SpriteName); icon.enabled = icon.sprite != null;
            itemName.text = item.Name; count.text = quantity.ToString();
            if (description != null) description.text = item.Description;
            if (selected != null) selected.SetActive(isSelected);
            if (newTag != null) newTag.SetActive(isNew);
            EnsureListener();
            if (button != null) button.interactable = onClick != null && enabled;
        }
        private void Click() { if (clicked == null) return; if (SourceClicked != null) SourceClicked(this, id); else clicked(id); }
        public void Clear() { clicked = null; if (icon != null) { icon.enabled = false; icon.sprite = null; } }
        private void OnDestroy() { Clear(); if (listening && button != null) button.onClick.RemoveListener(Click); SourceClicked = null; }
    }
}
