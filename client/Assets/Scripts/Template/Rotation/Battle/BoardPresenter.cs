using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;
using UnityEngine;
using UnityEngine.UI;

namespace Rotation.Battle
{
    public sealed class BoardPresenter : IDisposable
    {
        private readonly RectTransform root;
        private readonly RotationBattlePresentation settings;
        private readonly RotationCellPool pool;
        private readonly Canvas canvas;
        public BoardPresenter(RectTransform root, Image template, RotationBattlePresentation settings)
        { this.root = root; this.settings = settings; canvas = root.GetComponentInParent<Canvas>(); pool = new RotationCellPool(template, root); }

        public void Render(RotationBattleSimulation model, RotationBattleEvent animation = null, float progress = 1, RotationBattleVisualFrame visual = null)
        {
            var state = model.Snapshot; var target = animation?.Target ?? model.Target;
            var active = animation == null ? model.ActiveCells() : Array.Empty<RotationBoardCell>();
            var ghost = animation == null ? model.Ghost() : Array.Empty<RotationBoardCell>();
            var displayed = animation?.Before ?? state.board.ToArray();
            // Include every event endpoint and the full core-turn radius when fitting the board.
            var extent = displayed.Concat(animation?.After ?? state.board.ToArray()).ToArray();
            float radius = Mathf.Max(3, target.Max(c => Mathf.Max(Mathf.Abs(c.x), Mathf.Abs(c.y))));
            foreach (var c in extent) radius = Mathf.Max(radius, Mathf.Sqrt(c.x * c.x + c.y * c.y));
            foreach (var c in active.Concat(ghost)) radius = Mathf.Max(radius, Mathf.Abs(c.x));
            float maxY = Mathf.Max(radius, model.SpawnHeight + 2);
            float minY = -radius;
            foreach (var c in active.Concat(ghost)) { minY = Mathf.Min(minY, c.y); maxY = Mathf.Max(maxY, c.y); }
            if (visual != null && visual.FreezeProjection) { radius = visual.Radius; minY = visual.MinY; maxY = visual.MaxY; }
            float size = Mathf.Max(1, Mathf.Min(root.rect.width / (2 * radius + 3), root.rect.height / (maxY - minY + 3)));
            Vector2 origin = new Vector2(0, -(maxY + minY) * size * .5f);
            if (visual?.Landing != null)
                origin += new Vector2(visual.Landing.OffsetX, visual.Landing.OffsetY) / (canvas != null ? Mathf.Max(.001f, canvas.scaleFactor) : 1);
            Vector2 Position(float x, float y) => origin + new Vector2(x, y) * size;
            Vector2 cellSize = Vector2.one * size * (1 - settings.CellGapRatio);
            pool.Begin();
            var outline = new HashSet<RotationCell>(target);
            var outlineSprite = settings.OutlineSprite;
            if (outlineSprite != null) foreach (var c in target)
                foreach (var d in RotationBattleGeometry.Neighbours)
                {
                    if (outline.Contains(new RotationCell(c.x + d.x, c.y + d.y))) continue;
                    pool.DrawTiledLine(Position(c.x + d.x * .5f, c.y + d.y * .5f), size, settings.OutlineWidth,
                        outlineSprite, settings.OutlineColor, d.x == 0 ? 0 : 90);
                }
            var axisSprite = settings.AxisSprite;
            if (axisSprite != null) pool.Draw(origin, cellSize, axisSprite, Color.white);
            if (animation == null)
            {
                var ghostSprite = settings.GhostSprite;
                if (ghostSprite != null) foreach (var c in ghost)
                    pool.Draw(Position(c.x, c.y), cellSize, ghostSprite, new Color(1, 1, 1, settings.GhostAlpha));
            }
            var after = animation?.After.ToDictionary(c => c.id);
            foreach (var c in displayed)
            {
                var position = Position(c.x, c.y); float scale = 1, angle = 0;
                if (animation != null)
                {
                    if (animation.Kind == RotationBattleEventKind.Rotate)
                    {
                        angle = visual != null ? visual.TurnDegrees : 90 * animation.Direction * progress;
                        float radians = angle * Mathf.Deg2Rad;
                        position = Position(c.x * Mathf.Cos(radians) - c.y * Mathf.Sin(radians), c.x * Mathf.Sin(radians) + c.y * Mathf.Cos(radians));
                    }
                    else if (animation.Kind == RotationBattleEventKind.Clear && !after.ContainsKey(c.id)) scale = 1 - progress;
                    else if (animation.Kind == RotationBattleEventKind.Compact && visual?.Compact != null)
                    {
                        visual.Compact.Position(c.id, progress, out float x, out float y); position = Position(x, y);
                    }
                    else if (after.TryGetValue(c.id, out var destination)) position = Vector2.Lerp(position, Position(destination.x, destination.y), progress);
                }
                if (visual?.Landing != null) scale *= visual.Landing.Scale(c.id);
                DrawBlock(position, cellSize * scale, c.color, Color.white, angle);
            }
            if (animation == null) foreach (var c in active) DrawBlock(Position(c.x, c.y + (visual?.ActiveOffsetY ?? 0)), cellSize, c.color, Color.white);
            pool.End();
        }
        private void DrawBlock(Vector2 position, Vector2 size, string id, Color color, float angle = 0)
        {
            var sprite = settings.Sprite(id);
            if (sprite != null) pool.Draw(position, size, sprite, color, angle);
        }
        public void Dispose() => pool.Dispose();
    }
}
