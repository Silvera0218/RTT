using System.Collections.Generic;

namespace Rotation.Battle
{
    public sealed partial class RotationBattleSimulation
    {
        // Only reached after ordinary turns and water compaction have failed. Trial the first
        // use at the current orientation; a rescue requiring a future turn is not advice to tap now.
        private IEnumerable<DeadlockResult> FindImmediateRescue()
        {
            for (int slot = 0; slot <= 2; slot++)
            {
                if (!CanUseItemAt(slot)) continue;
                var probe = CreateDeadlockProbe(state);
                bool used = probe.TryUseItemAt(slot);
                yield return DeadlockResult.Pending;
                if (!used || probe.Status == RotationRunStatus.Lost || probe.Lives < Lives) continue;
                var hint = slot == 0 ? DeadlockResult.TrimRescue
                    : slot == 1 ? DeadlockResult.BombRescue : DeadlockResult.RefillRescue;
                if (probe.Status != RotationRunStatus.Playing) { yield return hint; yield break; }
                foreach (var result in probe.SearchClosedDeadlock())
                {
                    if (result == DeadlockResult.Open) { yield return hint; yield break; }
                    if (result == DeadlockResult.Pending) yield return result;
                }
            }
        }
    }
}
