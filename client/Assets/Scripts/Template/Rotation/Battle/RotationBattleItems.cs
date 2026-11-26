using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;

namespace Rotation.Battle
{
    public sealed partial class RotationBattleSimulation
    {
        private readonly RotationItemCatalog catalog;
        public RotationItemCatalog Items => catalog;
        // levelIndex is zero-based; formal level 1 has no items, but help may demonstrate their effects.
        public bool ItemsEnabled => !IsTutorial && (itemDemonstration || state.levelIndex >= 1);
        public RotationInventoryEntry[] Inventory => ItemsEnabled
            ? state.inventory.Where(i => catalog.IsVisible(i.id)).Select(i => i.Clone()).ToArray()
            : Array.Empty<RotationInventoryEntry>();
        public int ItemCount(string id)
        {
            if (!ItemsEnabled) return 0;
            int count = 0;
            foreach (var entry in state.inventory)
                if (entry.id == id) count = checked(count + entry.count);
            return count;
        }
        internal void RestoreItemOperation(RotationRunState previous)
        {
            RescueHintSlot = -1;
            enclosedDeadlockCells = Array.Empty<RotationCell>();
            state = previous;
            InvalidateTargets();
            InvalidatePlacementHint();
            events.Clear(); settlement = Settlement.None; pendingPhase = -1;
            CancelDeadlockCheck(); deadlockDirty = true;
        }

