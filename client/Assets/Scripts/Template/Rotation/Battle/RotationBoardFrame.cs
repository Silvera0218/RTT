using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;

namespace Rotation.Battle
{
    /// <summary>Frozen replay snapshot, or a presenter-owned live frame refreshed into reusable piece buffers.</summary>
    public sealed class RotationBoardFrame
    {
        internal RotationCell[] Target;
        internal string LevelId;
        internal RotationColorTarget[] ColorTargets;
        internal RotationBoardCell[] Active, Ghost;
        internal IReadOnlyList<RotationBoardCell> Displayed;
        internal readonly Dictionary<int, RotationBoardCell> After;
        internal readonly HashSet<int> Before;
        internal readonly RotationBattleEvent Animation;
        internal readonly RotationSpreadTimeline Spread;
        internal float HalfWidth, HalfHeight;
        internal int SpawnHeight, PieceSerial;
        private readonly RotationBoardCell[] activeBuffer, ghostBuffer;
        internal RotationBoardFrame()
        {
            activeBuffer = CreatePieceBuffer(); ghostBuffer = CreatePieceBuffer();
        }
        private static RotationBoardCell[] CreatePieceBuffer()
        {
            var buffer = new RotationBoardCell[4];
            for (int i = 0; i < buffer.Length; i++) buffer[i] = new RotationBoardCell();
            return buffer;
        }
        // Borrowed only until the next synchronous render. Replays use the public snapshot constructor.
        internal void Refresh(RotationBattleSimulation model)
        {
            LevelId = model.IsTutorial ? null : model.PresentationState.levelId;
            SpawnHeight = model.SpawnHeight;
            PieceSerial = model.PieceSerial;
            Target = model.PresentationTarget;
            ColorTargets = model.PresentationColorTargets;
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
            Animation = animation; Target = animation?.Target ?? model.Target;
            ColorTargets = animation?.ColorTargets ?? model.ColorTargets;
            Active = animation == null && showActive ? model.ActiveCells() : Array.Empty<RotationBoardCell>();
            Ghost = animation == null && showActive ? model.Ghost() : Array.Empty<RotationBoardCell>();
            Displayed = animation?.Before ?? model.Snapshot.board.ToArray();
            Before = animation == null ? null : new HashSet<int>(animation.Before.Select(c => c.id));
            After = animation?.After.ToDictionary(c => c.id);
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
