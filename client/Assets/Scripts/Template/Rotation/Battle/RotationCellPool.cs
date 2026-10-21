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
        public void Reserve(int count)
        {
            while (images.Count < count)
            {
                var created = UnityEngine.Object.Instantiate(template, root, false);
                created.name = "BattleCell"; created.raycastTarget = false; created.gameObject.SetActive(false); images.Add(created);
            }
        }
        public void Begin() => used = 0;
        public Image Draw(Vector2 position, Vector2 size, Sprite sprite, Color color, float rotation = 0)
        {
            if (used == images.Count)
                Reserve(used + 1);
            var image = images[used++]; image.gameObject.SetActive(true); image.sprite = sprite; image.color = color;
            // A pooled line can become a block or preview on the next render.
            image.type = Image.Type.Simple; image.pixelsPerUnitMultiplier = 1;
            image.preserveAspect = sprite != null;
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position; rect.sizeDelta = size;
            rect.localScale = Vector3.one; rect.localRotation = Quaternion.Euler(0, 0, rotation);
            return image;
        }
        public void DrawTiledLine(Vector2 position, float length, float thickness, Sprite sprite, Color color, float rotation,
            float pitch, float phase, int startTurn, int endTurn)
        {
            var image = Draw(position, new Vector2(length, thickness), sprite, color, rotation);
            image.type = Image.Type.Tiled; image.preserveAspect = false; image.fillCenter = true;
            // Fit one complete tile across the thickness, retaining the texture's aspect ratio.
            // pixelsPerUnit accounts for both the sprite import PPU and the owning Canvas.
            image.pixelsPerUnitMultiplier = sprite.rect.height / (thickness * image.pixelsPerUnit);
            ((RotationCellImage)image).SetStroke(length, thickness, pitch, phase, startTurn, endTurn);
        }
        public void End() { for (int i = used; i < images.Count; i++) images[i].gameObject.SetActive(false); }
        public void Dispose() { foreach (var image in images) if (image != null) UnityEngine.Object.Destroy(image.gameObject); images.Clear(); }
    }
}