        private void InitializeItems()
        {
            if (state.inventory == null) state.inventory = new List<RotationInventoryEntry>();
            if (!ItemsEnabled || state.itemsInitialized) return;
            state.itemRandomState = state.randomState ^ 0x9e3779b9u;
            state.itemsInitialized = true;
        }
        private double ItemRandom()
        { state.itemRandomState = unchecked(state.itemRandomState * 1664525u + 1013904223u); return state.itemRandomState / 4294967296.0; }
        public bool GrantItem(string id, int count = 1)
        {
            if (!ItemsEnabled || !catalog.IsVisible(id) || count <= 0) return false;
            var entry = state.inventory.FirstOrDefault(i => i.id == id);
            if (entry == null) state.inventory.Add(new RotationInventoryEntry { id = id, count = count });
            else entry.count = checked(entry.count + count);
            InvalidateDeadlock();
            return true;
        }
        private string DominantColor() => DominantColor(state.board);
        private static string DominantColor(IReadOnlyList<RotationBoardCell> board)
        {
            string best = null;
            int maximum = 0;
            foreach (var color in RotationShapes.Types)
            {
                int count = 0;
                for (int i = 0; i < board.Count; i++) if (!board[i].IsFrozen && board[i].color == color) count++;
                if (count > maximum || count > 0 && count == maximum && string.CompareOrdinal(color, best) < 0)
                { best = color; maximum = count; }
            }
            return best;
        }
        private RotationPhaseConfig trimPhase;
        private readonly HashSet<RotationCell> trimContour = new HashSet<RotationCell>();
        private HashSet<RotationCell> TrimContour(RotationRunState candidate)
        {
            // Search candidates can advance phases independently of the live state.
            var level = candidate.tutorialStep != RotationTutorialStep.None ? TutorialLevel : levels.levels[candidate.levelIndex];
            var phase = level.phases[candidate.phaseIndex];
            if (!ReferenceEquals(trimPhase, phase))
            {
                trimContour.Clear();
                foreach (var cell in phase.cells) trimContour.Add(cell);
                trimPhase = phase;
            }
            return trimContour;
        }
        private bool HasTrimCandidate(RotationRunState candidate)
        {
            var board = candidate.board;
            if (board == null) return false;
            var inside = TrimContour(candidate);
            for (int i = 0; i < board.Count; i++)
            {
                var cell = board[i];
                if (!cell.IsCement && !inside.Contains(cell.Position)) return true;
            }
            if (candidate.activeLasers != null)
                for (int i = 0; i < candidate.activeLasers.Count; i++)
                {
                    var laser = candidate.activeLasers[i];
                    if (laser.ice > 0 && !inside.Contains(laser.Position)) return true;
                }
            return false;
        }
        private bool CanTrim() => HasTrimCandidate(state);
        private int QuickItemIndex(string id)
        {
            for (int i = 0; i < 3; i++)
            {
                if (catalog.AtSlot(i)?.Id == id) return i;
            }
            return -1;
        }
        private bool CanSpread()
        {
            PrepareCollision();
            // Match SpreadRing's perimeter, independently of target completion/occupancy.
            // Stop at the first free cell without allocating or sorting the full ring.
            if (state.board.Count == 0)
            {
                foreach (var cell in PresentationAxis)
                    if (CanSpreadFrom(cell)) return true;
            }
            else foreach (var cell in state.board)
                if (CanSpreadFrom(cell.Position)) return true;
            return false;
        }
        private bool CanSpreadFrom(RotationCell basis)
        {
            foreach (var direction in RotationBattleGeometry.SpreadDirections)
            {
                var point = new RotationCell(basis.x + direction.x, basis.y + direction.y);
                if (rules.InBounds(point.x, point.y) && !collision.Contains(point)) return true;
            }
            return false;
        }
        public bool CanUseItem(string id) => catalog.IsVisible(id) && ItemCount(id) > 0 && CanApplyItem(id);
        public bool CanUseItemAt(int index) => CanUseItem(catalog.AtSlot(index)?.Id);
        public bool CanApplyItem(string id)
        {
            if (!ItemsEnabled) return false;
            var item = catalog.Get(id);
            if (state.status != RotationRunStatus.Playing || state.current == null || item == null) return false;
            if (item.Effect == RotationItemEffect.Diamond) return false;
            if (!catalog.IsVisible(id) || (!itemDemonstration && !IsQuickItemUnlocked(item))) return false;
            if (item.Special) return !state.current.IsDot && !state.current.IsCement && !state.current.IsWater && item.Id != state.current.effectId && DropsRemaining >= 1 + item.Cost;
            switch (item.Effect)
            {
                case RotationItemEffect.Trim: return CanTrim();
                case RotationItemEffect.Column: return !state.current.IsDot && !state.current.IsCement && !state.current.IsWater && state.current.effectId != item.Id;
                case RotationItemEffect.Bomb: return DominantColor() != null;
                case RotationItemEffect.Dye: return !state.current.IsCement && !state.current.IsWater && DominantColor() is string color && color != state.current.color;
                case RotationItemEffect.Supply: return (long)CurrentLevel.Drops + state.extraDrops + SupplyAmount <= int.MaxValue;
                case RotationItemEffect.Swap: return catalog.HasUnlockedSpecial(state.levelIndex);
                case RotationItemEffect.Spread: return CanSpread();
                default: return false;
            }
        }
        private int SupplyAmount => checked(3 + RotationBattleRules.Round(CurrentLevel.Drops * .1));
        public bool TryUseItem(string id) => TryApplyItem(id, true);
        public bool TryUseItemAt(int index) => TryUseItem(catalog.AtSlot(index)?.Id);
        internal bool TryApplyItem(string id, bool consumeFree)
        {
            events.Clear();
            if (!CanApplyItem(id) || consumeFree && ItemCount(id) == 0) return false;
            var item = catalog.Get(id);
            state.chain = 0;
            switch (item.Effect)
            {
                case RotationItemEffect.Dye: state.current.color = DominantColor(); break;
                case RotationItemEffect.Supply: state.extraDrops = checked(state.extraDrops + SupplyAmount); break;
                case RotationItemEffect.Swap:
                    var pool = catalog.Unlocked(state.levelIndex).Where(i => i.Special).ToArray();
                    GrantItem(pool[(int)(ItemRandom() * pool.Length)].Id); break;
                case RotationItemEffect.Spread: Spread(); break;
                case RotationItemEffect.Bomb: Bomb(); break;
                case RotationItemEffect.Trim: TrimOutsideContour(); break;
                default: state.current.effectId = item.Id; break;
            }
            if (consumeFree)
            {
                var entry = state.inventory.First(i => i.id == id);
                if (--entry.count == 0) state.inventory.Remove(entry);
            }
            if (item.Effect == RotationItemEffect.Spread)
            {
                state.chain = 0;
                if (!CheckClear(RotationClearSource.Tool) && !Complete()) EnsureActiveSpace();
                Resolve();
            }
            else if (item.Effect == RotationItemEffect.Bomb || item.Effect == RotationItemEffect.Trim)
            {
                settlement = Settlement.Clear;
                Resolve();
            }
            InvalidatePlacementHint();
            CheckClosedDeadlock();
            return true;
        }
        private void TrimOutsideContour()
        {
            var inside = TrimContour(state);
            var before = state.board.Select(c => c.Clone()).ToArray();
            var removed = state.board.Where(c => !c.IsCement && !c.IsFrozen && !inside.Contains(c.Position)).ToArray();
            RemoveBoardCells(c => !c.IsCement && !c.IsFrozen && !inside.Contains(c.Position));
            for (int i = 0; i < state.board.Count; i++)
                if (state.board[i].IsFrozen && !inside.Contains(state.board[i].Position)) state.board[i].ice--;
            if (state.activeLasers != null)
            {
                bool thawedLaser = false;
                for (int i = 0; i < state.activeLasers.Count; i++)
                    if (state.activeLasers[i].ice > 0 && !inside.Contains(state.activeLasers[i].Position))
                    { state.activeLasers[i].ice--; thawedLaser = true; }
                if (thawedLaser) InvalidateLasers();
            }
            int points = ScoreTrimmedCells(removed.Length, out var breakdown);
            Emit(RotationBattleEventKind.Clear, before, removed, points: points, effect: RotationItemEffect.Trim,
                scoreBreakdown: breakdown, clearSource: RotationClearSource.Tool);
        }
        private int ScoreTrimmedCells(int removedCount, out RotationScoreBreakdown breakdown)
        {
            if (IsTutorial || removedCount <= 0)
            {
                breakdown = default;
                return 0;
            }
            EnsureTargets();
            var phaseCells = CurrentPhase.cells;
            var occupied = OccupiedBoard();
            var candidates = new List<(RotationCell cell, int priority, int radius)>();
            for (int i = 0; i < phaseCells.Length; i++)
            {
                if (completedTargets[i]) continue;
                var pos = phaseCells[i];
                // Credit already-occupied uncompleted targets first so active empty silhouette
                // slots stay playable until total progress genuinely reaches the phase goal.
                int priority = occupied.Contains(pos) ? 0 : 1;
                int radius = -(Math.Abs(pos.x) + Math.Abs(pos.y));
                candidates.Add((pos, priority, radius));
            }
            if (candidates.Count == 0)
            {
                breakdown = default;
                return 0;
            }
            candidates.Sort((a, b) =>
            {
                int cmp = a.priority.CompareTo(b.priority);
                return cmp != 0 ? cmp : a.radius.CompareTo(b.radius);
            });
            int awardCount = Math.Min(removedCount, candidates.Count);
            var credited = new RotationCell[awardCount];
            for (int i = 0; i < awardCount; i++) credited[i] = candidates[i].cell;
            return ScorePositions(credited, out breakdown);
        }
        private void Bomb()
        {
            string color = DominantColor();
            var before = state.board.Select(c => c.Clone()).ToArray();
            var removed = state.board.Where(c => !c.IsFrozen && c.color == color).ToArray();
            var removedPos = new HashSet<RotationCell>(removed.Select(c => c.Position));
            RemoveBoardCells(c => !c.IsFrozen && c.color == color);
            for (int i = 0; i < state.board.Count; i++)
            {
                var c = state.board[i];
                if (c.IsFrozen && (c.color == color || RotationBattleGeometry.Neighbours.Any(d => removedPos.Contains(new RotationCell(c.x + d.x, c.y + d.y)))))
                    c.ice--;
            }
            if (state.activeLasers != null && removedPos.Count > 0)
            {
                bool thawedLaser = false;
                for (int i = 0; i < state.activeLasers.Count; i++)
                {
                    var ls = state.activeLasers[i];
                    if (ls.ice > 0 && RotationBattleGeometry.Neighbours.Any(d => removedPos.Contains(new RotationCell(ls.x + d.x, ls.y + d.y))))
                    { ls.ice--; thawedLaser = true; }
                }
                if (thawedLaser) InvalidateLasers();
            }
            int points = Score(removed, out var breakdown);
            Emit(RotationBattleEventKind.Clear, before, removed, points: points, effect: RotationItemEffect.Bomb,
                scoreBreakdown: breakdown, clearSource: RotationClearSource.Tool);
        }
        private readonly struct SpreadCandidate
        {
            public readonly RotationCell Position;
            public readonly double Angle;
            public readonly int RadiusSquared;
            public readonly int Order;

            public SpreadCandidate(RotationCell position, double angle, int radiusSquared, int order)
            {
                Position = position; Angle = angle; RadiusSquared = radiusSquared; Order = order;
            }
        }

