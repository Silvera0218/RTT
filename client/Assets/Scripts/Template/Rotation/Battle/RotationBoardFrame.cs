using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;

namespace Rotation.Battle
{
    /// <summary>Reusable grouping for one rendered cell list. Prepare again before each render,
    /// including live movement, replay changes and demo seeks; group IDs are local to that list.</summary>
    internal sealed class RotationRenderGroups
    {
        private struct Group
        {
            public RotationBoardCell First;
            public float X, Y;
            public int Count;
        }
        private readonly Dictionary<int, Group> groups = new Dictionary<int, Group>();
        internal void Reserve(int cells) => groups.EnsureCapacity((cells + 3) / 4);
        internal void Prepare(IReadOnlyList<RotationBoardCell> cells)
        {
            groups.Clear();
            for (int i = 0; i < cells.Count; i++)
            {
                var cell = cells[i];
                if (cell.giantGroup == 0) continue;
                if (!groups.TryGetValue(cell.giantGroup, out var group)) group.First = cell;
                group.X += cell.x; group.Y += cell.y; group.Count++;
                groups[cell.giantGroup] = group;
            }
        }
        internal bool Unit(RotationBoardCell cell, out float x, out float y, out float factor)
        {
            if (cell.giantGroup == 0) { x = cell.x; y = cell.y; factor = 1; return true; }
            var group = groups[cell.giantGroup];
            x = group.X / group.Count; y = group.Y / group.Count; factor = 2;
            return ReferenceEquals(group.First, cell);
        }
    }

    internal readonly struct RotationGiantSplit
    {
        public readonly float CenterX, CenterY;
        public readonly string Color;
        public RotationGiantSplit(float centerX, float centerY, string color)
        { CenterX = centerX; CenterY = centerY; Color = color; }
    }

    /// <summary>Frozen replay snapshot, or a presenter-owned live frame refreshed into reusable piece buffers.</summary>
    public sealed class RotationBoardFrame
    {
        internal RotationCell[] Target;
        internal RotationCell[] Axis;
        internal string LevelId;
        internal RotationBoardCell[] Active, Ghost;
        internal IReadOnlyList<RotationBoardCell> Displayed;
        internal readonly Dictionary<int, RotationBoardCell> After;
        internal readonly Dictionary<int, RotationGiantSplit> SplitGiants;
        internal readonly HashSet<int> Before;
        internal readonly RotationBattleEvent Animation;
        internal readonly RotationSpreadTimeline Spread;
        internal float HalfWidth, HalfHeight;
        internal int SpawnHeight, PieceSerial;
        private RotationBoardCell[] activeBuffer, ghostBuffer;
        internal RotationBoardFrame()
        {
            activeBuffer = CreatePieceBuffer(4); ghostBuffer = CreatePieceBuffer(4);
        }
        private static RotationBoardCell[] CreatePieceBuffer(int count)
        {
            var buffer = new RotationBoardCell[count];
            for (int i = 0; i < buffer.Length; i++) buffer[i] = new RotationBoardCell();
            return buffer;
        }
        // Borrowed only until the next synchronous render. Replays use the public snapshot constructor.
        internal void Refresh(RotationBattleSimulation model)
        {
            LevelId = model.IsTutorial ? null : model.PresentationState.levelId;
            SpawnHeight = model.SpawnHeight;
            PieceSerial = model.PieceSerial;
            Axis = model.PresentationAxis;
            Target = model.PresentationTarget;
            int count = model.PresentationState.current?.shape.Length ?? 0;
            if (count > 0 && activeBuffer.Length != count)
            { activeBuffer = CreatePieceBuffer(count); ghostBuffer = CreatePieceBuffer(count); }
            Active = model.FillPieceCells(activeBuffer) > 0 ? activeBuffer : Array.Empty<RotationBoardCell>();
            Ghost = model.FillPieceCells(ghostBuffer, true) > 0 ? ghostBuffer : Array.Empty<RotationBoardCell>();
            Displayed = model.PresentationState.board;
            UpdateBounds();
        }
        public RotationBoardFrame(RotationBattleSimulation model, RotationBattleEvent animation = null, bool showActive = true)
        {
            LevelId = model.IsTutorial ? null : model.PresentationState.levelId;
            SpawnHeight = model.SpawnHeight;
            PieceSerial = model.PieceSerial;
            Animation = animation; Axis = animation?.Axis ?? model.PresentationAxis;
            Target = animation?.Target ?? model.Target;
            Active = animation == null && showActive ? model.ActiveCells() : Array.Empty<RotationBoardCell>();
            Ghost = animation == null && showActive ? model.Ghost() : Array.Empty<RotationBoardCell>();
            Displayed = animation?.Before ?? model.Snapshot.board.ToArray();
            Before = animation == null ? null : new HashSet<int>(animation.Before.Select(c => c.id));
            After = animation?.After.ToDictionary(c => c.id);
            if (animation?.Kind == RotationBattleEventKind.Clear)
            {
                foreach (var group in animation.Before.Where(c => c.giantGroup > 0).GroupBy(c => c.giantGroup))
                {
                    if (!group.Any(c => After.TryGetValue(c.id, out var next) && next.giantGroup == 0)) continue;
                    if (SplitGiants == null) SplitGiants = new Dictionary<int, RotationGiantSplit>();
                    float x = 0, y = 0; int count = 0; string color = null;
                    foreach (var cell in group) { x += cell.x; y += cell.y; count++; color = cell.color; }
                    SplitGiants[group.Key] = new RotationGiantSplit(x / count, y / count, color);
                }
            }
            if (animation?.Kind == RotationBattleEventKind.Spread) Spread = new RotationSpreadTimeline(animation);
            if (animation?.Kind == RotationBattleEventKind.Compact || animation?.Kind == RotationBattleEventKind.Effect
                || animation?.Kind == RotationBattleEventKind.Spread)
                Displayed = Displayed.Concat(animation.After.Where(c => !Before.Contains(c.id))).ToArray();
            UpdateBounds();
        }
        // Live framing uses only the outline and settled cells, including both animation endpoints.
        private void UpdateBounds()
        {
            HalfWidth = HalfHeight = 3;
            void Include(int x, int y)
            {
                HalfWidth = Math.Max(HalfWidth, Math.Abs(x));
                HalfHeight = Math.Max(HalfHeight, Math.Abs(y));
            }
            foreach (var c in Target) Include(c.x, c.y);
            foreach (var c in Axis) Include(c.x, c.y);
            for (int i = 0; i < Displayed.Count; i++)
            {
                var c = Displayed[i];
                Include(c.x, c.y);
            }
            if (Animation != null) foreach (var c in Animation.After) Include(c.x, c.y);
        }
        // Called only while compiling a demo clip; its cached range must contain the whole rotation.
        internal float CalculateDemoRadius()
        {
            float squared = Math.Max(HalfWidth * HalfWidth, HalfHeight * HalfHeight);
            for (int i = 0; i < Displayed.Count; i++)
            {
                var c = Displayed[i];
                squared = Math.Max(squared, c.x * c.x + c.y * c.y);
            }
            if (Animation != null) foreach (var c in Animation.After)
                squared = Math.Max(squared, c.x * c.x + c.y * c.y);
            float radius = (float)Math.Sqrt(squared);
            foreach (var c in Active) radius = Math.Max(radius, Math.Abs(c.x));
            foreach (var c in Ghost) radius = Math.Max(radius, Math.Abs(c.x));
            return radius;
        }
    }

}
