using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;

namespace Rotation.Battle
{
    public sealed partial class RotationBattleSimulation
    {
        private RotationRunState targetOwner;
        private RotationPhaseConfig targetPhase;
        private readonly Dictionary<RotationCell, int> targetIndices = new Dictionary<RotationCell, int>();
        private bool[] completedTargets = Array.Empty<bool>();
        private RotationCell[] remainingTargets = Array.Empty<RotationCell>();
        private RotationCell[] clearedTargets = Array.Empty<RotationCell>();
        private int clearedTargetCount = -1;
        private bool targetsDirty = true;

        private void InvalidateTargets() { targetOwner = null; targetsDirty = true; }
        private void EnsureTargets()
        {
            if (ReferenceEquals(targetOwner, state) && ReferenceEquals(targetPhase, CurrentPhase)) return;
            targetOwner = state;
            clearedTargetCount = -1;
            if (!ReferenceEquals(targetPhase, CurrentPhase))
            {
                targetPhase = CurrentPhase; targetIndices.Clear();
                for (int i = 0; i < targetPhase.cells.Length; i++) targetIndices.Add(targetPhase.cells[i], i);
            }
            if (completedTargets.Length != targetPhase.cells.Length) completedTargets = new bool[targetPhase.cells.Length];
            else Array.Clear(completedTargets, 0, completedTargets.Length);
            foreach (int i in state.clearedTargetIndices) completedTargets[i] = true;
            targetsDirty = true;
        }
        private RotationCell[] RemainingTargets
        {
            get
            {
                if (IsTutorial) return CurrentPhase.cells;
                EnsureTargets();
                if (!targetsDirty) return remainingTargets;
                var cells = new RotationCell[completedTargets.Length - state.clearedTargetIndices.Count];
                int n = 0;
                for (int i = 0; i < completedTargets.Length; i++)
                    if (!completedTargets[i]) cells[n++] = targetPhase.cells[i];
                remainingTargets = cells; targetsDirty = false;
                return cells;
            }
        }
        internal RotationCell[] ClearedTargets
        {
            get
            {
                if (IsTutorial || state.levelIndex < OnboardingLevelCount
                    || state.clearedTargetIndices == null || state.clearedTargetIndices.Count == 0)
                    return Array.Empty<RotationCell>();
                EnsureTargets();
                if (clearedTargetCount != state.clearedTargetIndices.Count)
                {
                    clearedTargetCount = state.clearedTargetIndices.Count;
                    clearedTargets = new RotationCell[clearedTargetCount];
                    for (int i = 0; i < clearedTargetCount; i++)
                        clearedTargets[i] = targetPhase.cells[state.clearedTargetIndices[i]];
                }
                return clearedTargets;
            }
        }
        private int CreditTargets(IEnumerable<RotationCell> positions)
        {
            if (IsTutorial) return 0;
            EnsureTargets(); int count = 0;
            foreach (var position in positions)
                if (targetIndices.TryGetValue(position, out int index) && !completedTargets[index])
                {
                    completedTargets[index] = true;
                    state.clearedTargetIndices.Add(index); count++;
                }
            if (count > 0)
            {
                state.clearedTargetIndices.Sort();
                state.targetProgress = checked(state.targetProgress + count);
                targetsDirty = true;
                ScheduleTargetPhase();
            }
            return count;
        }
        private void ScheduleTargetPhase()
        {
            if (!IsTutorial && state.clearedTargetIndices.Count == CurrentPhase.cells.Length
                && state.phaseIndex + 1 < CurrentLevel.phases.Length) pendingPhase = state.phaseIndex + 1;
        }
        private bool ApplyTargetPhase()
        {
            if (pendingPhase < 0 || IsTutorial || state.status != RotationRunStatus.Playing) return false;
            var previousDeck = CurrentLevel.EffectiveDeck(state.phaseIndex);
            var before = state.board.Select(c => c.Clone()).ToArray();
            state.phaseIndex = pendingPhase; pendingPhase = -1;
            state.phaseStartDrops = state.dropsUsed;
            state.clearedTargetIndices.Clear();
            state.triggeredMines?.Clear();
            bool needsSettle = false;
            for (int i = 0; i < state.board.Count; i++)
            {
                var c = state.board[i];
                if (c.ice > 0)
                {
                    c.ice--;
                    if (c.ice == 0 && !c.IsCement && !c.IsCrate) needsSettle = true;
                }
            }
            SeedPhaseLasersAndBoard(CurrentPhase, ref needsSettle);
            RefreshDeckOnPhaseTransition(previousDeck, CurrentLevel.EffectiveDeck(state.phaseIndex));
            InvalidateTargets(); InvalidateLasers(); UpdateIds();
            Emit(RotationBattleEventKind.Phase, before);
            return needsSettle;
        }
        private static bool TargetsFinished(RotationRunState saved, RotationLevelConfig level)
            => saved.legacyVictory || saved.phaseIndex == level.phases.Length - 1
                && saved.clearedTargetIndices != null && saved.clearedTargetIndices.Count == level.phases[saved.phaseIndex].cells.Length;