        private static int CompareSpreadCandidates(SpreadCandidate a, SpreadCandidate b)
        {
            int result = a.Angle.CompareTo(b.Angle);
            if (result != 0) return result;
            result = a.RadiusSquared.CompareTo(b.RadiusSquared);
            return result != 0 ? result : a.Order.CompareTo(b.Order);
        }

        private void AddSpreadCandidates(RotationCell basis, HashSet<RotationCell> occupied,
            List<SpreadCandidate> candidates, double start, int direction, ref int order)
        {
            foreach (var d in RotationBattleGeometry.SpreadDirections)
            {
                var p = new RotationCell(basis.x + d.x, basis.y + d.y);
                if (!rules.InBounds(p.x, p.y) || !occupied.Add(p)) continue;
                candidates.Add(new SpreadCandidate(p, RotationBattleGeometry.SpreadAngle(p, start, direction),
                    p.x * p.x + p.y * p.y, order++));
            }
        }

        private List<SpreadCandidate> SpreadRing()
        {
            var occupied = OccupiedBoard();
            var candidates = new List<SpreadCandidate>(Math.Min(BoardCapacity, Math.Max(8, state.board.Count * 2)));
            RotationBattleGeometry.SpreadOrientation(state.board, out double start, out int direction);
            int order = 0;
            if (state.board.Count == 0)
                foreach (var cell in PresentationAxis) AddSpreadCandidates(cell, occupied, candidates, start, direction, ref order);
            else foreach (var c in state.board) AddSpreadCandidates(c.Position, occupied, candidates, start, direction, ref order);
            candidates.Sort(CompareSpreadCandidates);
            return candidates;
        }
        private void Spread()
        {
            string dominant = DominantColor();
            string[] colors = { "I", "J", "L", "O", "S", "T", "Z" };
            var before = state.board.Select(c => c.Clone()).ToArray();
            RotationBattleGeometry.SpreadOrientation(before, out _, out int direction);
            var added = new List<RotationBoardCell>();
            foreach (var candidate in SpreadRing())
            {
                var p = candidate.Position;
                var cell = new RotationBoardCell { id = state.nextCellId++, x = p.x, y = p.y,
                    color = dominant != null && ItemRandom() < .6 ? dominant : colors[(int)(ItemRandom() * colors.Length)] };
                state.board.Add(cell); added.Add(cell);
            }
            Emit(RotationBattleEventKind.Spread, before, added, direction: direction, effect: RotationItemEffect.Spread);
            if (TriggerMines(added)) settlement = Settlement.Clear;
        }
        private void EnsureActiveSpace()
        {
            if (state.current == null || Valid(Cells(state.current))) return;
            state.current.x = 0; state.current.y = EntryHeight(state.current.shape);
            if (!Valid(Cells(state.current))) Fail("道具效果后的结构堵住了进料口");
        }

