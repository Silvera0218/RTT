using System;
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
        private Vector2[] positions = new Vector2[4];
        private RotationCell[] lastShape = new RotationCell[4];
        private readonly RotationPiece nextPiece = new RotationPiece();
        private Vector2 lastArea;
        private float lastPadding, lastGap;
        private string lastColor, lastEffect;
        private bool drawn;
        public BlockPreviewPresenter(RectTransform root, Image template, RotationBattlePresentation settings, RotationItemCatalog items = null, RotationAtlasSprites itemSprites = null)
        {
            this.items = items; this.itemSprites = itemSprites; this.root = root; this.settings = settings;
            pool = new RotationCellPool(template, root); pool.Reserve(RotationShapes.MaxPieceCells * 2);
        }
        public static Vector2[] Layout(RotationCell[] shape, Vector2 area, float padding, out float cellSize)
        {
            if (shape == null || shape.Length == 0) { cellSize = 0; return Array.Empty<Vector2>(); }
            var result = new Vector2[shape.Length];
            Layout(shape, area, padding, result, out cellSize);
            return result;
        }
        private static void Layout(RotationCell[] shape, Vector2 area, float padding, Vector2[] result, out float cellSize)
        {
            int minX = shape[0].x, maxX = minX, minY = shape[0].y, maxY = minY;
            for (int i = 1; i < shape.Length; i++)
            {
                minX = Math.Min(minX, shape[i].x); maxX = Math.Max(maxX, shape[i].x);
                minY = Math.Min(minY, shape[i].y); maxY = Math.Max(maxY, shape[i].y);
            }
            cellSize = Mathf.Max(0, Mathf.Min((area.x - 2 * padding) / (maxX - minX + 1), (area.y - 2 * padding) / (maxY - minY + 1)));
            for (int i = 0; i < shape.Length; i++)
                result[i] = new Vector2(shape[i].x - (minX + maxX) * .5f, shape[i].y - (minY + maxY) * .5f) * cellSize;
        }
        internal void RenderNext(string type, bool giant = false, string color = null)
        {
            nextPiece.type = type; nextPiece.color = !string.IsNullOrEmpty(color) ? color : type; nextPiece.giant = giant;
            nextPiece.shape = RotationShapes.SharedShape(type, giant);
            Render(nextPiece);
        }
        public void Render(RotationPiece piece)
        {
            if (piece == null && !drawn) return;
            var area = root.rect.size;
            if (piece != null)
            {
                if (piece.shape == null || piece.shape.Length == 0 || piece.shape.Length > RotationShapes.MaxPieceCells)
                    throw new InvalidOperationException("Invalid preview shape.");
                if (positions.Length != piece.shape.Length)
                { positions = new Vector2[piece.shape.Length]; lastShape = new RotationCell[piece.shape.Length]; drawn = false; }
                bool same = drawn && lastColor == piece.color && lastEffect == piece.effectId && lastArea == area
                    && lastPadding == settings.PreviewPadding && lastGap == settings.CellGapRatio;
                for (int i = 0; i < piece.shape.Length; i++) same &= lastShape[i].Equals(piece.shape[i]);
                if (same) return;
                Array.Copy(piece.shape, lastShape, piece.shape.Length);
                lastColor = piece.color; lastEffect = piece.effectId; lastArea = area;
                lastPadding = settings.PreviewPadding; lastGap = settings.CellGapRatio;
            }
            pool.Begin();
            if (piece != null)
            {
                Layout(piece.shape, area, settings.PreviewPadding, positions, out float size);
                var sprite = settings.Sprite(piece.color, piece.giant);
                if (sprite != null) for (int i = 0; i < positions.Length; i += piece.giant ? 4 : 1)
                {
                    var position = positions[i];
                    if (piece.giant) position = (positions[i] + positions[i+1] + positions[i+2] + positions[i+3]) / 4;
                    pool.Draw(position, Vector2.one * size * (piece.giant ? 2 : 1) * (1 - settings.CellGapRatio), sprite, Color.white);
                }
                var item = items?.IsVisible(piece.effectId) == true ? items.Get(piece.effectId) : null; var overlay = item != null ? itemSprites?.Get(item.SpriteName) : null;
                if (overlay != null) foreach (var position in positions) pool.Draw(position, Vector2.one * size * .72f, overlay, Color.white);
            }
            pool.End();
            drawn = piece != null;
        }
        public void Dispose() => pool.Dispose();
    }
}
