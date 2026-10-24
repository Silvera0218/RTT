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
        [SerializeField] private GameObject freeBadge, adBadge;
        private string id;
        private Action<string> clicked;
        public event Action<RotationItemSlot, string> SourceClicked;
        public RectTransform IconTransform => icon.rectTransform;
        private bool listening;
        private RotationItemDefinition renderedItem;
        private RotationAtlasSprites renderedSprites;
        private int renderedQuantity = -1;
        private bool renderedUsage;
        private int renderedUsageQuantity = -1;
        private readonly char[] numberBuffer = new char[11];
        private void Awake() { EnsureListener(); }
        private void EnsureListener()
        {
            if (!listening && button != null) { button.onClick.AddListener(Click); listening = true; }
        }
        public void ValidateBindings(bool interactive = false, bool requireCount = true, bool requireUsage = false)
        {
            if (icon == null || itemName == null || (requireCount && count == null)
                || requireUsage && (freeBadge == null || adBadge == null)
                || interactive && (button == null || button.targetGraphic == null || !button.targetGraphic.raycastTarget))
                throw new InvalidOperationException("Item slot bindings missing: " + name);
        }
        public void Render(RotationItemDefinition item, int quantity, RotationAtlasSprites sprites, Action<string> onClick = null,
            bool enabled = true, bool isSelected = false, bool isNew = false, bool showQuantity = true, bool showUsage = false)
        {
            ValidateBindings(onClick != null, requireCount: showQuantity || showUsage, requireUsage: showUsage); id = item?.Id; clicked = onClick;
            gameObject.SetActive(item != null);
            if (item == null) { Clear(); return; }
            if (!ReferenceEquals(item, renderedItem) || !ReferenceEquals(sprites, renderedSprites))
            {
                icon.sprite = sprites?.Get(item.SpriteName); icon.enabled = icon.sprite != null;
                icon.gameObject.SetActive(icon.enabled);
                itemName.text = item.Name;
                if (description != null) description.text = item.Description;
            }
            if (!ReferenceEquals(item, renderedItem) || renderedUsage != showUsage || showUsage && renderedUsageQuantity != quantity)
            {
                if (freeBadge != null) freeBadge.SetActive(showUsage && quantity > 0);
                if (adBadge != null) adBadge.SetActive(showUsage && quantity <= 0);
            }
            renderedUsage = showUsage; renderedUsageQuantity = quantity;
            bool displayCount = showQuantity || showUsage && quantity > 0;
            if (count != null) count.gameObject.SetActive(displayCount);
            if (displayCount && (renderedQuantity != quantity || !ReferenceEquals(item, renderedItem)))
                RotationScoreStyle.SetNumber(count, quantity, numberBuffer);
            renderedItem = item; renderedSprites = sprites; renderedQuantity = displayCount ? quantity : -1;
            if (selected != null) selected.SetActive(isSelected);
            if (newTag != null) newTag.SetActive(isNew);
            EnsureListener();
            if (button != null) button.interactable = onClick != null && enabled;
        }
        private void Click() { if (clicked == null) return; if (SourceClicked != null) SourceClicked(this, id); else clicked(id); }
        public void Clear()
        {
            clicked = null; renderedItem = null; renderedSprites = null; renderedQuantity = renderedUsageQuantity = -1; renderedUsage = false;
            if (icon != null) { icon.enabled = false; icon.sprite = null; icon.gameObject.SetActive(false); }
            if (freeBadge != null) freeBadge.SetActive(false);
            if (adBadge != null) adBadge.SetActive(false);
        }
        private void OnDestroy() { Clear(); if (listening && button != null) button.onClick.RemoveListener(Click); SourceClicked = null; }
    }
}