        private bool HasLandingRescue()
        {
            if (!ItemsEnabled) return false;
            // Developer-only landing powers must be allowed to finish their real effect first.
            bool LandingRescue(RotationItemDefinition item) => item != null && (item.Effect == RotationItemEffect.Pack
                || item.Effect == RotationItemEffect.Heavy || item.Effect == RotationItemEffect.Blast
                || item.Effect == RotationItemEffect.Mirror);
            var active = catalog.Get(state.current?.effectId);
            if (LandingRescue(active) && DropsRemaining >= 1 + active.Cost) return true;
            foreach (var entry in state.inventory)
                if (entry.count > 0 && LandingRescue(catalog.Get(entry.id)) && CanApplyItem(entry.id)) return true;
            return false;
        }

        private static readonly string[] RescueToolIds =
            { RotationItemCatalog.SameColorId, RotationItemCatalog.BombId, RotationItemCatalog.RefillId };
        private bool HasOwnedRescueTool()
        {
            foreach (var id in RescueToolIds)
                if (ItemCount(id) > 0) return true;
            return false;
        }
        private IEnumerable<DeadlockResult> CanRescueClosedBoard()
        {
            if (!ItemsEnabled) { yield return DeadlockResult.Closed; yield break; }
            // Only owned, usable geometry-changing tools count. Replay actual effects, including multiple owned tools.
            if (HasLandingRescue()) { yield return DeadlockResult.Open; yield break; }
            if (state.current == null || !HasOwnedRescueTool())
            { yield return DeadlockResult.Closed; yield break; }
            var pending = new Stack<RotationRunState>(); pending.Push(state);
            var seen = new HashSet<RotationRunState>(DeadlockStateComparer.Full) { state };
            while (pending.Count > 0)
            {
                var candidate = pending.Pop();
                for (int tool = 0; tool < RescueToolIds.Length; tool++)
                {
                    string id = RescueToolIds[tool];
                    bool owned = false;
                    foreach (var entry in candidate.inventory)
                        if (entry.id == id && entry.count > 0) { owned = true; break; }
                    if (!owned) continue;
                    if (id == RotationItemCatalog.BombId && DominantColor(candidate.board) == null) continue;
                    // Rotation can move cells outside the contour; test shovel eligibility per orientation below.
                    for (int turn = 0; turn < 4; turn++)
                    {
                        var probe = CreateDeadlockProbe(candidate);
                        probe.TurnDeadlockBoard(turn);
                        if (!probe.Valid(probe.state.board, true) || !probe.CanUseItem(id))
                        { yield return DeadlockResult.Pending; continue; }
                        if (turn != 0) { probe.state.current.x = 0; probe.state.current.y = probe.EntryHeight(probe.state.current.shape); }
                        bool used = probe.TryUseItem(id);
                        yield return DeadlockResult.Pending;
                        if (!used || probe.Status == RotationRunStatus.Lost) continue;
                        if (probe.Status != RotationRunStatus.Playing) { yield return DeadlockResult.Open; yield break; }
                        if (closedRescueCache != null && closedRescueCache.Contains(probe.state)) continue;
                        if (!seen.Add(probe.state)) continue;
                        if (seen.Count > 256) { seen.Clear(); seen.Add(probe.state); }
                        foreach (var result in probe.ClosedInEveryOrientation())
                        {
                            if (result == DeadlockResult.Open) { yield return result; yield break; }
                            if (result == DeadlockResult.Pending) yield return result;
                        }
                        pending.Push(probe.state);
                    }
                }
                yield return DeadlockResult.Pending;
            }
            yield return DeadlockResult.Closed;
        }

