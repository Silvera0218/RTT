using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;

namespace Rotation.Battle
{
    /// <summary>Frozen replay snapshot, or a presenter-owned live frame refreshed into reusable piece buffers.</summary>
    public sealed class RotationBoardFrame
    {
        internal RotationPlacementHint PlacementHint;
        internal RotationCell[] Target;
        internal RotationCell[] ClearedTargets = Array.Empty<RotationCell>();
        internal RotationMineCell[] Mines = Array.Empty<RotationMineCell>();
        internal RotationLaserCell[] Lasers = Array.Empty<RotationLaserCell>();
        internal RotationLaserCell[] FiredLasers = Array.Empty<RotationLaserCell>();
        internal int LockedTorqueDrops;
        internal int LockedTorqueDropsTotal;
        internal bool IsTorqueLocked;
        internal bool IsCwOnly;
        internal bool IsCcwOnly;
        internal bool ActiveIsDot;
        internal RotationCell[] Axis;
        internal RotationCell[] Enclosed = Array.Empty<RotationCell>();
        internal string LevelId;
        internal string PhaseId;
        internal RotationBoardCell[] Active, Ghost;
        internal IReadOnlyList<RotationBoardCell> Displayed;
        internal readonly Dictionary<int, RotationBoardCell> After;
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
            PhaseId = model.IsTutorial ? null : model.PresentationState.phaseId;
            SpawnHeight = model.SpawnHeight;
            PieceSerial = model.PieceSerial;
            Axis = model.PresentationAxis;
            Target = model.PresentationTarget;
            ClearedTargets = model.ClearedTargets;
            Mines = model.ActiveMines;
            Lasers = model.ActiveLasers;
            FiredLasers = Array.Empty<RotationLaserCell>();
            LockedTorqueDrops = model.LockedTorqueDropsRemaining;
            LockedTorqueDropsTotal = model.LockedTorqueDropsTotal;
            IsTorqueLocked = model.IsBoardTorqueLocked;
            IsCwOnly = model.IsBoardCwOnly;
            IsCcwOnly = model.IsBoardCcwOnly;
            ActiveIsDot = model.PresentationState.current?.IsDot == true;
            Enclosed = model.PresentationState.status == RotationRunStatus.Lost ? model.EnclosedDeadlockCells : Array.Empty<RotationCell>();
            int count = model.PresentationState.current?.shape.Length ?? 0;
            if (count > 0 && activeBuffer.Length != count)
            { activeBuffer = CreatePieceBuffer(count); ghostBuffer = CreatePieceBuffer(count); }
            Active = model.FillPieceCells(activeBuffer) > 0 ? activeBuffer : Array.Empty<RotationBoardCell>();
            PlacementHint = model.GetPlacementHint();
            Ghost = !PlacementHint.Valid && model.FillPieceCells(ghostBuffer, true) > 0 ? ghostBuffer : Array.Empty<RotationBoardCell>();
            Displayed = model.PresentationState.board;
            UpdateBounds();
        }
        public RotationBoardFrame(RotationBattleSimulation model, RotationBattleEvent animation = null, bool showActive = true)
        {
            LevelId = model.IsTutorial ? null : model.PresentationState.levelId;
            PhaseId = animation != null ? animation.PhaseId : (model.IsTutorial ? null : model.PresentationState.phaseId);
            SpawnHeight = model.SpawnHeight;
            PieceSerial = model.PieceSerial;
            Animation = animation; Axis = animation?.Axis ?? model.PresentationAxis;
            Target = animation?.Target ?? model.Target;
            ClearedTargets = animation?.ClearedTargets ?? model.ClearedTargets;
            Mines = animation?.Mines ?? model.ActiveMines;
            Lasers = animation?.Lasers ?? model.ActiveLasers;
            FiredLasers = animation?.FiredLasers ?? Array.Empty<RotationLaserCell>();
            LockedTorqueDrops = animation?.LockedTorqueDrops ?? model.LockedTorqueDropsRemaining;
            LockedTorqueDropsTotal = animation?.LockedTorqueDropsTotal ?? model.LockedTorqueDropsTotal;
            IsTorqueLocked = animation != null ? animation.IsTorqueLocked : model.IsBoardTorqueLocked;
            IsCwOnly = animation?.IsCwOnly ?? model.IsBoardCwOnly;
            IsCcwOnly = animation != null ? animation.IsCcwOnly : model.IsBoardCcwOnly;
            ActiveIsDot = animation == null && showActive && model.PresentationState.current?.IsDot == true;
            Enclosed = animation != null ? animation.EnclosedCells
                : (model.PresentationState.status == RotationRunStatus.Lost ? model.EnclosedDeadlockCells : Array.Empty<RotationCell>());
            Active = animation == null && showActive ? model.ActiveCells() : Array.Empty<RotationBoardCell>();
            PlacementHint = animation == null && showActive ? model.GetPlacementHint() : default;
            Ghost = animation == null && showActive && !PlacementHint.Valid ? model.Ghost() : Array.Empty<RotationBoardCell>();
            Displayed = animation?.Before ?? model.Snapshot.board.ToArray();
            Before = animation == null ? null : new HashSet<int>(animation.Before.Select(c => c.id));
            After = animation?.After.ToDictionary(c => c.id);
            if (animation?.Kind == RotationBattleEventKind.Spread) Spread = new RotationSpreadTimeline(animation);
            if (animation?.Kind == RotationBattleEventKind.Compact || animation?.Kind == RotationBattleEventKind.Effect
                || animation?.Kind == RotationBattleEventKind.Spread || animation?.Kind == RotationBattleEventKind.Phase)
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
