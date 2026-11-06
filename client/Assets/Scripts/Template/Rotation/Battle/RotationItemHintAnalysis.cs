using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Rotation.Battle
{
    public sealed partial class RotationBattleSimulation
    {
        // Presentation-only analysis. This worker never shares live events, inventory, RNG or
        // the death check's resumable worker. A recommendation is not a proof of optimal play.
        internal sealed class ItemHintAnalysis : IDisposable
        {
            private readonly RotationBattleSimulation owner;
            private readonly RotationBattleSimulation probe;
            private IEnumerator<int> search;
            private uint revision;
            private bool started, complete;
            private int steps, mask;
            private const int MaximumSteps = 512;
            // A real tool settlement is atomic. Do not promise a .25 ms hard limit or run
            // expensive optional trials on extremely dense boards (death checks still run).
            internal const int MaximumBoardCells = 256;
            internal ItemHintAnalysis(RotationBattleSimulation owner)
            {
                this.owner = owner;
                probe = new RotationBattleSimulation(owner.levels, owner.rules, owner.catalog) { deadlockProbe = true };
            }
            internal bool Advance(out int candidates)
            {
                candidates = 0;
                if (!owner.ItemsEnabled || owner.Status != RotationRunStatus.Playing) { Cancel(); return false; }
                // A successful downward step preserves the same column, shape and landing.
                // Keep bounded work across those steps; lock/spawn, manual moves, inventory
                // and settled-board changes invalidate both pending and cached advice.
                if (!started || revision != owner.ItemHintBoardRevision)
                {
                    Cancel(); started = true; revision = owner.ItemHintBoardRevision;
                    if (owner.state.board.Count > MaximumBoardCells) { Finish(0); return true; }
                    search = Evaluate(owner.state.Clone()).GetEnumerator();
                    // Snapshot creation is its own work slice.
                    return false;
                }
                if (complete) { candidates = mask; return true; }
                long time = Stopwatch.GetTimestamp();
                // Time is checked between atomic simulation operations, not a hard frame limit.
                for (int i = 0; i < 8; i++)
                {
                    if (++steps > MaximumSteps)
                    { Finish(0); return true; } // Optional hint stays silent on an unknown result.
                    if (!search.MoveNext()) { Finish(mask); candidates = mask; return true; }
                    if ((Stopwatch.GetTimestamp() - time) * 1000.0 >= Stopwatch.Frequency * .25) break;
                }
                return false;
            }
            private void Finish(int result)
            { search?.Dispose(); search = null; mask = result; complete = true; }
            internal void Cancel()
            {
                search?.Dispose(); search = null; started = complete = false; steps = mask = 0;
                probe.CancelDeadlockCheck(); probe.closedWaterCache = null;
            }
            public void Dispose() => Cancel();
            private void Load(RotationRunState snapshot)
            {
                probe.state = snapshot.Clone(); probe.events.Clear(); probe.settlement = Settlement.None;
                probe.pendingPhase = -1; probe.resolving = false; probe.closedWaterCache = null;
            }
            private int Filled()
            {
                probe.PrepareCollision(); int count = 0;
                foreach (var cell in probe.CurrentPhase.cells) if (probe.collision.Contains(cell)) count++;
                return count;
            }
            private int Height()
            { int top = probe.rules.MinY; foreach (var cell in probe.state.board) top = Math.Max(top, cell.y); return top; }
            private IEnumerable<int> Evaluate(RotationRunState snapshot)
            {
                Load(snapshot);
                bool sealedBoard = true;
                bool water = RotationShapes.IsWaterLevel(snapshot.levelIndex);
                for (int turn = 0; turn < 4; turn++)
                {
                    if (!probe.EnclosedAtOrientation(turn, water, out bool valid) && valid) sealedBoard = false;
                    yield return 0;
                }
                int originalFilled = Filled(), originalHeight = Height();
                var best = (priority: -1, score: 0, fill: 0, space: 0);
                for (int slot = 0; slot < 3; slot++)
                {
                    Load(snapshot);
                    string id = probe.catalog.AtSlot(slot)?.Id;
                    if (!probe.CanUseItem(id)) continue;
                    var effect = probe.catalog.Get(id).Effect;
                    bool column = effect == RotationItemEffect.Column;
                    if (effect != RotationItemEffect.Bomb && effect != RotationItemEffect.Spread && !column) continue;
                    if (sealedBoard && column) continue;
                    int baselineScore = snapshot.levelScore, baselineFilled = originalFilled, baselineHeight = originalHeight;
                    int baselinePhase = snapshot.phaseIndex;
                    if (column)
                    {
                        // Compare the same landing WITH and WITHOUT dye; do not credit a natural clear.
                        probe.Execute(RotationBattleCommand.HardDrop);
                        baselineScore = probe.state.levelScore; baselineFilled = Filled(); baselineHeight = Height();
                        baselinePhase = probe.state.phaseIndex;
                        bool alreadyComplete = probe.Status == RotationRunStatus.LevelComplete || probe.Status == RotationRunStatus.Won;
                        yield return 0;
                        if (alreadyComplete) continue;
                        Load(snapshot);
                    }
                    bool used = probe.TryUseItem(id);
                    yield return 0;
                    if (!used) continue;
                    if (column) { probe.Execute(RotationBattleCommand.HardDrop); yield return 0; }
                    if (probe.Status == RotationRunStatus.Lost || probe.Lives < snapshot.lives) continue;
                    bool completed = probe.Status == RotationRunStatus.LevelComplete || probe.Status == RotationRunStatus.Won;
                    bool open = completed;
                    if (!completed)
                    {
                        // Includes real cement/giant/water/axis rules. A sealed branch must have
                        // a verified rescue (possibly a subsequent owned tool), never an ad.
                        var proof = sealedBoard ? probe.SearchClosedDeadlock() : probe.ClosedInEveryOrientation();
                        foreach (var result in proof)
                        {
                            if (result == DeadlockResult.Open) { open = true; break; }
                            yield return 0;
                        }
                    }
                    if (!open) continue;
                    int score = probe.state.levelScore - baselineScore;
                    int fill = probe.state.phaseIndex > baselinePhase ? 1 : Filled() - baselineFilled;
                    int space = baselineHeight - Height();
                    // No speculative same-colour recommendation without a positive landing benefit.
                    if (!sealedBoard && !completed && score <= 0 && fill <= 0 && space <= 0) continue;
                    var quality = (priority: completed ? 3 : sealedBoard ? 2 : 1, score: score, fill: fill, space: space);
                    int comparison = quality.CompareTo(best);
                    if (comparison > 0) { best = quality; mask = 1 << slot; }
                    else if (comparison == 0) mask |= 1 << slot;
                    yield return 0;
                }
            }
        }
    }
}