        // Returns whether the standard clear/compaction pipeline must run before spawning.
        private bool ApplyLandingEffect(RotationBoardCell[] cells, RotationItemDefinition item)
        {
            if (item == null) return false;
            var before = state.board.Select(c => c.Clone()).ToArray();
            var ids = new HashSet<int>(cells.Select(c => c.id));
            string color = cells[0].color; bool compact = false;
            switch (item.Effect)
            {
                case RotationItemEffect.Trim: // Already-equipped 10006 from before the shovel update.
                case RotationItemEffect.Column:
                    var columns = new HashSet<int>(cells.Select(c => c.x));
                    foreach (var c in state.board) if (!c.IsCement && !c.IsWater && !c.IsCrate && !c.IsFrozen && columns.Contains(c.x) && !c.mirror) c.color = color;
                    break;
                case RotationItemEffect.Pack:
                    RemoveBoardCells(c => ids.Contains(c.id)); RepackRadially(); compact = true; break;
                case RotationItemEffect.Mirror:
                    int left = cells.Count(c => c.x < 0), right = cells.Count(c => c.x > 0);
                    double average = cells.Average(c => (double)c.x);
                    if (left != right || Math.Abs(average) > .0001)
                    {
                        bool fromLeft = average < 0 || left > right;
                        foreach (var c in state.board.Where(c => !c.IsCement && !c.IsWater && !c.IsCrate && !c.IsFrozen && (fromLeft ? c.x < 0 : c.x > 0)).ToArray())
                        {
                            if (!rules.InBounds(-c.x, c.y) || PresentationAxis.Contains(new RotationCell(-c.x, c.y)) || HasActiveLaserAt(-c.x, c.y) || state.board.Any(other => other.x == -c.x && other.y == c.y)) continue;
                            state.board.Add(new RotationBoardCell { id = state.nextCellId++, x = -c.x, y = c.y, color = c.color, mirror = true });
                        }
                    }
                    break;
                case RotationItemEffect.Diamond:
                    foreach (var c in state.board) if (!c.IsCement && !c.IsFrozen && c.color == color && !c.mirror) c.diamondMultiplier = Math.Max(c.diamondMultiplier, item.Amount);
                    break;
                case RotationItemEffect.Blast:
                    var removed = state.board.Where(c => !c.IsCement && !c.IsFrozen && c.color == color && !c.mirror).ToArray();
                    RemoveBoardCells(c => !c.IsCement && !c.IsFrozen && c.color == color && !c.mirror);
                    for (int i = 0; i < state.board.Count; i++)
                        if (state.board[i].IsFrozen && state.board[i].color == color) state.board[i].ice--;
                    int points = Score(removed, out var breakdown);
                    Emit(RotationBattleEventKind.Clear, before, removed, points: points, effect: item.Effect, scoreBreakdown: breakdown, clearSource: RotationClearSource.Blast); compact = true; break;
            }
            // Landing powers are single-use; persistent diamond/mirror marks live on cells.
            foreach (var c in state.board) if (ids.Contains(c.id)) c.effectId = null;
            if (compact && item.Effect != RotationItemEffect.Blast) Emit(RotationBattleEventKind.Compact, before, effect: item.Effect);
            else if (!compact) Emit(RotationBattleEventKind.Effect, before, effect: item.Effect);
            return compact;
        }
        private void LockHeavy(RotationPiece piece, RotationItemDefinition item)
        {
            bool torqueLocked = IsBoardTorqueLocked;
            var before = state.board.Select(c => c.Clone()).ToArray();
            state.current = null; state.chain = 0; state.dropsUsed = checked(state.dropsUsed + 1 + item.Cost);
            var landed = new List<RotationBoardCell>();
            foreach (var raw in Cells(piece).OrderBy(c => c.y).ThenBy(c => c.x))
            {
                int? obstacle = null;
                foreach (var c in state.board.Concat(landed)) if (c.x == raw.x && c.y < raw.y && (!obstacle.HasValue || c.y > obstacle.Value)) obstacle = c.y;
                if (state.activeLasers != null)
                    for (int li = 0; li < state.activeLasers.Count; li++)
                    {
                        var ls = state.activeLasers[li];
                        if (ls.x == raw.x && ls.y < raw.y && (!obstacle.HasValue || ls.y > obstacle.Value)) obstacle = ls.y;
                    }
                foreach (var axis in PresentationAxis) if (raw.x == axis.x && raw.y > axis.y && (!obstacle.HasValue || obstacle.Value < axis.y)) obstacle = axis.y;
                if (!obstacle.HasValue) continue; // v5 heavy misses vanish without losing a life.
                raw.y = obstacle.Value + 1; raw.id = state.nextCellId++; landed.Add(raw);
            }
            var belowColumn = new HashSet<Rotation.Levels.RotationCell>(state.board.Where(c => !c.IsCement && landed.Any(l => l.x == c.x && c.y < landed.Where(l => l.x == c.x).Min(l => l.y))).Select(c => c.Position));
            var hit = new HashSet<Rotation.Levels.RotationCell>(state.board.Where(c => !c.IsFrozen && belowColumn.Contains(c.Position)).Select(c => c.Position));
            var removed = state.board.Where(c => hit.Contains(c.Position)).ToArray();
            RemoveBoardCells(c => hit.Contains(c.Position));
            for (int i = 0; i < state.board.Count; i++)
                if (state.board[i].IsFrozen && belowColumn.Contains(state.board[i].Position)) state.board[i].ice--;
            var batch = removed.Concat(landed).ToArray();
            int points = 0;
            var breakdown = default(RotationScoreBreakdown);
            if (batch.Length > 0)
            {
                points = Score(removed, out breakdown);

            }
            Emit(RotationBattleEventKind.Clear, before, batch, points: points, effect: item.Effect, scoreBreakdown: breakdown);
            var heavyTriggers = new List<RotationBoardCell>(landed);
            if (state.activeLasers != null && landed.Count > 0)
            {
                bool thawedLaser = false;
                for (int li = 0; li < state.activeLasers.Count; li++)
                {
                    var ls = state.activeLasers[li];
                    if (!landed.Any(l => l.x == ls.x && ls.y < landed.Where(k => k.x == ls.x).Min(k => k.y))) continue;
                    if (ls.ice > 0) { ls.ice--; thawedLaser = true; }
                    else heavyTriggers.Add(new RotationBoardCell { x = ls.x, y = ls.y, color = "O" });
                }
                if (thawedLaser) InvalidateLasers();
            }
            TriggerMines(heavyTriggers);
            Compact();
            if (ApplyTargetPhase()) Compact();
            double mean = landed.Count > 0 ? landed.Average(c => (double)c.x) : 0;
            int direction = !torqueLocked && item.RetainTorque ? ResolveTorqueDirection(mean) : 0;
            if (CheckClear() || Complete()) return;
            if (direction != 0)
            {
                RotateBoard(direction);
            }
            else { state.clearStreak = 0; if (!CheckDropLimit()) Spawn(); }
        }

