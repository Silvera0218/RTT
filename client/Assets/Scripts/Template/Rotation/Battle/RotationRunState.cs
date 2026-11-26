using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;

namespace Rotation.Battle
{
    public enum RotationRunStatus { Playing, LevelComplete, Lost, Won }
    public enum RotationBattleCommand { Left, Right, Down, Rotate, HardDrop }
    public enum RotationTutorialStep { None, Rotate, Fill, Done }

    [Serializable]
    public sealed class RotationBoardCell
    {
        public int id, x, y;
        public string color;
        public string effectId;
        public bool mirror;
        public int diamondMultiplier;
        public int ice;
        // Set only on an event's existing cell clones, never on the live board or in a save.
        [NonSerialized] internal bool scoreColorBonus;
        public bool IsCement => RotationShapes.IsCement(color);
        public bool IsWater => RotationShapes.IsWater(color);
        public bool IsCrate => RotationShapes.IsCrate(color);
        public bool IsFrozen => ice > 0;
        public RotationCell Position => new RotationCell(x, y);
        public RotationBoardCell Clone() => (RotationBoardCell)MemberwiseClone();
    }

    [Serializable]
    public sealed class RotationLaserState
    {
        public int index;
        public int x, y;
        public string kind;
        public int ice;
        public RotationCell Position => new RotationCell(x, y);
        public RotationLaserCell ToCell() => new RotationLaserCell(x, y, kind, ice);
        public RotationLaserState Clone() => (RotationLaserState)MemberwiseClone();
    }

    [Serializable]
    public sealed class RotationPiece
    {
        public string type;
        public string color;
        public string effectId;
        public int x, y;
        public RotationCell[] shape;
        public bool IsCement => RotationShapes.IsCement(color);
        public bool IsWater => RotationShapes.IsWater(color);
        public bool IsDot => RotationShapes.IsDot(type);
        public RotationPiece Clone() => new RotationPiece
        { type = type, color = color, x = x, y = y, shape = (RotationCell[])shape.Clone(), effectId = effectId };
    }

    /// <summary>Only settled, deterministic state is persisted. Presentation never owns gameplay data.</summary>
    [Serializable]
    public sealed class RotationRunState
    {
        public int version; // Required on the wire; constructors explicitly select the current version.
        public uint randomState;
        public List<string> bag = new List<string>();
        public List<RotationBoardCell> board = new List<RotationBoardCell>();
        public RotationPiece current;
        public RotationPiece failedPiece;
        public string next;
        public string nextColor;
        public int nextCellId = 1;
        public int pieceSerial;
        public int levelIndex, phaseIndex;
        public int axisTurns;
        public string levelId, phaseId;
        // Frozen v1 compatibility fields. Never interpreted as target progress.
        public int totalScore, levelScore;
        // Frozen compatibility value: misses no longer decrement lives. Preserve historical saves.
        public int lives;
        public int dropsUsed;
        public int phaseStartDrops;
        public int targetProgress;
        public List<int> clearedTargetIndices = new List<int>();
        public List<int> triggeredMines = new List<int>();
        public List<RotationLaserState> activeLasers = new List<RotationLaserState>();
        public int dotSpawnCounter;
        // An old final victory is retained without fabricating a history of target clears.
        public bool legacyVictory;
        public int extraDrops;
        // Optional v1 save fields: old saves start at zero; new saves retain telemetry across resume.
        public int levelRevives;
        public int challengeAdCounts;
        public bool itemsInitialized;
        public uint itemRandomState;
        public List<RotationInventoryEntry> inventory = new List<RotationInventoryEntry>();
        public int chain, clearStreak;
        public bool fallbackUsed;
        public RotationRunStatus status;
        public string reason;
        public RotationTutorialStep tutorialStep;
        public int tutorialRetries;

        public RotationRunState Clone()
        {
            var result = (RotationRunState)MemberwiseClone();
            result.bag = new List<string>(bag);
            result.clearedTargetIndices = clearedTargetIndices == null ? null : new List<int>(clearedTargetIndices);
            result.triggeredMines = triggeredMines == null ? new List<int>() : new List<int>(triggeredMines);
            result.activeLasers = activeLasers == null ? new List<RotationLaserState>() : activeLasers.Select(l => l?.Clone()).ToList();
            result.board = board.Select(c => c.Clone()).ToList();
            result.inventory = inventory?.Select(i => i?.Clone()).ToList() ?? new List<RotationInventoryEntry>();
            result.current = current?.Clone();
            result.failedPiece = failedPiece?.Clone();
            return result;
        }
    }

