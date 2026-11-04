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
        private const int ColorTargetImages = 4;
        private readonly Dictionary<RotationCell, string> targetOccupants = new Dictionary<RotationCell, string>();
        private readonly RotationTargetEdgeEffect targetEdges = new RotationTargetEdgeEffect();
        private readonly RectTransform root;
        private readonly RotationBattlePresentation settings;
        private readonly RotationCellPool pool;
        private readonly Canvas canvas;
        private readonly RotationItemCatalog items;
        private readonly RotationAtlasSprites itemSprites;
        private readonly float verticalOffsetCells;
        private RotationCell[] contourCells = Array.Empty<RotationCell>();
        private RotationOutlineRun[] contourRuns = Array.Empty<RotationOutlineRun>();
        private readonly RotationOutlineReveal outlineReveal = new RotationOutlineReveal();
        private readonly System.Random introRandom = new System.Random();
        private string introLevel;
        private Vector2 projectionOrigin;
        private float cellPitch;
        private readonly RotationProjectionMotion projection = new RotationProjectionMotion();
        private readonly RotationFallTrail trail;
        private readonly RotationFallParticles fallParticles;
        private readonly RotationTargetParticles targetParticles = new RotationTargetParticles();
        private readonly RotationScoreParticleGraphic fallGraphic;
        private readonly RotationScoreParticle[] particleBuffer = new RotationScoreParticle[RotationFallParticles.Capacity + RotationTargetParticles.Capacity];
        private bool particlesPrepared;
        private bool particlesDirty, trackParticleFrame;
        private int renderedParticleCount;
        private readonly RotationBoardCell[] fallSample =
            { new RotationBoardCell(), new RotationBoardCell(), new RotationBoardCell(), new RotationBoardCell() };
        private RotationBoardFrame particleFrame;
        private float particleFrameOffset;
        private RotationBoardFrame animationFrame;
        private readonly RotationBoardFrame liveFrame = new RotationBoardFrame();
        public Vector3 CellWorldPosition(float x, float y) => root.TransformPoint(projectionOrigin + new Vector2(x, y) * cellPitch);
        public float CellWorldSize => cellPitch * root.lossyScale.x;
        public BoardPresenter(RectTransform root, Image template, RotationBattlePresentation settings, RotationItemCatalog items = null, RotationAtlasSprites itemSprites = null, float verticalOffsetCells = 0)
        {
            this.items = items; this.itemSprites = itemSprites; this.verticalOffsetCells = verticalOffsetCells;
            this.root = root; this.settings = settings; canvas = root.GetComponentInParent<Canvas>();
            pool = new RotationCellPool(template, root); trail = new RotationFallTrail(settings.Motion);
            fallParticles = new RotationFallParticles(settings.Motion);
            var node = new GameObject("FallParticles", typeof(RectTransform), typeof(CanvasRenderer), typeof(RotationScoreParticleGraphic));
            var rect = (RectTransform)node.transform; rect.SetParent(root, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
            fallGraphic = node.GetComponent<RotationScoreParticleGraphic>(); fallGraphic.raycastTarget = false;
        }

        public void Render(RotationBattleSimulation model, RotationBattleEvent animation = null, float progress = 1, RotationBattleVisualFrame visual = null)
        {
            if (animation == null) { liveFrame.Refresh(model); Render(liveFrame, progress, visual); }
            else
            {
                if (animationFrame == null || !ReferenceEquals(animationFrame.Animation, animation)) animationFrame = new RotationBoardFrame(model, animation);
                Render(animationFrame, progress, visual);
            }
        }

        internal void Prewarm(RotationBattleSimulation model)
        {
            PrepareParticles();
            targetEdges.Prepare(model.PresentationColorTargets);
            // One edge-effect image per target colour and up to three mismatch badge layers per target.
            pool.Reserve(checked(2 * (model.BoardCapacity + 32) + 2 * model.OutlineCapacity
                + ColorTargetImages * (model.OutlineCapacity / 4) + 13 + RotationFallTrail.MaxImages));
        }

        public void Prewarm(RotationBoardFrame frame)
        {
            PrepareParticles();
            PrepareContour(frame.Target);
            bool colored = frame.ColorTargets.Length > 0;
            int count = contourRuns.Length * (colored ? 2 : 1)
                + 1 + frame.Ghost.Length + ColorTargetImages * frame.ColorTargets.Length;
            for (int i = 0; i < frame.Displayed.Count; i++)
            {
                var cell = frame.Displayed[i];
                count += HasMark(cell) || frame.After != null && frame.After.TryGetValue(cell.id, out var after) && HasMark(after) ? 2 : 1;
            }
            foreach (var cell in frame.Active) count += HasMark(cell) ? 2 : 1;
            pool.Reserve(count + RotationFallTrail.MaxImages);
        }
        private static bool HasMark(RotationBoardCell cell)
            => !string.IsNullOrEmpty(cell.effectId) || cell.mirror || cell.diamondMultiplier > 1;
        private void PrepareContour(RotationCell[] target)
        {
            if (!ReferenceEquals(target, contourCells) && !target.SequenceEqual(contourCells))
            {
                contourRuns = RotationOutlineGeometry.BuildRuns(target);
                outlineReveal.Finish();
            }
            contourCells = target;
        }

        public bool TickProjection(float delta)
        {
            bool moving = projection.Tick(delta);
            moving = outlineReveal.Tick(delta) || moving;
            moving = trail.Tick(delta) || moving;
            particlesDirty = targetParticles.Tick(delta) || particlesDirty;
            // Tick returns true for the last visible frame too, so an expired mesh is cleared.
            particlesDirty = fallParticles.Tick(delta) || particlesDirty;
            return moving;
        }
        internal void RefreshParticles()
        {
            if (!particlesDirty) return;
            // Flush where the controller would have rendered, after commands and movement for this tick.
            // Preserve idle motion samples: the next drop's trail/particle strength depends on their time.
            if (trackParticleFrame)
            {
                trail.Record(particleFrame.PieceSerial, particleFrame.Active, particleFrameOffset);
                fallParticles.Record(particleFrame.PieceSerial, particleFrame.Active, particleFrameOffset);
            }
            RenderParticles();
        }
        public bool AdjustZoom(float factor) => projection.AdjustZoom(factor, settings.MinimumZoom, settings.MaximumZoom);
        public void ResetFallEffects()
        {
            trail.Clear(); fallParticles.Clear(); fallGraphic.Clear(); renderedParticleCount = 0;
            particlesDirty = targetParticles.Count > 0;
        }
        public void Clear()
        {
            pool.Begin(); pool.End(); projection.Reset(); ResetFallEffects(); targetParticles.Clear();
            particlesDirty = trackParticleFrame = false; particleFrame = null;
            outlineReveal.Finish(); introLevel = null;
        }
        private void PrepareParticles()
        {
            if (particlesPrepared) return;
            fallGraphic.Prepare(particleBuffer); particlesPrepared = true;
        }
        internal void CaptureFall(RotationBattleSimulation model, float offset)
        {
            // Capture only the moving piece, before settlement replaces it. Ghost/bounds are unused.
            var active = model.FillPieceCells(fallSample) > 0 ? fallSample : Array.Empty<RotationBoardCell>();
            fallParticles.Record(model.PieceSerial, active, offset);
        }
        internal void PlayLandingParticles(RotationBattleEvent entry, int distance) => fallParticles.Impact(entry, distance);

        public void Render(RotationBoardFrame frame, float progress = 1, RotationBattleVisualFrame visual = null)
        {
            var animation = frame.Animation; var target = frame.Target;
            var active = frame.Active; var ghost = frame.Ghost; var displayed = frame.Displayed;
            bool fixedDemo = visual != null && visual.FreezeProjection;
            PrepareContour(target);
            if (!fixedDemo && animation == null && frame.LevelId != null && frame.LevelId != introLevel)
            {
                introLevel = frame.LevelId;
                outlineReveal.Begin(contourRuns, introRandom.Next(2) == 0);
                targetParticles.Clear();
            }
            float activeOffset = visual?.ActiveOffsetY ?? 0;
            particleFrame = frame; particleFrameOffset = activeOffset;
            trackParticleFrame = animation == null && !fixedDemo;
            if (animation == null && !fixedDemo)
            {
                trail.Record(frame.PieceSerial, active, activeOffset);
                fallParticles.Record(frame.PieceSerial, active, activeOffset);
            }
            else
            {
                trail.Clear(); fallParticles.Break();
                if (fixedDemo) fallParticles.Clear();
            }
            float targetSize, targetOrigin;
            if (fixedDemo)
            {
                targetSize = Mathf.Max(1, Mathf.Min(root.rect.width / (2 * visual.Radius + 3), root.rect.height / (visual.MaxY - visual.MinY + 3)));
                targetOrigin = (verticalOffsetCells - (visual.MaxY + visual.MinY) * .5f) * targetSize;
            }
            else RotationProjectionMotion.Fit(frame.HalfWidth, frame.HalfHeight, root.rect.width, root.rect.height, frame.SpawnHeight,
                verticalOffsetCells, out targetSize, out targetOrigin);
            projection.SetTarget(targetSize, targetOrigin, settings.Motion.projectionSeconds, immediate: fixedDemo);
            float size = projection.Pitch * (fixedDemo ? 1 : settings.BoardZoom * projection.ManualZoom);
            Vector2 origin = new Vector2(0, projection.OriginY);
            if (visual?.Landing != null)
                origin += new Vector2(visual.Landing.OffsetX, visual.Landing.OffsetY) / (canvas != null ? Mathf.Max(.001f, canvas.scaleFactor) : 1);
            Vector2 Position(float x, float y) => origin + new Vector2(x, y) * size;
            projectionOrigin = origin; cellPitch = size;
            Vector2 cellSize = Vector2.one * size * (1 - settings.CellGapRatio);
            // Evaluate settled coverage only. Moving replay cells and the falling/ghost piece are not committed coverage.
            targetOccupants.Clear();
            if (animation == null)
                foreach (var cell in displayed) targetOccupants[cell.Position] = cell.color;
            else if (progress >= 1)
                foreach (var cell in frame.After.Values) targetOccupants[cell.Position] = cell.color;
            if (fixedDemo) targetParticles.Clear();
            else if (!outlineReveal.Active) targetParticles.Observe(frame.ColorTargets, targetOccupants, animation == null || progress >= 1);
            pool.Begin();
            var outlineSprite = settings.OutlineSprite;
            if (outlineSprite != null)
            {
                PrepareContour(target);
                float pitch = RotationOutlineGeometry.Pitch(size, outlineSprite.rect.width * settings.OutlineWidth / outlineSprite.rect.height);
                float phase = settings.OutlineDashPixels / (2 * outlineSprite.rect.width);
                for (int index = 0; index < contourRuns.Length; index++)
                {
                    var run = contourRuns[index];
                    float revealStart = 0, revealEnd = 1;
                    if (!fixedDemo) outlineReveal.Range(index, run.Length, out revealStart, out revealEnd);
                    float angle = Mathf.Atan2(run.End.y - run.Start.y, run.End.x - run.Start.x) * Mathf.Rad2Deg;
                    pool.DrawTiledLine(Position((run.Start.x + run.End.x) * .25f, (run.Start.y + run.End.y) * .25f),
                        run.Length * size, settings.OutlineWidth, outlineSprite, settings.OutlineColor, angle,
                        pitch, phase, run.StartTurn, run.EndTurn, revealStart, revealEnd);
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
            var after = frame.After;
            for (int echo = RotationFallTrail.Copies - 1; echo >= 0; echo--)
                if (trail.Echo(echo, out float lag, out float alpha)) foreach (var cell in active)
                    DrawBlock(Position(cell.x, cell.y + activeOffset + lag), cellSize, cell.color, new Color(1, 1, 1, alpha));
            for (int i = 0; i < displayed.Count; i++)
            {
                var c = displayed[i];
                var position = Position(c.x, c.y); float scale = 1, angle = 0;
                if (animation != null)
                {
                    if (animation.Kind == RotationBattleEventKind.Spread) scale = frame.Spread.Scale(c.id, progress);
                    else if (animation.Kind == RotationBattleEventKind.Rotate)
                    {
                        angle = visual != null ? visual.TurnDegrees : 90 * animation.Direction * progress;
                        float radians = angle * Mathf.Deg2Rad;
                        position = Position(c.x * Mathf.Cos(radians) - c.y * Mathf.Sin(radians), c.x * Mathf.Sin(radians) + c.y * Mathf.Cos(radians));
                    }
                    else if (animation.Kind == RotationBattleEventKind.Clear && !after.ContainsKey(c.id)) scale = 1 - progress;
                    else if (animation.Kind == RotationBattleEventKind.Effect && !frame.Before.Contains(c.id)) scale = progress;
                    else if (animation.Kind == RotationBattleEventKind.Compact && visual?.Compact != null)
                    {
                        visual.Compact.Position(c.id, progress, out float x, out float y); position = Position(x, y);
                        if (!after.ContainsKey(c.id)) scale = 1 - progress;
                        else if (!frame.Before.Contains(c.id)) scale = progress;
                    }
                    else if (after.TryGetValue(c.id, out var destination)) position = Vector2.Lerp(position, Position(destination.x, destination.y), progress);
                }
                if (scale <= 0) continue;
                if (visual?.Landing != null) scale *= visual.Landing.Scale(c.id);
                var shown = animation?.Kind == RotationBattleEventKind.Effect && progress >= .5f && after.TryGetValue(c.id, out var changed) ? changed : c;
                DrawBlock(position, cellSize * scale, shown.color, Color.white, angle);
                DrawEffect(position, cellSize * scale, shown, angle);
            }
            if (animation == null) foreach (var c in active)
            { var p = Position(c.x, c.y + (visual?.ActiveOffsetY ?? 0)); DrawBlock(p, cellSize, c.color, Color.white); DrawEffect(p, cellSize, c); }
            if (!outlineReveal.Active || fixedDemo) targetEdges.Draw(pool, frame.ColorTargets, targetOccupants, origin, size);
            foreach (var requirement in frame.ColorTargets)
            {
                if (!targetOccupants.TryGetValue(requirement.Position, out var color)) continue;
                var position = Position(requirement.x, requirement.y);
                var tint = RotationScoreFeedback.CellColor(requirement.color);
                if (color != requirement.color)
                {
                    position += cellSize * .30f;
                    pool.Draw(position, cellSize * .36f, null, new Color(.06f, .08f, .12f, .98f));
                    pool.Draw(position, cellSize * .29f, null, new Color(.96f, .98f, 1, 1));
                    pool.Draw(position, cellSize * .22f, null, tint);
                }
            }
            pool.End();
            RenderParticles();
        }
        private void RenderParticles()
        {
            // Full renders refresh these coordinates for zoom, projection and landing shake.
            for (int i = 0; i < fallParticles.Count; i++)
            {
                var p = fallParticles.At(i);
                Color tint = Color.Lerp(RotationScoreFeedback.CellColor(p.Color), Color.white, p.Whiten);
                tint.a = p.Alpha;
                particleBuffer[i].Position = projectionOrigin + new Vector2(p.X, p.Y) * cellPitch;
                particleBuffer[i].Size = p.Size * cellPitch; particleBuffer[i].Color = tint;
                particleBuffer[i].Angle = 0;
            }
            for (int i = 0; i < targetParticles.Count; i++)
            {
                var p = targetParticles.At(i);
                float t = p.Age / p.Life;
                Color tint = Color.Lerp(RotationScoreFeedback.CellColor(p.Color), Color.white, .15f);
                tint.a = (1 - t) * Mathf.Clamp01(p.Age / .06f);
                int index = fallParticles.Count + i;
                particleBuffer[index].Position = projectionOrigin + p.Position * cellPitch;
                particleBuffer[index].Size = p.Size * cellPitch * (1 - .65f * t);
                particleBuffer[index].Color = tint; particleBuffer[index].Angle = p.Angle;
            }
            int count = fallParticles.Count + targetParticles.Count;
            // A stable empty mesh needs no rebuild; a final nonempty -> empty transition still does.
            if (count > 0 || renderedParticleCount > 0) fallGraphic.SetCount(count);
            renderedParticleCount = count;
            particlesDirty = false;
            // Contact flecks must remain visible over the two touching blocks.
            if (count > 0 && fallGraphic.transform.GetSiblingIndex() != root.childCount - 1)
                fallGraphic.rectTransform.SetAsLastSibling();
        }
        private void DrawBlock(Vector2 position, Vector2 size, string id, Color color, float angle = 0)
        {
            var sprite = settings.Sprite(id);
            if (sprite != null) pool.Draw(position, size, sprite, color, angle);
        }
        private void DrawEffect(Vector2 position, Vector2 size, RotationBoardCell cell, float angle = 0)
        {
            string id = !string.IsNullOrEmpty(cell.effectId) ? cell.effectId : cell.mirror ? "20005" : cell.diamondMultiplier > 1 ? "20006" : null;
            var item = items?.IsVisible(id) == true ? items.Get(id) : null; var sprite = item != null ? itemSprites?.Get(item.SpriteName) : null;
            if (sprite != null) pool.Draw(position, size * .72f, sprite, Color.white, angle);
        }
        public void Dispose()
        {
            pool.Dispose(); targetEdges.Dispose(); UnityEngine.Object.Destroy(fallGraphic.gameObject);
        }
    }
}
