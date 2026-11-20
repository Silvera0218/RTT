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
        public RotationSettlementData(RotationRunState state)
        {
            if (state == null || state.status == RotationRunStatus.Playing) throw new ArgumentException("Settlement requires an ended level.");
            Success = state.status == RotationRunStatus.LevelComplete || state.status == RotationRunStatus.Won;
            CanAdvance = state.status == RotationRunStatus.LevelComplete;
            Level = state.levelIndex + 1;
            Reason = string.IsNullOrWhiteSpace(state.reason) ? "本关挑战失败" : state.reason;
            if (state.status == RotationRunStatus.Lost && state.reason == "落空次数用尽：把落点对准转轴或已有结构")
                Reason = "该对局已在旧版结束，重开本关后不再限制落空次数";
        }
    }
}
