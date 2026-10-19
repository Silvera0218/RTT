using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    internal sealed class RotationCellPool : IDisposable
    {
        private readonly Image template;
        private readonly RectTransform root;
        private readonly List<Image> images = new List<Image>();
        private int used;
        public RotationCellPool(Image template, RectTransform root) { this.template = template; this.root = root; }
        public void Begin() => used = 0;
        public Image Draw(Vector2 position, Vector2 size, Sprite sprite, Color color, float rotation = 0)
        {
            if (used == images.Count)
            {
                var created = UnityEngine.Object.Instantiate(template, root, false);
                created.name = "BattleCell"; created.raycastTarget = false; images.Add(created);
            }
            var image = images[used++]; image.gameObject.SetActive(true); image.sprite = sprite; image.color = color;
            image.preserveAspect = sprite != null;
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position; rect.sizeDelta = size;
            rect.localScale = Vector3.one; rect.localRotation = Quaternion.Euler(0, 0, rotation);
            return image;
        }
        public void End() { for (int i = used; i < images.Count; i++) images[i].gameObject.SetActive(false); }
        public void Dispose() { foreach (var image in images) if (image != null) UnityEngine.Object.Destroy(image.gameObject); images.Clear(); }
    }
}
