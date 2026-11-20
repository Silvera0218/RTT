using System;

namespace Rotation.Battle
{
    public enum SettleAction { NextLevel, ReturnHall, Restart, Revive }

    /// <summary>Read-only projection of a stable model.</summary>
    public sealed class RotationSettlementData
    {
        public bool Success { get; }
        public bool CanAdvance { get; }
        public int Level { get; }
        public string Reason { get; }
        public RotationSettlementData(RotationRunState state, int goal = 0)
        {
            if (state == null || state.status == RotationRunStatus.Playing) throw new ArgumentException("Settlement requires an ended level.");
            Success = state.status == RotationRunStatus.LevelComplete || state.status == RotationRunStatus.Won;
            CanAdvance = state.status == RotationRunStatus.LevelComplete;
            Level = state.levelIndex + 1;
            int remaining = goal > 0 ? Math.Max(0, goal - state.targetProgress) : 0;
            string baseReason = string.IsNullOrWhiteSpace(state.reason) ? "本关挑战失败" : state.reason;
            Reason = !Success && remaining > 0 && baseReason == "投放次数已用尽"
                ? "投放次数已用尽 · 只差 " + remaining + " 格！" : baseReason;
        }
    }
}