        private static void ValidateTargets(RotationRunState saved, RotationLevelConfig level)
        {
            if (saved.clearedTargetIndices == null) throw new FormatException("目标进度缺失");
            if (saved.legacyVictory && (saved.status != RotationRunStatus.Won || saved.targetProgress != 0 || saved.clearedTargetIndices.Count != 0))
                throw new FormatException("旧版通关标记无效");
            if (saved.tutorialStep != RotationTutorialStep.None || saved.legacyVictory)
            {
                if (saved.targetProgress != 0 || saved.clearedTargetIndices.Count != 0) throw new FormatException("引导或历史通关包含目标进度");
                return;
            }
            int previous = -1, progress = 0;
            for (int i = 0; i < saved.phaseIndex; i++) progress = checked(progress + level.phases[i].cells.Length);
            foreach (int i in saved.clearedTargetIndices)
            {
                if (i <= previous || i >= level.phases[saved.phaseIndex].cells.Length) throw new FormatException("目标索引越界、重复或无序");
                previous = i;
            }
            if (saved.targetProgress != checked(progress + saved.clearedTargetIndices.Count)) throw new FormatException("目标完成数量不一致");
            if (saved.status == RotationRunStatus.Playing && saved.clearedTargetIndices.Count == level.phases[saved.phaseIndex].cells.Length)
                throw new FormatException("不能保存未提交的图案切换");
        }

        internal RotationRunState BuildRetryCurrentLevelState()
        {
            if (IsTutorial || state.status != RotationRunStatus.Lost) throw new InvalidOperationException("只能重新开始死亡关卡");
            return BuildLevelStart(state, state.levelIndex, false);
        }
        // Pure candidate construction: same input produces the same state, including rewards/random stream.
        internal RotationRunState MigrateAppendedLevels(RotationRunState source)
        {
            var result = source.Clone();
            if (result.tutorialStep == RotationTutorialStep.None && result.status == RotationRunStatus.Won)
            {
                var worker = new RotationBattleSimulation(levels, rules, catalog) { state = result };
                result.status = RotationRunStatus.LevelComplete;
                result.legacyVictory = false;
                worker.AdvanceLevel();
            }
            ValidateState(result);
            return result;
        }

        internal RotationRunState BuildLevelStart(RotationRunState origin, int index, bool grantEntryReward)
        {
            var worker = new RotationBattleSimulation(levels, rules, catalog);
            worker.state = new RotationRunState { version = 2, levelIndex = index, randomState = origin.randomState,
                lives = rules.InitialLives, itemRandomState = origin.itemRandomState, itemsInitialized = origin.itemsInitialized,
                inventory = origin.inventory?.Select(i => i.Clone()).ToList() ?? new List<RotationInventoryEntry>(), challengeAdCounts = origin.challengeAdCounts };
            worker.InitializeItems();
            if (grantEntryReward) worker.GrantStageItem();
            worker.UpdateIds(); worker.state.next = worker.Take(); worker.Spawn();
            worker.SetupOnboardingLevel();
            worker.SetupLevelInitialBoard();
            worker.ValidateState(worker.state);
            return worker.state;
        }
        internal RotationRunState MigrateLegacyState(RotationRunState old)
        {
            ValidateLegacyState(old);
            if (old.tutorialStep != RotationTutorialStep.None)
            { var guide = old.Clone(); guide.version = 2; guide.clearedTargetIndices = new List<int>(); guide.targetProgress = 0; ValidateState(guide); return guide; }
            bool advance = old.status == RotationRunStatus.LevelComplete;
            var candidate = BuildLevelStart(old, old.levelIndex + (advance ? 1 : 0), advance);
            candidate.totalScore = old.totalScore;
            if (old.status == RotationRunStatus.Won)
            { candidate.current = null; candidate.status = RotationRunStatus.Won; candidate.legacyVictory = true; }
            ValidateState(candidate); return candidate;
        }
        internal void CommitRetryCurrentLevel(RotationRunState candidate)
        {
            ValidateState(candidate);
            RestoreItemOperation(candidate);
            InvalidateTargets();
        }
    }
}
