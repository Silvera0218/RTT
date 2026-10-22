using System;
using Rotation.Battle;

namespace Rotation
{
    public readonly struct RotationMainProgress
    {
        public bool HasProgress { get; }
        public int LevelNumber { get; }
        public int DisplayLevelNumber => Math.Min(99, LevelNumber);
        public int TotalScore { get; }
        public int BestScore { get; }

        public RotationMainProgress(RotationRunState state, int historicalBest)
        {
            HasProgress = state != null && (state.status == RotationRunStatus.Playing || state.status == RotationRunStatus.LevelComplete);
            LevelNumber = HasProgress && state.tutorialStep == RotationTutorialStep.None ? (int)Math.Min(int.MaxValue, Math.Max(1L, (long)state.levelIndex + 1)) : 0;
            TotalScore = HasProgress ? Math.Max(0, state.totalScore) : 0;
            BestScore = Math.Max(Math.Max(0, historicalBest), state == null ? 0 : state.totalScore);
        }
    }
}
