using System;
using System.Linq;
using Rotation.Levels;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    public sealed class BlockPreviewPresenter : IDisposable
    {
        private readonly RectTransform root;
        private readonly RotationBattlePresentation settings;
        private readonly RotationCellPool pool;
        private readonly RotationItemCatalog items;
        private readonly RotationAtlasSprites itemSprites;
        public BlockPreviewPresenter(RectTransform root, Image template, RotationBattlePresentation settings, RotationItemCatalog items = null, RotationAtlasSprites itemSprites = null)
        { this.items = items; this.itemSprites = itemSprites; this.root = root; this.settings = settings; pool = new RotationCellPool(template, root); }
        public static Vector2[] Layout(RotationCell[] shape, Vector2 area, float padding, out float cellSize)
        {
            if (shape == null || shape.Length == 0) { cellSize = 0; return Array.Empty<Vector2>(); }
            int minX = shape.Min(c => c.x), maxX = shape.Max(c => c.x), minY = shape.Min(c => c.y), maxY = shape.Max(c => c.y);
            cellSize = Mathf.Max(0, Mathf.Min((area.x - 2 * padding) / (maxX - minX + 1), (area.y - 2 * padding) / (maxY - minY + 1)));
            float size = cellSize;
            return shape.Select(c => new Vector2(c.x - (minX + maxX) * .5f, c.y - (minY + maxY) * .5f) * size).ToArray();
        }
        public void Render(RotationPiece piece)
        {
            pool.Begin();
            if (piece != null)
            {
                var positions = Layout(piece.shape, root.rect.size, settings.PreviewPadding, out float size);
                var sprite = settings.Sprite(piece.color);
                if (sprite != null) foreach (var position in positions) pool.Draw(position, Vector2.one * size * (1 - settings.CellGapRatio), sprite, Color.white);
                var item = items?.IsVisible(piece.effectId) == true ? items.Get(piece.effectId) : null; var overlay = item != null ? itemSprites?.Get(item.SpriteName) : null;
                if (overlay != null) foreach (var position in positions) pool.Draw(position, Vector2.one * size * .72f, overlay, Color.white);
            }
            pool.End();
        }
        public void Dispose() => pool.Dispose();
    }
}
