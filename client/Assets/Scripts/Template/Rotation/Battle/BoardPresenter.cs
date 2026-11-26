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
        private readonly bool ownsPool;
        private readonly Canvas canvas;
        private readonly RotationItemCatalog items;
        private readonly RotationAtlasSprites itemSprites;
        private readonly float verticalOffsetCells;
        private RotationCell[] contourCells = Array.Empty<RotationCell>();
        private RotationOutlineRun[] contourRuns = Array.Empty<RotationOutlineRun>();
        private readonly List<RectInt> fillRows = new List<RectInt>();
        private readonly RotationOutlineReveal outlineReveal = new RotationOutlineReveal();
        private readonly System.Random introRandom = new System.Random();
        private string introLevel, introPhase;
        private Vector2 projectionOrigin;
        private float cellPitch;
        private readonly RotationProjectionMotion projection = new RotationProjectionMotion();
        private readonly RotationFallTrail trail;
        private readonly RotationFallParticles fallParticles;
        private readonly RotationScoreParticleGraphic fallGraphic;
        private readonly RotationDeadlockGlowGraphic deadlockGlow;
        private readonly RotationPhaseBubbleGraphic phaseBubble;
        private readonly RotationAxisLockGraphic axisLockGraphic;
        private readonly Image axisLockBadge;
        private string lockTrackLevel;
        private bool lockTrackLocked;
        private int lockTrackRemaining, lockTrackTotal;
        private readonly List<RotationPhaseBubbleItem> phaseBubbleItems = new List<RotationPhaseBubbleItem>(RotationPhaseBubbleGraphic.MaxBubbles);
        private readonly Dictionary<int, int> phaseCellOrder = new Dictionary<int, int>();
        private readonly List<(int kind, int key, float x, float y, float hue, float seed)> phaseSortScratch =
            new List<(int kind, int key, float x, float y, float hue, float seed)>(24);
        private int[] phaseLaserOrder = Array.Empty<int>();
        private int[] phaseMineOrder = Array.Empty<int>();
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
        private bool skipNextOutlineReveal;
        public Vector3 CellWorldPosition(float x, float y) => root.TransformPoint(projectionOrigin + new Vector2(x, y) * cellPitch);
        public float CellWorldSize => cellPitch * root.lossyScale.x;
        internal bool HasProjection => cellPitch > 0.01f;
        internal void SkipNextOutlineReveal() => skipNextOutlineReveal = true;
        public BoardPresenter(RectTransform root, Image template, RotationBattlePresentation settings, RotationItemCatalog items = null, RotationAtlasSprites itemSprites = null, float verticalOffsetCells = 0)
            : this(root, template, settings, items, itemSprites, verticalOffsetCells, null) { }
        internal BoardPresenter(RectTransform root, Image template, RotationBattlePresentation settings, RotationItemCatalog items, RotationAtlasSprites itemSprites, float verticalOffsetCells, RotationCellPool sharedPool)
        {
            this.items = items; this.itemSprites = itemSprites; this.verticalOffsetCells = verticalOffsetCells;
            this.root = root; this.settings = settings; canvas = root.GetComponentInParent<Canvas>();
            ownsPool = sharedPool == null;
            pool = sharedPool ?? new RotationCellPool(template, root);
            pool.Clear();
            trail = new RotationFallTrail(settings.Motion);
            fallParticles = new RotationFallParticles(settings.Motion);
            var node = new GameObject("FallParticles", typeof(RectTransform), typeof(CanvasRenderer), typeof(RotationScoreParticleGraphic));
            var rect = (RectTransform)node.transform; rect.SetParent(root, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
            fallGraphic = node.GetComponent<RotationScoreParticleGraphic>(); fallGraphic.raycastTarget = false;
            var deadlockNode = new GameObject("DeadlockGlow", typeof(RectTransform), typeof(CanvasRenderer), typeof(RotationDeadlockGlowGraphic));
            var deadlockRect = (RectTransform)deadlockNode.transform; deadlockRect.SetParent(root, false);
            deadlockRect.anchorMin = Vector2.zero; deadlockRect.anchorMax = Vector2.one; deadlockRect.offsetMin = deadlockRect.offsetMax = Vector2.zero;
            deadlockGlow = deadlockNode.GetComponent<RotationDeadlockGlowGraphic>(); deadlockGlow.raycastTarget = false;
            var bubbleNode = new GameObject("PhaseBubble", typeof(RectTransform), typeof(CanvasRenderer), typeof(RotationPhaseBubbleGraphic));
            var bubbleRect = (RectTransform)bubbleNode.transform; bubbleRect.SetParent(root, false);
            bubbleRect.anchorMin = Vector2.zero; bubbleRect.anchorMax = Vector2.one; bubbleRect.offsetMin = bubbleRect.offsetMax = Vector2.zero;
            phaseBubble = bubbleNode.GetComponent<RotationPhaseBubbleGraphic>(); phaseBubble.raycastTarget = false;
            var lockNode = new GameObject("AxisLockFx", typeof(RectTransform), typeof(CanvasRenderer), typeof(RotationAxisLockGraphic));
            var lockRect = (RectTransform)lockNode.transform; lockRect.SetParent(root, false);
            lockRect.anchorMin = Vector2.zero; lockRect.anchorMax = Vector2.one; lockRect.offsetMin = lockRect.offsetMax = Vector2.zero;
            axisLockGraphic = lockNode.GetComponent<RotationAxisLockGraphic>(); axisLockGraphic.raycastTarget = false;
            var lockBadgeNode = new GameObject("AxisLockBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var lockBadgeRect = (RectTransform)lockBadgeNode.transform; lockBadgeRect.SetParent(root, false);
            lockBadgeRect.anchorMin = lockBadgeRect.anchorMax = lockBadgeRect.pivot = new Vector2(.5f, .5f);
            axisLockBadge = lockBadgeNode.GetComponent<Image>(); axisLockBadge.raycastTarget = false; axisLockBadge.preserveAspect = true;
            lockBadgeNode.SetActive(false);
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
            int fullBudget = checked(4 * (model.BoardCapacity + 32) + outline + outline / 4
                + shaft + 3 * RotationShapes.MaxPieceCells + RotationFallTrail.MaxImages + HaloImages + outline / 4 + 32
                + model.MineCapacity * 3 + model.LaserCapacity * 14);
            int immediateMin = Math.Min(fullBudget, Math.Max(148, outline + 96));
            pool.ReserveDeferred(fullBudget, immediateMin);
        }

        public void Prewarm(RotationBoardFrame frame)
        {
            PrepareParticles();
            PrepareContour(frame.Target);
            deadlockGlow.Prewarm(Math.Max(8, contourRuns.Length));
            int count = fillRows.Count + contourRuns.Length + frame.Axis.Length + 16 + frame.Ghost.Length
                + frame.ClearedTargets.Length + frame.Mines.Length * 3 + frame.Lasers.Length * 8 + frame.FiredLasers.Length * 10;
            for (int i = 0; i < frame.Displayed.Count; i++)
            {
                var cell = frame.Displayed[i];
                count += HasMark(cell) || frame.After != null && frame.After.TryGetValue(cell.id, out var after) && HasMark(after) ? 4 : 3;
            }
            foreach (var cell in frame.Active) count += HasMark(cell) ? 2 : 1;
            pool.Reserve(count + RotationFallTrail.MaxImages + HaloImages + 8);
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
            if (pool.HasPendingWarm) pool.WarmStep(16);
            // Update three cached graphics only; do not invalidate the whole board.
            if (axisFeedback.Tick(delta)) ApplyAxisFeedback();
            if (axisLockGraphic.Tick(delta)) ApplyAxisLockVisual();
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
            outlineReveal.Finish(); introLevel = introPhase = null;
            deadlockGlow.Clear(); phaseBubble.Clear(); renderedDeadlock = false;
            axisLockGraphic.Clear(); axisLockBadge.gameObject.SetActive(false);
            lockTrackLevel = null; lockTrackLocked = false; lockTrackRemaining = lockTrackTotal = 0;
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
        internal void PlayPhaseDots(RotationBattleEvent entry) { fallParticles.FrostBurst(entry); }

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
            if (!fixedDemo && frame.LevelId != null && (animation == null || animation.Kind == RotationBattleEventKind.Phase))
            {
                string phaseKey = frame.PhaseId ?? frame.LevelId;
                if (frame.LevelId != introLevel || phaseKey != introPhase)
                {
                    introLevel = frame.LevelId;
                    introPhase = phaseKey;
                    if (skipNextOutlineReveal)
                    {
                        skipNextOutlineReveal = false;
                        outlineReveal.Finish();
                    }
                    else
                    {
                        outlineReveal.Begin(contourRuns, introRandom.Next(2) == 0);
                    }
                }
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
            float turnAngle = animation?.Kind == RotationBattleEventKind.Rotate ? (visual != null ? visual.TurnDegrees : 90 * animation.Direction * progress) : 0;
            float turnRad = turnAngle * Mathf.Deg2Rad, turnCos = Mathf.Cos(turnRad), turnSin = Mathf.Sin(turnRad);
            bool isPhaseAnim = !fixedDemo && animation?.Kind == RotationBattleEventKind.Phase;
            if (isPhaseAnim) BuildPhaseBubbles(frame, displayed);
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
            var axisLockSprite = settings.AxisLockSprite;
            axisPivotImage = axisInnerImage = axisGlowImage = null;
            if (shaftArmSprite != null || pivotSprite != null)
            {
                // Reserve capacity up front, but bind the halo only during success feedback.
                // Keep it in the board prefix so active-piece suffix refreshes cannot reuse it.
                if (!fixedDemo && pivotSprite != null && axisFeedback.HasGlow)
                    axisGlowImage = pool.DrawHalo(Position(0, 0), cellSize * 2.76f, Color.clear);
                // The whole shaft turns rigidly about the origin together with the settled structure; the inner core counter-rotates.
                float angle = turnAngle;
                float cos = turnCos, sin = turnSin;
                bool shaftLocked = !fixedDemo && frame.IsTorqueLocked;
                bool shaftCw = !fixedDemo && !shaftLocked && frame.IsCwOnly;
                bool shaftCcw = !fixedDemo && !shaftLocked && !shaftCw && frame.IsCcwOnly;
                Color armTint = shaftCw ? new Color(1f, .76f, .52f, 1f)
                    : shaftCcw ? new Color(.48f, 1f, .84f, 1f) : Color.white;
                Color pivotTint = shaftCw ? new Color(1f, .64f, .36f, 1f)
                    : shaftCcw ? new Color(.28f, .98f, .78f, 1f) : Color.white;
                bool hollow = true;
                foreach (var cell in frame.Axis)
                {
                    bool center = cell.x == 0 && cell.y == 0;
                    hollow &= !center;
                    var pos = Position(cell.x * cos - cell.y * sin, cell.x * sin + cell.y * cos);
                    if (center)
                    {
                        if (shaftLocked && axisLockSprite == null)
                            pool.DrawHalo(pos, cellSize * 1.78f, new Color(.40f, .88f, 1f, .58f));
                        else if (shaftCw)
                        {
                            pool.DrawHalo(pos, cellSize * 1.88f, new Color(1f, .54f, .24f, .54f));
                            pool.Draw(pos + new Vector2(size * .58f, size * .18f), new Vector2(size * .34f, size * .10f), null, new Color(1f, .82f, .42f, .88f), -38f);
                            pool.Draw(pos + new Vector2(-size * .58f, -size * .18f), new Vector2(size * .34f, size * .10f), null, new Color(1f, .82f, .42f, .88f), -38f);
                        }
                        else if (shaftCcw)
                        {
                            pool.DrawHalo(pos, cellSize * 1.88f, new Color(.16f, .96f, .76f, .56f));
                            pool.Draw(pos + new Vector2(-size * .58f, size * .18f), new Vector2(size * .34f, size * .10f), null, new Color(.55f, 1f, .88f, .92f), 38f);
                            pool.Draw(pos + new Vector2(size * .58f, -size * .18f), new Vector2(size * .34f, size * .10f), null, new Color(.55f, 1f, .88f, .92f), 38f);
                        }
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
                UpdateAxisLockOverlay(frame, Position(0, 0), size * (1 - settings.CellGapRatio), shaftLocked, hollow, fixedDemo);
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
                var position = Position(center.x, center.y); float scale = 1, angle = 0, cellAlpha = 1f;
                Vector2 dropletScale = Vector2.one;
                if (animation != null)
                {
                    if (animation.Kind == RotationBattleEventKind.Spread) scale = frame.Spread.Scale(c.id, progress);
                    else if (animation.Kind == RotationBattleEventKind.Rotate)
                    {
                        angle = turnAngle;
                        position = Position(center.x * turnCos - center.y * turnSin, center.x * turnSin + center.y * turnCos);
                    }
                    else if (animation.Kind == RotationBattleEventKind.Clear && !after.ContainsKey(c.id))
                        scale = fixedDemo ? 1 - progress : RotationClearFeedback.BlockScale(clearElapsed);
                    else if (animation.Kind == RotationBattleEventKind.Effect && !frame.Before.Contains(c.id)) scale = progress;
                    else if (animation.Kind == RotationBattleEventKind.Phase && !frame.Before.Contains(c.id))
                    {
                        int order = phaseCellOrder.TryGetValue(c.id, out int ord) ? ord : 0;
                        RotationPhaseBubbleGraphic.EvaluateBrickPop(order, progress, out float popY, out scale, out dropletScale, out cellAlpha);
                        position = Position(center.x, center.y + popY);
                    }
                    else if (animation.Kind == RotationBattleEventKind.Compact && visual?.Compact != null)
                    {
                        visual.Compact.Sample(c.id, progress, out float x, out float y, out float dropAngle, out float sx, out float sy);
                        position = Position(x + center.x - c.x, y + center.y - c.y);
                        if (c.IsWater) { angle = dropAngle; dropletScale = new Vector2(sx, sy); }
                        if (!after.ContainsKey(c.id)) scale = 1 - progress;
                        else if (!frame.Before.Contains(c.id)) scale = progress;
                    }
                    else if (after.TryGetValue(c.id, out var destination))
                    {
                        float slideT = animation.Kind == RotationBattleEventKind.Phase ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress / .62f)) : progress;
                        position = Vector2.Lerp(position, Position(destination.x + center.x - c.x, destination.y + center.y - c.y), slideT);
                    }
                }
                if (scale <= 0 || cellAlpha <= .005f) continue;
                var shown = (animation?.Kind == RotationBattleEventKind.Effect || animation?.Kind == RotationBattleEventKind.Phase || animation?.Kind == RotationBattleEventKind.Clear)
                    && progress >= .35f && after != null && after.TryGetValue(c.id, out var changed) ? changed : c;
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
                DrawBlock(position, cellSize * scale, shown.color, new Color(1f, 1f, 1f, cellAlpha), angle, dropletScale);
                DrawEffect(position, cellSize * scale, shown, angle, cellAlpha);
                if (shown.ice > 0) DrawIceShell(position, cellSize * scale, shown.ice, angle, cellAlpha, dropletScale);
            }
            if (!fixedDemo && frame.Lasers != null && frame.Lasers.Length > 0)
            {
                var laserCrossSprite = itemSprites?.Get("square_laser_cross");
                var laserDirSprite = itemSprites?.Get("square_laser_h");
                var laserFallback = itemSprites?.Get("square_zuanshi");
                for (int li = 0; li < frame.Lasers.Length; li++)
                {
                    var ls = frame.Lasers[li];
                    float popY = 0f, lScale = 1f, lAlpha = 1f;
                    Vector2 lSquash = Vector2.one;
                    if (isPhaseAnim)
                    {
                        int order = li < phaseLaserOrder.Length ? phaseLaserOrder[li] : li;
                        RotationPhaseBubbleGraphic.EvaluateBrickPop(order, progress, out popY, out lScale, out lSquash, out lAlpha);
                    }
                    if (lScale <= 0f || lAlpha <= .005f) continue;
                    var pos = Position(ls.x * turnCos - ls.y * turnSin, ls.x * turnSin + ls.y * turnCos + popY);
                    bool isCross = ls.kind == "cross";
                    pool.DrawHalo(pos, cellSize * (1.56f * lScale), isCross ? new Color(.58f, .54f, 1f, .46f * lAlpha) : new Color(.18f, .88f, 1f, .46f * lAlpha));
                    var brickSprite = isCross ? laserCrossSprite : laserDirSprite;
                    float brickAngle = ls.kind == "v" ? turnAngle + 90f : turnAngle;
                    var tint = new Color(1f, 1f, 1f, lAlpha);
                    if (brickSprite != null)
                        pool.Draw(pos, cellSize * lScale, brickSprite, tint, brickAngle, lSquash);
                    else if (laserFallback != null)
                        pool.Draw(pos, cellSize * (.78f * lScale), laserFallback, tint, turnAngle, lSquash);
                    else
                        pool.Draw(pos, cellSize * (.78f * lScale), null, new Color(.25f, .92f, 1f, .92f * lAlpha), turnAngle, lSquash);
                    if (ls.ice > 0) DrawIceShell(pos, cellSize * lScale, ls.ice, turnAngle, lAlpha, lSquash);
                }
            }
            if (!fixedDemo && frame.Mines != null && frame.Mines.Length > 0)
            {
                var mineIcon = itemSprites?.Get("square_baozha");
                for (int mi = 0; mi < frame.Mines.Length; mi++)
                {
                    var m = frame.Mines[mi];
                    float popY = 0f, mScale = 1f, mAlpha = 1f;
                    Vector2 mSquash = Vector2.one;
                    if (isPhaseAnim)
                    {
                        int order = mi < phaseMineOrder.Length ? phaseMineOrder[mi] : mi;
                        RotationPhaseBubbleGraphic.EvaluateBrickPop(order, progress, out popY, out mScale, out mSquash, out mAlpha);
                    }
                    if (mScale <= 0f || mAlpha <= .005f) continue;
                    var pos = Position(m.x, m.y + popY);
                    pool.DrawHalo(pos, cellSize * (1.56f * mScale), new Color(1f, .34f, .24f, .48f * mAlpha));
                    if (mineIcon != null) pool.Draw(pos, cellSize * (.78f * mScale), mineIcon, new Color(1f, 1f, 1f, mAlpha), 0f, mSquash);
                    else pool.Draw(pos, cellSize * (.58f * mScale), null, new Color(1f, .34f, .24f, .94f * mAlpha), 0f, mSquash);
                }
            }
            if (isPhaseAnim)
            {
                float ringT = Mathf.Clamp01(progress / .85f);
                if (ringT < 1f)
                {
                    float ringSpan = Mathf.Lerp(1.8f, 14.5f, Mathf.SmoothStep(0f, 1f, ringT)) * size;
                    pool.DrawHalo(Position(0, 0), Vector2.one * ringSpan, new Color(.52f, .94f, 1f, .42f * (1f - ringT)));
                }
            }
            if (clearing && frame.FiredLasers != null && frame.FiredLasers.Length > 0)
            {
                float beamIn = Mathf.Clamp01(progress / .14f);
                float beamOut = 1f - Mathf.Clamp01((progress - .34f) / .66f);
                float beamAlpha = beamIn * beamOut;
                float beamThick = Mathf.Lerp(.42f, 1.35f, beamIn) * Mathf.Lerp(.70f, 1f, beamOut);
                float firedBrickScale = Mathf.Max(0f, fixedDemo ? 1f - progress : RotationClearFeedback.BlockScale(clearElapsed));
                var laserCrossSprite = itemSprites?.Get("square_laser_cross");
                var laserDirSprite = itemSprites?.Get("square_laser_h");
                foreach (var fl in frame.FiredLasers)
                {
                    var lpos = Position(fl.x, fl.y);
                    if (beamAlpha > .01f)
                    {
                        float span = 14.4f * size;
                        var beamSprite = itemSprites?.Get("fx_laser_beam");
                        pool.DrawHalo(lpos, cellSize * (2.8f * beamThick), new Color(.58f, .98f, 1f, .82f * beamAlpha));
                        if (fl.kind == "h" || fl.kind == "cross")
                        {
                            var rowCenter = Position(0, fl.y);
                            if (beamSprite != null)
                            {
                                var img = pool.Draw(rowCenter, new Vector2(span, cellSize.y * 1.85f * beamThick), beamSprite, new Color(1f, 1f, 1f, beamAlpha));
                                img.preserveAspect = false;
                            }
                            else
                            {
                                pool.Draw(rowCenter, new Vector2(span, cellSize.y * 1.18f * beamThick), null, new Color(.18f, .88f, 1f, .52f * beamAlpha));
                                pool.Draw(rowCenter, new Vector2(span, cellSize.y * .42f * beamThick), null, new Color(1f, 1f, 1f, .95f * beamAlpha));
                            }
                        }
                        if (fl.kind == "v" || fl.kind == "cross")
                        {
                            var colCenter = Position(fl.x, 0);
                            if (beamSprite != null)
                            {
                                var img = pool.Draw(colCenter, new Vector2(span, cellSize.x * 1.85f * beamThick), beamSprite, new Color(1f, 1f, 1f, beamAlpha), 90f);
                                img.preserveAspect = false;
                            }
                            else
                            {
                                pool.Draw(colCenter, new Vector2(cellSize.x * 1.18f * beamThick, span), null, new Color(.18f, .88f, 1f, .52f * beamAlpha));
                                pool.Draw(colCenter, new Vector2(cellSize.x * .42f * beamThick, span), null, new Color(1f, 1f, 1f, .95f * beamAlpha));
                            }
                        }
                    }
                    if (firedBrickScale > .01f)
                    {
                        bool isCross = fl.kind == "cross";
                        var brickSprite = isCross ? laserCrossSprite : laserDirSprite;
                        float brickAngle = fl.kind == "v" ? 90f : 0f;
                        if (brickSprite != null)
                            pool.Draw(lpos, cellSize * (firedBrickScale * Mathf.Lerp(1f, 1.16f, beamAlpha)), brickSprite, Color.white, brickAngle);
                    }
                }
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
            if (axisLockGraphic.IsAnimating || axisLockBadge.gameObject.activeSelf)
            {
                axisLockGraphic.rectTransform.SetAsLastSibling();
                axisLockBadge.rectTransform.SetAsLastSibling();
            }
            if (isPhaseAnim)
            {
                phaseBubble.Render(phaseBubbleItems, origin, size, progress);
                phaseBubble.rectTransform.SetAsLastSibling();
            }
            else
            {
                phaseBubble.Clear();
            }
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
        private void BuildPhaseBubbles(RotationBoardFrame frame, IReadOnlyList<RotationBoardCell> displayed)
        {
            phaseBubbleItems.Clear();
            phaseCellOrder.Clear();
            phaseSortScratch.Clear();
            if (frame.Lasers != null && phaseLaserOrder.Length < frame.Lasers.Length)
                phaseLaserOrder = new int[frame.Lasers.Length];
            if (frame.Mines != null && phaseMineOrder.Length < frame.Mines.Length)
                phaseMineOrder = new int[frame.Mines.Length];

            for (int i = 0; i < displayed.Count; i++)
            {
                var c = displayed[i];
                if (frame.Before != null && frame.Before.Contains(c.id)) continue;
                float hue = c.IsCrate ? 1f : c.ice > 0 ? 0f : 1f;
                float seed = ((c.id * 37 + 17) & 255) / 255f;
                phaseSortScratch.Add((0, c.id, c.x, c.y, hue, seed));
            }
            if (frame.Lasers != null)
            {
                for (int i = 0; i < frame.Lasers.Length; i++)
                {
                    var ls = frame.Lasers[i];
                    float hue = ls.kind == "cross" ? 2f : 0f;
                    float seed = (((i + 5) * 73) & 255) / 255f;
                    phaseSortScratch.Add((1, i, ls.x, ls.y, hue, seed));
                }
            }
            if (frame.Mines != null)
            {
                for (int i = 0; i < frame.Mines.Length; i++)
                {
                    var m = frame.Mines[i];
                    float seed = (((i + 13) * 53) & 255) / 255f;
                    phaseSortScratch.Add((2, i, m.x, m.y, 3f, seed));
                }
            }

            phaseSortScratch.Sort((a, b) =>
            {
                float da = a.x * a.x + a.y * a.y, db = b.x * b.x + b.y * b.y;
                int cmp = da.CompareTo(db);
                if (cmp != 0) return cmp;
                cmp = b.y.CompareTo(a.y);
                return cmp != 0 ? cmp : a.x.CompareTo(b.x);
            });

            for (int i = 0; i < phaseSortScratch.Count; i++)
            {
                var entry = phaseSortScratch[i];
                if (entry.kind == 0) phaseCellOrder[entry.key] = i;
                else if (entry.kind == 1) phaseLaserOrder[entry.key] = i;
                else phaseMineOrder[entry.key] = i;
                if (phaseBubbleItems.Count < RotationPhaseBubbleGraphic.MaxBubbles)
                {
                    phaseBubbleItems.Add(new RotationPhaseBubbleItem
                    {
                        X = entry.x, Y = entry.y, HueKind = entry.hue, Seed = entry.seed
                    });
                }
            }

            if (phaseBubbleItems.Count == 0 && frame.Target != null && frame.Target.Length > 0)
            {
                int samples = Mathf.Min(6, frame.Target.Length);
                for (int i = 0; i < samples; i++)
                {
                    var tc = frame.Target[i * frame.Target.Length / samples];
                    phaseBubbleItems.Add(new RotationPhaseBubbleItem
                    {
                        X = tc.x, Y = tc.y, HueKind = 0f, Seed = ((i * 61 + 29) & 255) / 255f
                    });
                }
            }
        }
        private void DrawIceShell(Vector2 position, Vector2 size, int ice, float angle, float alpha = 1f, Vector2? localScale = null)
        {
            var shell = itemSprites?.Get(ice >= 2 ? "fx_ice_shell_2" : "fx_ice_shell_1");
            if (shell != null)
            {
                pool.Draw(position, size * 1.04f, shell, new Color(1f, 1f, 1f, alpha), angle, localScale);
                return;
            }
            if (ice >= 2)
            {
                pool.Draw(position, size * 1.03f, null, new Color(.22f, .70f, 1f, .64f * alpha), angle, localScale);
                pool.Draw(position, size * .76f, null, new Color(.82f, .98f, 1f, .50f * alpha), angle, localScale);
            }
            else
            {
                pool.Draw(position, size * 1.01f, null, new Color(.56f, .94f, 1f, .44f * alpha), angle, localScale);
            }
        }
        private void UpdateAxisLockOverlay(RotationBoardFrame frame, Vector2 centerPos, float tilePx, bool shaftLocked, bool hollow, bool fixedDemo)
        {
            if (fixedDemo)
            {
                axisLockGraphic.Clear();
                axisLockBadge.gameObject.SetActive(false);
                return;
            }
            int remaining = shaftLocked ? frame.LockedTorqueDrops : 0;
            int total = shaftLocked ? frame.LockedTorqueDropsTotal : 0;
            bool sameLevel = lockTrackLevel != null && lockTrackLevel == frame.LevelId;
            bool triggerUnlock = false;
            bool triggerStepBreak = false;
            int brokenSeg = -1;

            if (sameLevel)
            {
                if (lockTrackLocked && !shaftLocked)
                {
                    triggerUnlock = true;
                    RotationAudioService.Play(RotationSound.Collect, 0.72f, 1.18f);
                }
                else if (shaftLocked && lockTrackLocked && total > 0 && remaining > 0 && remaining < lockTrackRemaining)
                {
                    triggerStepBreak = true;
                    brokenSeg = remaining;
                    RotationAudioService.Play(RotationSound.Click, 0.48f, 1.12f);
                }
            }
            else
            {
                axisLockGraphic.Clear();
            }

            lockTrackLevel = frame.LevelId;
            lockTrackLocked = shaftLocked;
            lockTrackRemaining = remaining;
            lockTrackTotal = total;

            axisLockGraphic.SyncState(centerPos, tilePx, shaftLocked, hollow, total, remaining, triggerStepBreak, brokenSeg, triggerUnlock);
            ApplyAxisLockVisual();
        }

        private void ApplyAxisLockVisual()
        {
            var lockSprite = settings.AxisLockSprite;
            if (lockSprite == null)
            {
                if (axisLockBadge.gameObject.activeSelf) axisLockBadge.gameObject.SetActive(false);
                return;
            }
            axisLockGraphic.EvaluateLockImageTransform(out Vector2 pos, out float sz, out float angleDeg, out float alpha);
            if (alpha <= 0.01f || sz <= 1f)
            {
                if (axisLockBadge.gameObject.activeSelf) axisLockBadge.gameObject.SetActive(false);
                return;
            }
            if (!axisLockBadge.gameObject.activeSelf) axisLockBadge.gameObject.SetActive(true);
            axisLockBadge.sprite = lockSprite;
            axisLockBadge.color = new Color(1f, 1f, 1f, alpha);
            var rt = axisLockBadge.rectTransform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(sz, sz);
            rt.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
            rt.localScale = Vector3.one;
        }

        public void Dispose()
        {
            axisFeedback.Reset(); axisPivotImage = axisInnerImage = axisGlowImage = null;
            if (ownsPool) pool.Dispose(); else pool.Clear();
            UnityEngine.Object.Destroy(axisLockBadge.gameObject);
            UnityEngine.Object.Destroy(axisLockGraphic.gameObject);
            UnityEngine.Object.Destroy(phaseBubble.gameObject);
            UnityEngine.Object.Destroy(deadlockGlow.gameObject);
            UnityEngine.Object.Destroy(fallGraphic.gameObject);
        }
    }
}
