using System;
using System.Collections.Generic;
using System.Linq;

namespace Rotation.Battle
{
    public sealed partial class RotationBattleSimulation
    {
        private const int MineRescueStates = 128;
        private const int MineRescuePoses = 1024;
        private const int MineRescueSteps = 8192;

        // An exhausted search proves Closed. A truncated search proves nothing and is never cached as Closed.
        // Stable boards and active-piece poses have separate queues: moving a piece does not clone the board.
        private IEnumerable<DeadlockResult> SearchMineRescue()
        {
            var boards = new Queue<RotationRunState>();
            var seen = new HashSet<RotationRunState>(DeadlockStateComparer.Full) { state };
            boards.Enqueue(state);
            var mover = new RotationBattleSimulation(levels, rules, catalog) { deadlockProbe = true };
            var poses = new Queue<RotationPiece>();
            var reached = new HashSet<RotationPiece>(MinePoseComparer.Instance);
            var landings = new HashSet<RotationPiece>(MinePoseComparer.Instance);
            int steps = 0;
            bool incomplete = false;
            void Enqueue(RotationRunState candidate)
            {
                if (candidate.status == RotationRunStatus.Lost || seen.Contains(candidate)) return;
                if (seen.Count >= MineRescueStates) { incomplete = true; return; }
                seen.Add(candidate); boards.Enqueue(candidate);
            }
            while (boards.Count > 0)
            {
                var candidate = boards.Dequeue();
                if (candidate.status == RotationRunStatus.LevelComplete || candidate.status == RotationRunStatus.Won)
                { yield return DeadlockResult.Open; yield break; }
                mover.state = candidate.Clone();
                // Only the orientation actually reached by legal play counts as mine rescue evidence.
                if (!mover.EnclosedAtOrientation(0, mover.LevelAllowsWater(candidate.levelIndex), out bool valid) && valid)
                { yield return DeadlockResult.Open; yield break; }
                if (candidate.current == null) { incomplete = true; continue; }
                poses.Clear(); reached.Clear(); landings.Clear();
                poses.Enqueue(candidate.current); reached.Add(candidate.current);
                var tools = candidate.inventory.Where(i => i.count > 0).Select(i => i.id).Distinct().ToArray();
                while (poses.Count > 0)
                {
                    if (++steps > MineRescueSteps) { yield return DeadlockResult.Unknown; yield break; }
                    var pose = poses.Dequeue();
                    mover.state.current = pose.Clone();
                    var landing = pose.Clone(); landing.y -= mover.DropDistance();
                    if (landings.Add(landing))
                    {
                        var probe = CreateDeadlockProbe(candidate);
                        probe.state.current = landing.Clone();
                        // At the collision-checked landing position HardDrop performs the real lock/resolve once.
                        // This includes mines, water, torque restrictions, budget, fallback and phase completion.
                        probe.Execute(RotationBattleCommand.HardDrop);
                        yield return DeadlockResult.Pending;
                        if (probe.IsMineRescueOpen()) { yield return DeadlockResult.Open; yield break; }
                        Enqueue(probe.state);
                    }
                    foreach (string id in tools)
                    {
                        if (++steps > MineRescueSteps) { yield return DeadlockResult.Unknown; yield break; }
                        mover.state.current = pose.Clone();
                        if (mover.CanUseItem(id))
                        {
                            var probe = CreateDeadlockProbe(candidate);
                            probe.state.current = pose.Clone();
                            if (probe.TryUseItem(id))
                            {
                                yield return DeadlockResult.Pending;
                                if (probe.IsMineRescueOpen()) { yield return DeadlockResult.Open; yield break; }
                                Enqueue(probe.state);
                            }
                        }
                        yield return DeadlockResult.Pending;
                    }
                    for (int move = 0; move < 4; move++)
                    {
                        if (++steps > MineRescueSteps) { yield return DeadlockResult.Unknown; yield break; }
                        mover.state.current = pose.Clone();
                        bool moved = move == 3 ? mover.RotatePiece()
                            : mover.Move(move == 0 ? -1 : move == 1 ? 1 : 0, move == 2 ? -1 : 0);
                        if (moved && !reached.Contains(mover.state.current))
                        {
                            if (reached.Count >= MineRescuePoses) incomplete = true;
                            else { reached.Add(mover.state.current); poses.Enqueue(mover.state.current); }
                        }
                    }
                    // Four collision-only moves are one small slice; each real settlement yields separately.
                    yield return DeadlockResult.Pending;
                }
            }
            yield return incomplete ? DeadlockResult.Unknown : DeadlockResult.Closed;
        }

        private bool IsMineRescueOpen()
        {
            if (state.status == RotationRunStatus.LevelComplete || state.status == RotationRunStatus.Won) return true;
            return state.status == RotationRunStatus.Playing
                && !EnclosedAtOrientation(0, LevelAllowsWater(state.levelIndex), out bool valid) && valid;
        }

        private sealed class MinePoseComparer : IEqualityComparer<RotationPiece>
        {
            internal static readonly MinePoseComparer Instance = new MinePoseComparer();
            public bool Equals(RotationPiece a, RotationPiece b)
            {
                if (ReferenceEquals(a, b)) return true;
                if (a == null || b == null || a.x != b.x || a.y != b.y || a.shape.Length != b.shape.Length) return false;
                // Type, colour and power are constant within a single board's pose search.
                for (int i = 0; i < a.shape.Length; i++) if (!a.shape[i].Equals(b.shape[i])) return false;
                return true;
            }
            public int GetHashCode(RotationPiece piece)
            {
                unchecked
                {
                    int hash = piece.x * 31 + piece.y;
                    foreach (var cell in piece.shape) hash = (hash * 31 + cell.x) * 31 + cell.y;
                    return hash;
                }
            }
        }
    }
}