        private string GrantStageItem()
        {
            if (!ItemsEnabled) return null;
            string teachingItem = IsOnboardingProtected ? OnboardingItem(state.levelIndex) : null;
            if (teachingItem != null)
                return ItemCount(teachingItem) == 0 && GrantItem(teachingItem) ? teachingItem : null;
            var pool = catalog.Unlocked(state.levelIndex).Where(IsQuickItemUnlocked).ToArray();
            if (pool.Length == 0) return null;
            string id = pool[(int)(ItemRandom() * pool.Length)].Id;
            return GrantItem(id) ? id : null;
        }
        private void ValidateItems(RotationRunState saved)
        {
            var inventory = saved.inventory ?? new List<RotationInventoryEntry>();
            foreach (var entry in inventory)
                if (entry == null || entry.count < 1 || catalog.Get(entry.id) == null) throw new FormatException("存档道具库存无效");
            bool ValidEffect(string id) => string.IsNullOrEmpty(id) || catalog.Get(id)?.Special == true || id == RotationItemCatalog.SameColorId;
            if (!ValidEffect(saved.current?.effectId) || !ValidEffect(saved.failedPiece?.effectId)) throw new FormatException("存档功能方块无效");
            if (saved.current != null && catalog.Get(saved.current.effectId) is RotationItemDefinition active
                && (long)levels.levels[saved.levelIndex].Drops + saved.extraDrops - saved.dropsUsed < 1L + active.Cost)
                throw new FormatException("存档功能方块投放预算不足");
            if (saved.board != null && saved.board.Any(c => c != null && (!ValidEffect(c.effectId) || c.diamondMultiplier < 0)))
                throw new FormatException("存档功能格无效");
        }
    }
}
