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
        private readonly float verticalOffsetCells;
        private RotationCell[] contourCells = Array.Empty<RotationCell>();
        private RotationOutlineRun[] contourRuns = Array.Empty<RotationOutlineRun>();
        private readonly List<RectInt> fillRows = new List<RectInt>();
        private readonly RotationOutlineReveal outlineReveal = new RotationOutlineReveal();
        private readonly System.Random introRandom = new System.Random();
        private string introLevel;
        private Vector2 projectionOrigin;
        private float cellPitch;
        private readonly RotationProjectionMotion projection = new RotationProjectionMotion();
        private readonly RotationFallTrail trail;
        private readonly RotationFallParticles fallParticles;
        private readonly RotationScoreParticleGraphic fallGraphic;
        private readonly RotationDeadlockGlowGraphic deadlockGlow;
        private bool renderedDeadlock;
        private readonly RotationAxisFeedback axisFeedback = new RotationAxisFeedback();
        private Image axisPivotImage, axisInnerImage, axisGlowImage;
        private float axisGlowOpacity = 1f;
        private const int HaloImages = 3;
        private RotationBattleEvent clearEntry;
        private Vector2 clearCenter;
        private float clearRadius;
        private const float SpawnSeconds = .68f;
        private const int MaxFragments = 9 * RotationShapes.MaxPieceCells;
        private readonly SpawnFragment[] fragments = new SpawnFragment[MaxFragments];
        private readonly RotationScoreParticle[] spawnMotes = new RotationScoreParticle[MaxFragments];
        private readonly RotationScoreParticle[] particleBuffer = new RotationScoreParticle[RotationFallParticles.Capacity + MaxFragments];
        private int moteCount;
        private readonly Vector2[] spawnCells = new Vector2[RotationShapes.MaxPieceCells];
        private int spawnSerial = -1, spawnCount;
        private string spawnLevel;
        private Vector2 spawnCenter, spawnSpan;
        private Color spawnTint;
        private float spawnAge = SpawnSeconds;
        private bool spawnDirty;
        private int activeStart;
        private RotationBoardFrame activeFrame;
        private float activeFrameOffset;
        private bool activeFixedDemo;
        private bool particlesPrepared;
        private bool particlesDirty, trackParticleFrame;
        private int renderedParticleCount;
        private RotationBoardCell[] fallSample =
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
            var deadlockNode = new GameObject("DeadlockGlow", typeof(RectTransform), typeof(CanvasRenderer), typeof(RotationDeadlockGlowGraphic));
            var deadlockRect = (RectTransform)deadlockNode.transform; deadlockRect.SetParent(root, false);
            deadlockRect.anchorMin = Vector2.zero; deadlockRect.anchorMax = Vector2.one; deadlockRect.offsetMin = deadlockRect.offsetMax = Vector2.zero;
            deadlockGlow = deadlockNode.GetComponent<RotationDeadlockGlowGraphic>(); deadlockGlow.raycastTarget = false;
        }

        public void Render(RotationBattleSimulation model, RotationBattleEvent animation = null, float progress = 1, RotationBattleVisualFrame visual = null)
        {
            if (animation == null) { liveFrame.Refresh(model); Render(liveFrame, progress, visual); }
            else
            {
                if (animationFrame == null || !ReferenceEquals(animationFrame.Animation, animation))
                {
                    animationFrame = new RotationBoardFrame(model, animation);
                }
                Render(animationFrame, progress, visual);
            }
        }

        internal void Prewarm(RotationBattleSimulation model)
        {
            PrepareParticles();
            deadlockGlow.Prewarm(model.OutlineCapacity);
            // Shaft images: a full custom 7x7 shaft plus the hollow-shaft pivot marker.
            int shaft = (2 * RotationAxisGeometry.CustomRadius + 1) * (2 * RotationAxisGeometry.CustomRadius + 1) + 1;
            int outline = model.OutlineCapacity; // Four possible edges and at most one fill span per target cell.
            pool.Reserve(checked(2 * (model.BoardCapacity + 32) + outline + outline / 4
                + shaft + 3 * RotationShapes.MaxPieceCells + RotationFallTrail.MaxImages + HaloImages + outline / 4 + 8
                + model.MineCapacity * 2));
        }

        public void Prewarm(RotationBoardFrame frame)
        {
            PrepareParticles();
            PrepareContour(frame.Target);
            deadlockGlow.Prewarm(Math.Max(8, contourRuns.Length));
            int count = fillRows.Count + contourRuns.Length + frame.Axis.Length + 8 + frame.Ghost.Length
                + frame.ClearedTargets.Length + frame.Mines.Length * 2;
            for (int i = 0; i < frame.Displayed.Count; i++)
            {
                var cell = frame.Displayed[i];
                count += HasMark(cell) || frame.After != null && frame.After.TryGetValue(cell.id, out var after) && HasMark(after) ? 2 : 1;
            }
            foreach (var cell in frame.Active) count += HasMark(cell) ? 2 : 1;
            pool.Reserve(count + RotationFallTrail.MaxImages + HaloImages + 1);
        }
        private static bool HasMark(RotationBoardCell cell)
            => !string.IsNullOrEmpty(cell.effectId) || cell.mirror || cell.diamondMultiplier > 1;
        private void PrepareContour(RotationCell[] target)
        {
            if (!ReferenceEquals(target, contourCells) && !target.SequenceEqual(contourCells))
            {
                contourRuns = RotationOutlineGeometry.BuildRuns(target);
                fillRows.Clear();
                foreach (var cell in target.OrderBy(c => c.y).ThenBy(c => c.x))
                {
                    int last = fillRows.Count - 1;
                    if (last >= 0 && fillRows[last].y == cell.y && fillRows[last].xMax == cell.x)
                    {
                        var row = fillRows[last]; row.width++; fillRows[last] = row;
                    }
                    else fillRows.Add(new RectInt(cell.x, cell.y, 1, 1));
                }
                outlineReveal.Finish();
            }
            contourCells = target;
        }

        public bool TickProjection(float delta)
        {
            // Update three cached graphics only; do not invalidate the whole board.
            if (axisFeedback.Tick(delta)) ApplyAxisFeedback();
            bool moving = projection.Tick(delta);
            moving = outlineReveal.Tick(delta) || moving;
            moving = trail.Tick(delta) || moving;
            if (spawnAge < SpawnSeconds)
            {
                spawnAge = Mathf.Min(SpawnSeconds, spawnAge + Mathf.Max(0, delta));
                spawnDirty = true; // Refresh the active suffix, including its final normal frame.
            }
            // Tick returns true for the last visible frame too, so an expired mesh is cleared.
            particlesDirty = fallParticles.Tick(delta) || particlesDirty;
            return moving;
        }
        internal void RefreshParticles()
        {
            if (spawnDirty && activeFrame != null)
            {
                pool.Resume(activeStart);
                RenderActive(activeFrame, activeFrameOffset, activeFixedDemo);
                pool.End();
                particlesDirty = true;
            }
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
            CancelAxisFeedback();
            trail.Clear(); fallParticles.Clear(); fallGraphic.Clear(); renderedParticleCount = 0;
            particlesDirty = false;
            spawnAge = SpawnSeconds; moteCount = 0;
            spawnDirty = false; activeFrame = null;
        }
        public void Clear()
        {
            pool.Begin(); pool.End(); projection.Reset(); ResetFallEffects();
            particlesDirty = trackParticleFrame = false; particleFrame = null;
            outlineReveal.Finish(); introLevel = null;
            deadlockGlow.Clear(); renderedDeadlock = false;
            clearEntry = null; clearCenter = Vector2.zero; clearRadius = 0;
            spawnSerial = -1; spawnLevel = null;
        }
        internal void BeginAxisTurn(bool successful) { axisFeedback.BeginTurn(successful); ApplyAxisFeedback(); }
        internal void CompleteAxisTurn() => axisFeedback.CompleteTurn();
        internal void CancelAxisFeedback() { axisFeedback.Reset(); ApplyAxisFeedback(); }
        private void ApplyAxisFeedback()
        {
            float scale = axisFeedback.Scale;
            var value = new Vector3(scale, scale, 1f);
            if (axisPivotImage != null) axisPivotImage.rectTransform.localScale = value;
            if (axisInnerImage != null) axisInnerImage.rectTransform.localScale = value;
            if (axisGlowImage != null)
                axisGlowImage.color = new Color(1f, .96f, .71f, axisFeedback.GlowAlpha * axisGlowOpacity);
        }
        private void PrepareParticles()
        {
            if (particlesPrepared) return;
            fallGraphic.Prepare(particleBuffer); particlesPrepared = true;
        }
        internal void CaptureFall(RotationBattleSimulation model, float offset)
        {
            // Capture only the moving piece, before settlement replaces it. Ghost/bounds are unused.
            int count = model.PresentationState.current?.shape.Length ?? 0;
            if (count > 0 && fallSample.Length != count)
            {
                fallSample = new RotationBoardCell[count];
                for (int i = 0; i < count; i++) fallSample[i] = new RotationBoardCell();
            }
            var active = model.FillPieceCells(fallSample) > 0 ? fallSample : Array.Empty<RotationBoardCell>();
            fallParticles.Record(model.PieceSerial, active, offset);
        }
        internal void PlayLandingParticles(RotationBattleEvent entry, int distance) => fallParticles.Impact(entry, distance);
        internal void PlayClearDots(RotationBattleEvent entry) { fallParticles.ClearBurst(entry); }

        public void Render(RotationBoardFrame frame, float progress = 1, RotationBattleVisualFrame visual = null)
        {
            var animation = frame.Animation; var target = frame.Target;
            var active = frame.Active; var ghost = frame.Ghost; var displayed = frame.Displayed;
            bool fixedDemo = visual != null && visual.FreezeProjection;
            bool clearing = animation?.Kind == RotationBattleEventKind.Clear && !fixedDemo;
            float clearElapsed = clearing ? visual != null ? visual.ClearElapsed : progress * settings.Duration(RotationBattleEventKind.Clear) : 0;
            if (clearing && !ReferenceEquals(clearEntry, animation))
            {
                clearEntry = animation; clearCenter = Vector2.zero; clearRadius = 1;
                foreach (var cell in animation.Cells) clearCenter += new Vector2(cell.x, cell.y);
                clearCenter /= Mathf.Max(1, animation.Cells.Length);
                foreach (var cell in animation.Cells)
                    clearRadius = Mathf.Max(clearRadius, Vector2.Distance(clearCenter, new Vector2(cell.x, cell.y)) + .7f);
            }
            PrepareContour(target);
            if (!fixedDemo && animation == null && frame.LevelId != null && frame.LevelId != introLevel)
            {
                introLevel = frame.LevelId;
                outlineReveal.Begin(contourRuns, introRandom.Next(2) == 0);
            }
            float activeOffset = visual?.ActiveOffsetY ?? 0;
            TrackSpawn(frame, activeOffset, fixedDemo);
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
            if (clearing)
            {
                RotationClearFeedback.Recoil(clearElapsed, RotationClearFeedback.Strong(animation.Cells.Length, animation.Combo), out float x, out float y);
                origin += new Vector2(x, y) * (root.rect.width / 230.4f);
            }
            if (visual?.Landing != null)
                origin += new Vector2(visual.Landing.OffsetX, visual.Landing.OffsetY) / (canvas != null ? Mathf.Max(.001f, canvas.scaleFactor) : 1);
            Vector2 Position(float x, float y) => origin + new Vector2(x, y) * size;
            projectionOrigin = origin; cellPitch = size;
            Vector2 cellSize = Vector2.one * size * (1 - settings.CellGapRatio);
            pool.Begin();
            foreach (var row in fillRows)
                pool.Draw(Position(row.x + (row.width - 1) * .5f, row.y), new Vector2(row.width * size, size), null, settings.TargetFillColor);
            if (!fixedDemo && frame.ClearedTargets != null && frame.ClearedTargets.Length > 0)
                foreach (var clearedCell in frame.ClearedTargets)
                    pool.Draw(Position(clearedCell.x, clearedCell.y), cellSize, null, new Color(.45f, .95f, 1f, .24f));
            if (!fixedDemo && frame.Mines != null && frame.Mines.Length > 0)
            {
                var mineIcon = itemSprites?.Get("square_baozha");
                foreach (var m in frame.Mines)
                {
                    var pos = Position(m.x, m.y);
                    pool.DrawHalo(pos, cellSize * 1.56f, new Color(1f, .34f, .24f, .48f));
                    if (mineIcon != null) pool.Draw(pos, cellSize * .78f, mineIcon, Color.white);
                    else pool.Draw(pos, cellSize * .58f, null, new Color(1f, .34f, .24f, .94f));
                }
            }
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
            var shaftArmSprite = settings.ShaftArmSprite;
            var pivotSprite = settings.PivotSprite;
            var pivotInnerSprite = settings.PivotInnerSprite;
            axisPivotImage = axisInnerImage = axisGlowImage = null;
            if (shaftArmSprite != null || pivotSprite != null)
            {
                // Reserve capacity up front, but bind the halo only during success feedback.
                // Keep it in the board prefix so active-piece suffix refreshes cannot reuse it.
                if (!fixedDemo && pivotSprite != null && axisFeedback.HasGlow)
                    axisGlowImage = pool.DrawHalo(Position(0, 0), cellSize * 2.76f, Color.clear);
                // The whole shaft turns rigidly about the origin together with the settled structure; the inner core counter-rotates.
                float angle = animation?.Kind == RotationBattleEventKind.Rotate ? (visual != null ? visual.TurnDegrees : 90 * animation.Direction * progress) : 0;
                float radians = angle * Mathf.Deg2Rad, cos = Mathf.Cos(radians), sin = Mathf.Sin(radians);
                bool shaftLocked = !fixedDemo && frame.LockedTorqueDrops > 0;
                bool shaftCw = !fixedDemo && !shaftLocked && frame.IsCwOnly;
                Color armTint = shaftLocked ? new Color(.78f, .94f, 1f, 1f)
                    : shaftCw ? new Color(1f, .76f, .52f, 1f) : Color.white;
                Color pivotTint = shaftLocked ? new Color(.76f, .94f, 1f, 1f)
                    : shaftCw ? new Color(1f, .64f, .36f, 1f) : Color.white;
                bool hollow = true;
                foreach (var cell in frame.Axis)
                {
                    bool center = cell.x == 0 && cell.y == 0;
                    hollow &= !center;
                    var pos = Position(cell.x * cos - cell.y * sin, cell.x * sin + cell.y * cos);
                    if (center)
                    {
                        if (shaftLocked) pool.DrawHalo(pos, cellSize * 1.78f, new Color(.40f, .88f, 1f, .58f));
                        else if (shaftCw) pool.DrawHalo(pos, cellSize * 1.78f, new Color(1f, .54f, .24f, .52f));
                        if (pivotSprite != null) axisPivotImage = pool.Draw(pos, cellSize, pivotSprite, pivotTint, angle);
                        if (pivotInnerSprite != null) axisInnerImage = pool.Draw(pos, cellSize, pivotInnerSprite, pivotTint, -angle);
                    }
                    else if (shaftArmSprite != null)
                    {
                        pool.Draw(pos, cellSize, shaftArmSprite, armTint, angle);
                    }
                }
                // Hollow shafts still mark the rotation centre; settled blocks drawn later cover it.
                if (hollow && pivotSprite != null)
                {
                    var centerPos = Position(0, 0);
                    var tint = new Color(1, 1, 1, .6f);
                    axisPivotImage = pool.Draw(centerPos, cellSize * .56f, pivotSprite, tint, angle);
                    if (pivotInnerSprite != null) axisInnerImage = pool.Draw(centerPos, cellSize * .56f, pivotInnerSprite, tint, -angle);
                }
                axisGlowOpacity = hollow ? .6f : 1f;
                if (hollow && axisGlowImage != null) axisGlowImage.rectTransform.sizeDelta = cellSize * (2.76f * .56f);
                if (!fixedDemo) ApplyAxisFeedback();
            }
            if (animation == null)
            {
                var ghostSprite = settings.GhostSprite;
                if (frame.PlacementHint.Valid && ghostSprite != null)
                {
                    var tint = frame.PlacementHint.IsAligned ? new Color(.5f, 1f, .7f, .84f)
                        : new Color(1f, .86f, .4f, .78f);
                    foreach (var hintCell in frame.PlacementHint.Cells)
                        pool.Draw(Position(hintCell.x, hintCell.y), cellSize, ghostSprite, tint);
                }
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
                var center = new Vector2(c.x, c.y);
                var position = Position(center.x, center.y); float scale = 1, angle = 0;
                Vector2 dropletScale = Vector2.one;
                if (animation != null)
                {
                    if (animation.Kind == RotationBattleEventKind.Spread) scale = frame.Spread.Scale(c.id, progress);
                    else if (animation.Kind == RotationBattleEventKind.Rotate)
                    {
                        angle = visual != null ? visual.TurnDegrees : 90 * animation.Direction * progress;
                        float radians = angle * Mathf.Deg2Rad;
                        position = Position(center.x * Mathf.Cos(radians) - center.y * Mathf.Sin(radians), center.x * Mathf.Sin(radians) + center.y * Mathf.Cos(radians));
                    }
                    else if (animation.Kind == RotationBattleEventKind.Clear && !after.ContainsKey(c.id))
                        scale = fixedDemo ? 1 - progress : RotationClearFeedback.BlockScale(clearElapsed);
                    else if (animation.Kind == RotationBattleEventKind.Effect && !frame.Before.Contains(c.id)) scale = progress;
                    else if (animation.Kind == RotationBattleEventKind.Compact && visual?.Compact != null)
                    {
                        visual.Compact.Sample(c.id, progress, out float x, out float y, out float dropAngle, out float sx, out float sy);
                        position = Position(x + center.x - c.x, y + center.y - c.y);
                        if (c.IsWater) { angle = dropAngle; dropletScale = new Vector2(sx, sy); }
                        if (!after.ContainsKey(c.id)) scale = 1 - progress;
                        else if (!frame.Before.Contains(c.id)) scale = progress;
                    }
                    else if (after.TryGetValue(c.id, out var destination)) position = Vector2.Lerp(position, Position(destination.x + center.x - c.x, destination.y + center.y - c.y), progress);
                }
                if (scale <= 0) continue;
                var shown = animation?.Kind == RotationBattleEventKind.Effect && progress >= .5f && after.TryGetValue(c.id, out var changed) ? changed : c;
                if (visual?.Landing != null)
                {
                    float land = visual.Landing.Scale(c.id);
                    if (shown.IsWater && Mathf.Abs(land - 1f) > .001f)
                    {
                        float sy = Mathf.Clamp(1f - (1f - land) * 1.85f, .72f, 1.28f);
                        dropletScale = new Vector2(dropletScale.x / sy, dropletScale.y * sy);
                    }
                    else scale *= land;
                }
                DrawBlock(position, cellSize * scale, shown.color, Color.white, angle, dropletScale);
                DrawEffect(position, cellSize * scale, shown, angle);
            }
            float clearAge = clearing && clearElapsed >= RotationClearFeedback.Anticipation ? RotationClearFeedback.BurstAge(clearElapsed) : -1;
            if (clearing && RotationClearFeedback.Flash(clearElapsed) > 0)
                pool.DrawHalo(Position(clearCenter.x, clearCenter.y), Vector2.one * (size * clearRadius * 2.4f),
                    new Color(.78f, 1, 1, RotationClearFeedback.Flash(clearElapsed)));
            fallGraphic.SetClearImpact(Position(clearCenter.x, clearCenter.y), clearRadius * size, clearAge,
                clearing && RotationClearFeedback.Strong(animation.Cells.Length, animation.Combo));
            activeStart = pool.Used;
            activeFrame = frame; activeFrameOffset = activeOffset; activeFixedDemo = fixedDemo;
            RenderActive(frame, activeOffset, fixedDemo);
            pool.End();
            var enclosed = fixedDemo ? Array.Empty<RotationCell>() : frame.Enclosed;
            if (enclosed != null && enclosed.Length > 0)
            {
                deadlockGlow.Render(enclosed, origin, size, animation != null && animation.Kind == RotationBattleEventKind.Lose, progress);
                int topIndex = fallGraphic.transform.GetSiblingIndex() == root.childCount - 1 ? root.childCount - 2 : root.childCount - 1;
                if (deadlockGlow.transform.GetSiblingIndex() < topIndex)
                    deadlockGlow.rectTransform.SetAsLastSibling();
                renderedDeadlock = true;
            }
            else if (renderedDeadlock)
            {
                deadlockGlow.Clear();
                renderedDeadlock = false;
            }
            RenderParticles();
        }
        private void RenderActive(RotationBoardFrame frame, float activeOffset, bool fixedDemo)
        {
            spawnDirty = false;
            var animation = frame.Animation;
            var active = frame.Active;
            float size = cellPitch;
            Vector2 cellSize = Vector2.one * size * (1 - settings.CellGapRatio);
            Vector2 Position(float x, float y) => projectionOrigin + new Vector2(x, y) * size;
            bool glowing = spawnAge < SpawnSeconds && animation == null && !fixedDemo;
            float t = glowing ? spawnAge / SpawnSeconds : 1;
            float reveal = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.18f, .71f, t));
            float pulse = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, .25f, t))
                * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.28f, 1, t)));
            var glowPosition = Position(spawnCenter.x, spawnCenter.y);
            var glowSize = (spawnSpan + Vector2.one * 1.85f) * (size * Mathf.Lerp(.58f, 1, Mathf.SmoothStep(0, 1, t * 2)));
            if (glowing && pulse > 0)
            {
                var color = spawnTint; color.a = pulse * .93f;
                pool.DrawHalo(glowPosition, glowSize, color);
            }
            moteCount = 0;
            int unitIndex = 0;
            if (animation == null) foreach (var c in active)
            {
                var center = new Vector2(c.x, c.y);
                var p = Position(center.x, center.y + activeOffset);
                if (glowing && t < .90f)
                {
                    var sprite = settings.Sprite(c.color);
                    if (sprite != null)
                    {
                        PrepareFragments(unitIndex, center, 1, t);
                        pool.DrawFragments(p, cellSize, sprite, fragments, 9 * unitIndex);
                    }
                }
                else DrawBlock(p, cellSize, c.color, Color.white);
                DrawEffect(p, cellSize, c, alpha: Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.66f, .90f, t)));
                if (frame.ActiveIsDot && itemSprites != null)
                {
                    var dotIcon = itemSprites.Get("square_zuanshi");
                    if (dotIcon != null) pool.Draw(p, cellSize * .68f, dotIcon, new Color(1f, 1f, 1f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.55f, .88f, t))));
                }
                unitIndex++;
            }
            // A soft core briefly veils the face so the piece appears inside the light.
            if (glowing && pulse > 0 && reveal < 1)
                pool.DrawHalo(glowPosition, glowSize * .72f, new Color(1, .98f, .94f, .38f * pulse * (1 - reveal)));
        }
        private void PrepareFragments(int unit, Vector2 center, float factor, float t)
        {
            // Keep version 2's stagger and cubic arrival; its two emitters sit in the flanks of the glow.
            var haloSpan = spawnSpan + Vector2.one * 1.85f;
            float side = (unit & 1) == 0 ? -1 : 1;
            for (int y = 0; y < 3; y++) for (int x = 0; x < 3; x++)
            {
                float delay = ((unit * 7 + y * 3 + x * 5) % 11) * .021f;
                float phase = Mathf.InverseLerp(.08f + delay, .68f + delay, t);
                float left = 1 - phase, ease = 1 - left * left * left;
                var from = spawnCenter + Vector2.Scale(haloSpan, new Vector2(side * (.24f + x * .045f), -.13f - y * .05f));
                var to = center + new Vector2(x - 1, y - 1) * (factor / 3);
                int index = 9 * unit + 3 * y + x;
                fragments[index].Offset = (from - to) * ((1 - ease) * cellPitch);
                fragments[index].Alpha = Mathf.InverseLerp(0, .12f, phase) * Mathf.Lerp(.35f, 1, ease);
                if (phase <= 0 || phase >= .9f) continue;
                var tail = Vector2.Lerp(from, to, Mathf.Max(0, ease - .12f));
                spawnMotes[moteCount].Position = projectionOrigin + tail * cellPitch;
                spawnMotes[moteCount].Size = .10f * factor * cellPitch;
                spawnMotes[moteCount++].Color = new Color(.70f, .97f, 1, Mathf.Sin(phase * Mathf.PI) * .72f);
            }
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
            if (moteCount > 0) Array.Copy(spawnMotes, 0, particleBuffer, fallParticles.Count, moteCount);
            int count = fallParticles.Count + moteCount;
            // A stable empty mesh needs no rebuild; a final nonempty -> empty transition still does.
            if (count > 0 || renderedParticleCount > 0) fallGraphic.SetCount(count);
            renderedParticleCount = count;
            particlesDirty = false;
            // Contact flecks must remain visible over the two touching blocks.
            if (count > 0 && fallGraphic.transform.GetSiblingIndex() != root.childCount - 1)
                fallGraphic.rectTransform.SetAsLastSibling();
        }
        private void TrackSpawn(RotationBoardFrame frame, float offset, bool fixedDemo)
        {
            var cells = frame.Active;
            if (fixedDemo || frame.Animation != null || cells.Length == 0) { spawnAge = SpawnSeconds; return; }
            if (spawnSerial != frame.PieceSerial || spawnLevel != frame.LevelId)
            {
                spawnSerial = frame.PieceSerial; spawnLevel = frame.LevelId;
                spawnCount = Mathf.Min(cells.Length, spawnCells.Length);
                var min = new Vector2(cells[0].x, cells[0].y); var max = min;
                for (int i = 0; i < spawnCount; i++)
                {
                    var p = new Vector2(cells[i].x, cells[i].y); spawnCells[i] = p;
                    min = Vector2.Min(min, p); max = Vector2.Max(max, p);
                }
                spawnCenter = (min + max) * .5f; spawnSpan = max - min + Vector2.one;
                spawnTint = Color.Lerp(RotationScoreFeedback.CellColor(cells[0].color), Color.white, .40f);
                spawnAge = 0;
            }
            if (spawnAge >= SpawnSeconds) return;
            if (Mathf.Abs(offset) > .01f || cells.Length != spawnCount) { spawnAge = SpawnSeconds; return; }
            for (int i = 0; i < spawnCount; i++)
                if (cells[i].x != spawnCells[i].x || cells[i].y != spawnCells[i].y) { spawnAge = SpawnSeconds; return; }
        }
        private void DrawBlock(Vector2 position, Vector2 size, string id, Color color, float angle = 0, Vector2? localScale = null)
        {
            var sprite = settings.Sprite(id);
            if (sprite != null) pool.Draw(position, size, sprite, color, angle, localScale);
        }
        private void DrawEffect(Vector2 position, Vector2 size, RotationBoardCell cell, float angle = 0, float alpha = 1)
        {
            string id = !string.IsNullOrEmpty(cell.effectId) ? cell.effectId : cell.mirror ? "20005" : cell.diamondMultiplier > 1 ? "20006" : null;
            var item = items?.IsVisible(id) == true ? items.Get(id) : null; var sprite = item != null ? itemSprites?.Get(item.SpriteName) : null;
            if (sprite != null) pool.Draw(position, size * .72f, sprite, new Color(1, 1, 1, alpha), angle);
        }
        public void Dispose()
        {
            axisFeedback.Reset(); axisPivotImage = axisInnerImage = axisGlowImage = null;
            pool.Dispose(); UnityEngine.Object.Destroy(deadlockGlow.gameObject); UnityEngine.Object.Destroy(fallGraphic.gameObject);
        }
    }
}
