using System;

namespace Rotation.Battle
{
    public enum SettleAction { NextLevel, ReturnHall, Restart, Revive }

    /// <summary>Read-only projection of a stable model; creating it never pays a reward.</summary>
    public sealed class RotationSettlementData
    {
        public bool Success { get; }
        public bool CanAdvance { get; }
        public int Coins { get; }
        public bool ShowCoins { get; }
        public int TotalScore { get; }
        public int BestScore { get; }
        public int Level { get; }
        public int ExtraDrops { get; }
        public string Reason { get; }
        public RotationSettlementData(RotationRunState state, int clearReward, int bestScore, int extraDrops, bool showCoins = true)
        {
            if (state == null || state.status == RotationRunStatus.Playing) throw new ArgumentException("Settlement requires an ended level.");
            Success = state.status == RotationRunStatus.LevelComplete || state.status == RotationRunStatus.Won;
            CanAdvance = state.status == RotationRunStatus.LevelComplete;
            ShowCoins = showCoins;
            Coins = Success ? clearReward : 0; TotalScore = state.totalScore;
            BestScore = Math.Max(bestScore, TotalScore); Level = state.levelIndex + 1; ExtraDrops = extraDrops;
            Reason = string.IsNullOrWhiteSpace(state.reason) ? "本关挑战失败" : state.reason;
        }
    }
}
