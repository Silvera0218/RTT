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
        private int used, visible;
        private int targetCapacity;
        public int Capacity => images.Count;
        public bool HasPendingWarm => images.Count < targetCapacity;
        public RotationCellPool(Image template, RectTransform root) { this.template = template; this.root = root; }
        public void Reserve(int count)
        {
            if (count > targetCapacity) targetCapacity = count;
            if (images.Capacity < count) images.Capacity = count;
            while (images.Count < count) AppendCell();
        }
        public void ReserveDeferred(int targetCount, int immediateMinCount)
        {
            if (targetCount > targetCapacity) targetCapacity = targetCount;
            if (images.Capacity < targetCapacity) images.Capacity = targetCapacity;
            int immediate = Math.Min(targetCapacity, Math.Max(0, immediateMinCount));
            while (images.Count < immediate) AppendCell();
        }
        public bool WarmStep(int maxPerFrame)
        {
            if (images.Count >= targetCapacity || maxPerFrame <= 0) return false;
            int stop = Math.Min(targetCapacity, images.Count + maxPerFrame);
            while (images.Count < stop) AppendCell();
            return images.Count < targetCapacity;
        }
        public bool WarmTowards(int targetCount, int maxPerFrame)
        {
            if (targetCount > targetCapacity) targetCapacity = targetCount;
            if (images.Capacity < targetCapacity) images.Capacity = targetCapacity;
            return WarmStep(maxPerFrame);
        }
        private void AppendCell()
        {
            int insertIndex = images.Count > 0 ? images[images.Count - 1].transform.GetSiblingIndex() + 1 : 0;
            var created = UnityEngine.Object.Instantiate(template, root, false);
            created.name = "BattleCell";
            created.raycastTarget = false;
            created.transform.SetSiblingIndex(insertIndex);
            created.gameObject.SetActive(false);
            images.Add(created);
        }
        public void Clear()
        {
            for (int i = 0; i < visible && i < images.Count; i++)
                if (images[i] != null && images[i].gameObject.activeSelf) images[i].gameObject.SetActive(false);
            used = 0;
            visible = 0;
        }
        public void Begin() => used = 0;
        internal int Used => used;
        // Redraw only a previously rendered suffix; earlier board images keep their state.
        internal void Resume(int start)
        {
            if (start < 0 || start > visible) throw new ArgumentOutOfRangeException(nameof(start));
            used = start;
        }
        public Image Draw(Vector2 position, Vector2 size, Sprite sprite, Color color, float rotation = 0, Vector2? localScale = null, Material material = null)
            => Draw(position, size, sprite, color, rotation, false, localScale, material);
        private Image Draw(Vector2 position, Vector2 size, Sprite sprite, Color color, float rotation, bool tiled, Vector2? localScale = null, Material material = null)
        {
            if (used == images.Count)
            {
                if (images.Count < targetCapacity) Reserve(Math.Min(targetCapacity, images.Count + 16));
                else throw new InvalidOperationException("Battle cell pool budget exceeded. Reserve the complete frame before rendering.");
            }
            var image = images[used++];
            if (!image.gameObject.activeSelf) image.gameObject.SetActive(true);
            image.sprite = sprite; image.color = color;
            // Assign the final material once, including when an edge image becomes a normal block.
            image.material = material != null ? material : template.material;
            image.type = tiled ? Image.Type.Tiled : Image.Type.Simple;
            if (image is RotationCellImage cellImage) { cellImage.SetHalo(false); cellImage.SetFragments(null); }
            if (!tiled) image.pixelsPerUnitMultiplier = 1;
            image.preserveAspect = !tiled && sprite != null;
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position; rect.sizeDelta = size;
            var s = localScale ?? Vector2.one;
            rect.localScale = new Vector3(s.x, s.y, 1); rect.localRotation = Quaternion.Euler(0, 0, rotation);
            return image;
        }
        public void DrawTiledLine(Vector2 position, float length, float thickness, Sprite sprite, Color color, float rotation,
            float pitch, float phase, int startTurn, int endTurn, float revealStart = 0, float revealEnd = 1)
        {
            var image = Draw(position, new Vector2(length, thickness), sprite, color, rotation, true);
            image.fillCenter = true;
            // Fit one complete tile across the thickness, retaining the texture's aspect ratio.
            // pixelsPerUnit accounts for both the sprite import PPU and the owning Canvas.
            image.pixelsPerUnitMultiplier = sprite.rect.height / (thickness * image.pixelsPerUnit);
            ((RotationCellImage)image).SetStroke(length, thickness, pitch, phase, startTurn, endTurn);
            ((RotationCellImage)image).SetReveal(revealStart, revealEnd);
        }
        public Image DrawHalo(Vector2 position, Vector2 size, Color color)
        {
            var image = Draw(position, size, null, color);
            ((RotationCellImage)image).SetHalo(true);
            return image;
        }
        public void DrawFragments(Vector2 position, Vector2 size, Sprite sprite, SpawnFragment[] fragments, int start)
        {
            var image = Draw(position, size, sprite, Color.white);
            ((RotationCellImage)image).SetFragments(fragments, start);
        }
        public void End()
        {
            for (int i = used; i < visible; i++) images[i].gameObject.SetActive(false);
            visible = used;
        }
        public void Dispose() { foreach (var image in images) if (image != null) UnityEngine.Object.Destroy(image.gameObject); images.Clear(); }
    }
}
