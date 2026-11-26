using System;
using Rotation.Battle;
using UnityEngine;

namespace Rotation
{
    public enum RotationMainLevelState
    {
        Cleared,
        Current,
        Locked
    }

    public readonly struct RotationMainProgress
    {
        public const int TotalLevelCount = 40;

        public bool HasProgress { get; }
        public int LevelNumber { get; }
        public int DisplayLevelNumber => LevelNumber;
        public int CurrentLevelIndex { get; }
        public bool AllCleared { get; }
        public bool HasSavedRun => HasProgress || AllCleared;

        public RotationMainProgress(RotationRunState state)
        {
            HasProgress = state != null
                && (state.status == RotationRunStatus.Playing
                    || state.status == RotationRunStatus.LevelComplete
                    || state.status == RotationRunStatus.Lost);
            LevelNumber = HasProgress && state.tutorialStep == RotationTutorialStep.None
                ? (int)Math.Min(int.MaxValue, Math.Max(1L, (long)state.levelIndex + 1))
                : 0;
            AllCleared = state != null
                && state.tutorialStep == RotationTutorialStep.None
                && state.status == RotationRunStatus.Won;

            if (state == null || state.tutorialStep != RotationTutorialStep.None)
            {
                CurrentLevelIndex = 0;
            }
            else if (state.status == RotationRunStatus.Won)
            {
                CurrentLevelIndex = TotalLevelCount - 1;
            }
            else if (state.status == RotationRunStatus.LevelComplete)
            {
                CurrentLevelIndex = Mathf.Clamp(state.levelIndex + 1, 0, TotalLevelCount - 1);
            }
            else
            {
                CurrentLevelIndex = Mathf.Clamp(state.levelIndex, 0, TotalLevelCount - 1);
            }
        }

        public RotationMainLevelState GetVisualState(int levelIndex, int totalLevels = TotalLevelCount)
        {
            int maxIndex = Math.Max(0, totalLevels - 1);
            int current = Mathf.Clamp(CurrentLevelIndex, 0, maxIndex);
            if (AllCleared || levelIndex < current) return RotationMainLevelState.Cleared;
            if (levelIndex == current) return RotationMainLevelState.Current;
            return RotationMainLevelState.Locked;
        }
    }
}