    [Serializable]
    public sealed class RotationInventoryEntry
    {
        public string id;
        public int count;
        public RotationInventoryEntry Clone() => (RotationInventoryEntry)MemberwiseClone();
    }

    [Serializable]
    public sealed class RotationSupplyState
    {
        public bool entered, claimed;
        public int levelIndex, freeRefreshes, adRefreshes;
        public string selected, received;
        public string[] options;
        public RotationSupplyState Clone()
        { var copy = (RotationSupplyState)MemberwiseClone(); copy.options = options == null ? null : (string[])options.Clone(); return copy; }
    }

    public enum RotationBattleEventKind { Lock, Miss, Rotate, Clear, Compact, Phase, Complete, Lose, Effect, TutorialRetry, Spread }

    public readonly struct RotationCompactStep
    {
        public int CellId { get; }
        public RotationCell From { get; }
        public RotationCell To { get; }
        public RotationCompactStep(int cellId, RotationCell from, RotationCell to)
        { CellId = cellId; From = from; To = to; }
    }

    public sealed class RotationBattleEvent
    {
        internal string PhaseId;
        internal RotationCell[] ClearedTargets = Array.Empty<RotationCell>();
        internal RotationMineCell[] Mines = Array.Empty<RotationMineCell>();
        internal RotationLaserCell[] Lasers = Array.Empty<RotationLaserCell>();
        internal RotationLaserCell[] FiredLasers = Array.Empty<RotationLaserCell>();
        internal int ChainWave;
        internal int LockedTorqueDrops;
        internal int LockedTorqueDropsTotal;
        internal bool IsTorqueLocked;
        internal bool IsCwOnly;
        internal bool IsCcwOnly;
        public RotationBattleEventKind Kind { get; }
        public RotationBoardCell[] Before { get; }
        public RotationBoardCell[] After { get; }
        public RotationBoardCell[] Cells { get; }
        public int Direction { get; }
        public int Points { get; }
        public RotationScoreBreakdown ScoreBreakdown { get; }
        public RotationClearSource ClearSource { get; }
        internal bool IsColorBonusCell(int index) => Cells[index].scoreColorBonus;
        public int Combo { get; }
        public int ScoreBefore { get; }
        public int ScoreAfter { get; }
        public int Lives { get; }
        public RotationItemEffect? Effect { get; }
        public RotationCell[] Target { get; }
        /// <summary>Shaft cells at the start of this event; Rotate replays turn them with the board.</summary>
        public RotationCell[] Axis { get; }
        public RotationCell[] EnclosedCells { get; }
        public RotationCompactStep[] Steps { get; }
        public RotationBattleEvent(RotationBattleEventKind kind, IEnumerable<RotationBoardCell> before,
            IEnumerable<RotationBoardCell> after, IEnumerable<RotationBoardCell> cells = null, int direction = 0, int points = 0, RotationCell[] target = null,
            IEnumerable<RotationCompactStep> steps = null, int combo = 0, int scoreAfter = 0,
            int lives = 0, RotationItemEffect? effect = null, RotationScoreBreakdown scoreBreakdown = default,
            RotationClearSource clearSource = RotationClearSource.Perfect, ISet<int> colorBonusCellIds = null,
            RotationCell[] axis = null, RotationCell[] enclosedCells = null)
            : this(kind, before.Select(c => c.Clone()).ToArray(), after.Select(c => c.Clone()).ToArray(),
                cells?.Select(c => c.Clone()).ToArray() ?? Array.Empty<RotationBoardCell>(), direction, points, target, steps,
                combo, scoreAfter, lives, effect, scoreBreakdown, clearSource, colorBonusCellIds, axis, enclosedCells)
        { }

        // The simulation owns this already-cloned before snapshot. Keeping it avoids cloning the
        // same immutable event input a second time while preserving the public constructor's
        // defensive-copy behavior.
        internal static RotationBattleEvent FromOwnedBeforeSnapshot(RotationBattleEventKind kind,
            RotationBoardCell[] beforeSnapshot, IEnumerable<RotationBoardCell> after,
            IEnumerable<RotationBoardCell> cells = null, int direction = 0, int points = 0, RotationCell[] target = null,
            IEnumerable<RotationCompactStep> steps = null, int combo = 0, int scoreAfter = 0,
            int lives = 0, RotationItemEffect? effect = null, RotationScoreBreakdown scoreBreakdown = default,
            RotationClearSource clearSource = RotationClearSource.Perfect, ISet<int> colorBonusCellIds = null,
            RotationCell[] axis = null, RotationCell[] enclosedCells = null)
            => new RotationBattleEvent(kind, beforeSnapshot, after.Select(c => c.Clone()).ToArray(),
                cells?.Select(c => c.Clone()).ToArray() ?? Array.Empty<RotationBoardCell>(), direction, points, target, steps,
                combo, scoreAfter, lives, effect, scoreBreakdown, clearSource, colorBonusCellIds, axis, enclosedCells);

