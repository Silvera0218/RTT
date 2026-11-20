using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    [DisallowMultipleComponent]
    public sealed partial class RotationItemSlot : MonoBehaviour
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
        // Battle buttons explicitly bind their circular Bg image as targetGraphic.
        // Keep IconTransform for reward flights and item-use effects.
        public RectTransform GuideTarget => button != null && button.targetGraphic != null
            ? button.targetGraphic.rectTransform
            : throw new InvalidOperationException("Item guide background binding missing: " + name);
        private bool listening;
        private RotationItemDefinition renderedItem;
        private RotationAtlasSprites renderedSprites;
        private int renderedQuantity = -1;
        private bool renderedUsage;
        private bool renderedAdRetry;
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
            bool enabled = true, bool isSelected = false, bool isNew = false, bool showQuantity = true, bool showUsage = false,
            bool adRetry = false)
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
            bool retryChanged = renderedAdRetry != adRetry;
            if (!ReferenceEquals(item, renderedItem) || renderedUsage != showUsage || retryChanged || showUsage && renderedUsageQuantity != quantity)
            {
                if (freeBadge != null) freeBadge.SetActive(showUsage && (quantity > 0 || adRetry));
                if (adBadge != null) adBadge.SetActive(showUsage && quantity <= 0 && !adRetry);
            }
            renderedUsage = showUsage; renderedUsageQuantity = quantity; renderedAdRetry = adRetry;
            bool displayCount = showQuantity || showUsage && (quantity > 0 || adRetry);
            if (count != null) count.gameObject.SetActive(displayCount);
            if (displayCount && (renderedQuantity != quantity || retryChanged || !ReferenceEquals(item, renderedItem)))
            {
                if (adRetry) count.text = "免广告";
                else RotationScoreStyle.SetNumber(count, quantity, numberBuffer);
            }
            renderedItem = item; renderedSprites = sprites; renderedQuantity = displayCount ? quantity : -1;
            if (selected != null) selected.SetActive(isSelected);
            if (newTag != null) newTag.SetActive(isNew);
            EnsureListener();
            if (button != null) button.interactable = onClick != null && enabled;
        }
        private void Click() { if (clicked == null) return; if (SourceClicked != null) SourceClicked(this, id); else clicked(id); }
        public void Clear()
        {
            StopItemFeedback();
            clicked = null; renderedItem = null; renderedSprites = null; renderedQuantity = renderedUsageQuantity = -1; renderedUsage = renderedAdRetry = false;
            if (icon != null) { icon.enabled = false; icon.sprite = null; icon.gameObject.SetActive(false); }
            if (freeBadge != null) freeBadge.SetActive(false);
            if (adBadge != null) adBadge.SetActive(false);
        }
        private void OnDestroy() { Clear(); if (listening && button != null) button.onClick.RemoveListener(Click); SourceClicked = null; }
    }
}
