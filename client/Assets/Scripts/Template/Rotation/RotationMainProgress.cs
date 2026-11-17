using System;
using Rotation.Battle;

namespace Rotation
{
    public readonly struct RotationMainProgress
    {
        public bool HasProgress { get; }
        public int LevelNumber { get; }
        public int DisplayLevelNumber => LevelNumber;

        public RotationMainProgress(RotationRunState state)
        {
            HasProgress = state != null && (state.status == RotationRunStatus.Playing || state.status == RotationRunStatus.LevelComplete || state.status == RotationRunStatus.Lost);
            LevelNumber = HasProgress && state.tutorialStep == RotationTutorialStep.None ? (int)Math.Min(int.MaxValue, Math.Max(1L, (long)state.levelIndex + 1)) : 0;
        }
    }
}