        private RotationBattleEvent(RotationBattleEventKind kind, RotationBoardCell[] before,
            RotationBoardCell[] after, RotationBoardCell[] cells, int direction, int points, RotationCell[] target,
            IEnumerable<RotationCompactStep> steps, int combo, int scoreAfter,
            int lives, RotationItemEffect? effect, RotationScoreBreakdown scoreBreakdown,
            RotationClearSource clearSource, ISet<int> colorBonusCellIds,
            RotationCell[] axis, RotationCell[] enclosedCells)
        {
            Axis = axis == null ? RotationAxisGeometry.Cells(RotationAxisGeometry.Point) : (RotationCell[])axis.Clone();
            Kind = kind; Before = before; After = after; Cells = cells;
            Direction = direction; Points = points;
            ScoreBreakdown = scoreBreakdown; ClearSource = clearSource;
            if (kind == RotationBattleEventKind.Clear && scoreBreakdown.Total != points)
                throw new ArgumentException("Clear score breakdown does not match the award.");
            for (int i = 0; i < Cells.Length; i++)
                Cells[i].scoreColorBonus = colorBonusCellIds != null && colorBonusCellIds.Contains(Cells[i].id);
            Combo = combo; ScoreAfter = scoreAfter; ScoreBefore = scoreAfter - points;
            Lives = lives; Effect = effect;
            Target = target == null ? Array.Empty<RotationCell>() : (RotationCell[])target.Clone();
            EnclosedCells = enclosedCells == null || enclosedCells.Length == 0 ? Array.Empty<RotationCell>() : (RotationCell[])enclosedCells.Clone();
            Steps = steps?.ToArray() ?? Array.Empty<RotationCompactStep>();
        }
    }

    public static class RotationShapes
    {
        public const int MaxPieceCells = 4;
        public const int CementUnlockLevelIndex = 10;
        public const int WaterUnlockLevelIndex = 15;
        public const int CementChanceDenominator = 14;
        public const int WaterChanceDenominator = 14;
        public const string CementColor = "cement";
        public const string WaterColor = "water";
        public const string CrateColor = "crate";
        public const string DotType = "D";
        public static bool IsCementLevel(int levelIndex) => levelIndex >= CementUnlockLevelIndex && levelIndex < WaterUnlockLevelIndex;
        public static bool IsWaterLevel(int levelIndex) => levelIndex >= WaterUnlockLevelIndex;
        public static bool IsCement(string color) => color == CementColor;
        public static bool IsWater(string color) => color == WaterColor;
        public static bool IsCrate(string color) => color == CrateColor;
        public static bool IsDot(string type) => type == DotType;
        // This order is part of the v5 seeded seven-bag protocol.
        public static readonly string[] Types = { "I", "O", "T", "L", "J", "S", "Z" };
        private static readonly RotationCell[] DotCells = { new RotationCell(0, 0) };
        private static readonly RotationCell[][] Cells =
        {
            Make(-1,0, 0,0, 1,0, 2,0), Make(0,0, 1,0, 0,1, 1,1),
            Make(-1,0, 0,0, 1,0, 0,1), Make(-1,0, 0,0, 1,0, 1,-1),
            Make(-1,0, 0,0, 1,0, -1,-1), Make(-1,0, 0,0, 0,1, 1,1),
            Make(-1,1, 0,1, 0,0, 1,0)
        };
        public static bool IsType(string type) => Array.IndexOf(Types, type) >= 0;
        public static bool IsPieceType(string type) => IsType(type) || IsDot(type);
        public static RotationCell[] Get(string type)
            => (RotationCell[])SharedShape(type).Clone();
        // Presentation-only lookup. Gameplay pieces always own their mutable shape via Get/Clone.
        internal static RotationCell[] SharedShape(string type)
        {
            if (IsDot(type)) return DotCells;
            int index = Array.IndexOf(Types, type);
            if (index < 0) throw new ArgumentException("Unknown Rotation shape: " + type);
            return Cells[index];
        }
        public static RotationCell[] Clockwise(IEnumerable<RotationCell> cells) => cells.Select(c => new RotationCell(c.y, -c.x)).ToArray();
        private static RotationCell[] Make(params int[] values) => Enumerable.Range(0, values.Length / 2)
            .Select(i => new RotationCell(values[i * 2], values[i * 2 + 1])).ToArray();
    }
}
