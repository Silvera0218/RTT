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
        private readonly RotationItemCatalog items;
        private readonly RotationAtlasSprites itemSprites;
        private RotationCell[] contourCells = Array.Empty<RotationCell>();
        private RotationOutlineRun[] contourRuns = Array.Empty<RotationOutlineRun>();
        private Vector2 projectionOrigin;
        private float cellPitch;
        public Vector3 CellWorldPosition(float x, float y) => root.TransformPoint(projectionOrigin + new Vector2(x, y) * cellPitch);
        public float CellWorldSize => cellPitch * root.lossyScale.x;
        public BoardPresenter(RectTransform root, Image template, RotationBattlePresentation settings, RotationItemCatalog items = null, RotationAtlasSprites itemSprites = null)
        { this.items = items; this.itemSprites = itemSprites; this.root = root; this.settings = settings; canvas = root.GetComponentInParent<Canvas>(); pool = new RotationCellPool(template, root); }

        public void Render(RotationBattleSimulation model, RotationBattleEvent animation = null, float progress = 1, RotationBattleVisualFrame visual = null)
        {
            var state = model.Snapshot; var target = animation?.Target ?? model.Target;
            var active = animation == null ? model.ActiveCells() : Array.Empty<RotationBoardCell>();
            var ghost = animation == null ? model.Ghost() : Array.Empty<RotationBoardCell>();
            var displayed = animation?.Before ?? state.board.ToArray();
            if (animation?.Kind == RotationBattleEventKind.Compact)
            {
                var existing = new HashSet<int>(displayed.Select(c => c.id));
                displayed = displayed.Concat(animation.After.Where(c => !existing.Contains(c.id))).ToArray();
            }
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
            projectionOrigin = origin; cellPitch = size;
            Vector2 cellSize = Vector2.one * size * (1 - settings.CellGapRatio);
            pool.Begin();
            var outlineSprite = settings.OutlineSprite;
            if (outlineSprite != null)
            {
                if (!target.SequenceEqual(contourCells))
                {
                    contourRuns = RotationOutlineGeometry.BuildRuns(target); contourCells = (RotationCell[])target.Clone();
                }
                float pitch = RotationOutlineGeometry.Pitch(size, outlineSprite.rect.width * settings.OutlineWidth / outlineSprite.rect.height);
                float phase = settings.OutlineDashPixels / (2 * outlineSprite.rect.width);
                foreach (var run in contourRuns)
                {
                    float angle = Mathf.Atan2(run.End.y - run.Start.y, run.End.x - run.Start.x) * Mathf.Rad2Deg;
                    pool.DrawTiledLine(Position((run.Start.x + run.End.x) * .25f, (run.Start.y + run.End.y) * .25f),
                        run.Length * size, settings.OutlineWidth, outlineSprite, settings.OutlineColor, angle,
                        pitch, phase, run.StartTurn, run.EndTurn);
                }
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
                        if (!after.ContainsKey(c.id)) scale = 1 - progress;
                        else if (!animation.Before.Any(old => old.id == c.id)) scale = progress;
                    }
                    else if (after.TryGetValue(c.id, out var destination)) position = Vector2.Lerp(position, Position(destination.x, destination.y), progress);
                }
                if (visual?.Landing != null) scale *= visual.Landing.Scale(c.id);
                DrawBlock(position, cellSize * scale, c.color, Color.white, angle);
                DrawEffect(position, cellSize * scale, c, angle);
            }
            if (animation == null) foreach (var c in active)
            { var p = Position(c.x, c.y + (visual?.ActiveOffsetY ?? 0)); DrawBlock(p, cellSize, c.color, Color.white); DrawEffect(p, cellSize, c); }
            pool.End();
        }
        private void DrawBlock(Vector2 position, Vector2 size, string id, Color color, float angle = 0)
        {
            var sprite = settings.Sprite(id);
            if (sprite != null) pool.Draw(position, size, sprite, color, angle);
        }
        private void DrawEffect(Vector2 position, Vector2 size, RotationBoardCell cell, float angle = 0)
        {
            string id = !string.IsNullOrEmpty(cell.effectId) ? cell.effectId : cell.coin ? "20002" : cell.mirror ? "20005" : cell.diamondMultiplier > 1 ? "20006" : null;
            var item = items?.IsVisible(id) == true ? items.Get(id) : null; var sprite = item != null ? itemSprites?.Get(item.SpriteName) : null;
            if (sprite != null) pool.Draw(position, size * .72f, sprite, Color.white, angle);
        }
        public void Dispose() => pool.Dispose();
    }
}
