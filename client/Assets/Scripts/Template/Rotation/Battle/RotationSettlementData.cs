using System;

namespace Rotation.Battle
{
    public enum SettleAction { NextLevel, ReturnHall, Restart, Revive }

    /// <summary>Read-only projection of a stable model.</summary>
    public sealed class RotationSettlementData
    {
        public bool Success { get; }
        public bool CanAdvance { get; }
        public int TotalScore { get; }
        public int BestScore { get; }
        public int Level { get; }
        public string Reason { get; }
        public RotationSettlementData(RotationRunState state, int bestScore)
        {
            if (state == null || state.status == RotationRunStatus.Playing) throw new ArgumentException("Settlement requires an ended level.");
            Success = state.status == RotationRunStatus.LevelComplete || state.status == RotationRunStatus.Won;
            CanAdvance = state.status == RotationRunStatus.LevelComplete;
            TotalScore = state.totalScore;
            BestScore = Math.Max(bestScore, TotalScore); Level = state.levelIndex + 1;
            Reason = string.IsNullOrWhiteSpace(state.reason) ? "本关挑战失败" : state.reason;
        }
    }
}
