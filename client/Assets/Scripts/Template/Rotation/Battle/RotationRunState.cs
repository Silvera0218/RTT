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
        public bool coin, mirror;
        public int diamondMultiplier;
        // Set only on an event's existing cell clones, never on the live board or in a save.
        [NonSerialized] internal bool scoreColorBonus;
        public RotationCell Position => new RotationCell(x, y);
        public RotationBoardCell Clone() => (RotationBoardCell)MemberwiseClone();
    }

    [Serializable]
    public sealed class RotationPiece
    {
        public string type;
        public string color;
        public string effectId;
        public int x, y;
        public RotationCell[] shape;
        public RotationPiece Clone() => new RotationPiece
        { type = type, color = color, x = x, y = y, shape = (RotationCell[])shape.Clone(), effectId = effectId };
    }

    /// <summary>Only settled, deterministic state is persisted. Presentation never owns gameplay data.</summary>
    [Serializable]
    public sealed class RotationRunState
    {
        public int version = 1;
        public uint randomState;
        public List<string> bag = new List<string>();
        public List<RotationBoardCell> board = new List<RotationBoardCell>();
        public RotationPiece current;
        public RotationPiece failedPiece;
        public string next;
        public int nextCellId = 1;
        public int pieceSerial;
        public int levelIndex, phaseIndex;
        public string levelId, phaseId;
        public int totalScore, levelScore, lives, coins, dropsUsed;
        public int extraDrops;
        public bool itemsInitialized;
        public uint itemRandomState;
        public List<RotationInventoryEntry> inventory = new List<RotationInventoryEntry>();
        public RotationSupplyState supply;
        public List<RotationInventoryEntry> shopPurchases = new List<RotationInventoryEntry>();
        public int chain, clearStreak;
        public bool fallbackUsed, rewardPaid;
        public RotationRunStatus status;
        public string reason;
        public RotationTutorialStep tutorialStep;
        public int tutorialRetries;

        public RotationRunState Clone()
        {
            var result = (RotationRunState)MemberwiseClone();
            result.bag = new List<string>(bag);
            result.board = board.Select(c => c.Clone()).ToList();
            result.inventory = inventory?.Select(i => i?.Clone()).ToList() ?? new List<RotationInventoryEntry>();
            result.supply = supply?.Clone();
            result.shopPurchases = shopPurchases?.Select(i => i?.Clone()).ToList() ?? new List<RotationInventoryEntry>();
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

    public enum RotationBattleEventKind { Lock, Miss, Rotate, Clear, Compact, Phase, Complete, Lose, Effect, TutorialRetry }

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
        public int CoinsGained { get; }
        public int Lives { get; }
        public RotationItemEffect? Effect { get; }
        public RotationCell[] Target { get; }
        public RotationCompactStep[] Steps { get; }
        public RotationBattleEvent(RotationBattleEventKind kind, IEnumerable<RotationBoardCell> before,
            IEnumerable<RotationBoardCell> after, IEnumerable<RotationBoardCell> cells = null, int direction = 0, int points = 0, RotationCell[] target = null,
            IEnumerable<RotationCompactStep> steps = null, int combo = 0, int scoreAfter = 0, int coinsGained = 0,
            int lives = 0, RotationItemEffect? effect = null, RotationScoreBreakdown scoreBreakdown = default,
            RotationClearSource clearSource = RotationClearSource.Perfect, ISet<int> colorBonusCellIds = null)
        {
            Kind = kind; Before = before.Select(c => c.Clone()).ToArray();
            After = after.Select(c => c.Clone()).ToArray();
            Cells = cells?.Select(c => c.Clone()).ToArray() ?? Array.Empty<RotationBoardCell>();
            Direction = direction; Points = points;
            ScoreBreakdown = scoreBreakdown; ClearSource = clearSource;
            if (kind == RotationBattleEventKind.Clear && scoreBreakdown.Total != points)
                throw new ArgumentException("Clear score breakdown does not match the award.");
            for (int i = 0; i < Cells.Length; i++)
                Cells[i].scoreColorBonus = colorBonusCellIds != null && colorBonusCellIds.Contains(Cells[i].id);
            Combo = combo; ScoreAfter = scoreAfter; ScoreBefore = scoreAfter - points;
            CoinsGained = coinsGained; Lives = lives; Effect = effect;
            Target = target == null ? Array.Empty<RotationCell>() : (RotationCell[])target.Clone();
            Steps = steps?.ToArray() ?? Array.Empty<RotationCompactStep>();
        }
    }

    public static class RotationShapes
    {
        // This order is part of the v5 seeded seven-bag protocol.
        public static readonly string[] Types = { "I", "O", "T", "L", "J", "S", "Z" };
        private static readonly RotationCell[][] Cells =
        {
            Make(-1,0, 0,0, 1,0, 2,0), Make(0,0, 1,0, 0,1, 1,1),
            Make(-1,0, 0,0, 1,0, 0,1), Make(-1,0, 0,0, 1,0, 1,-1),
            Make(-1,0, 0,0, 1,0, -1,-1), Make(-1,0, 0,0, 0,1, 1,1),
            Make(-1,1, 0,1, 0,0, 1,0)
        };
        private static readonly RotationCell[][][] Orientations = BuildOrientations();
        private static RotationCell[][][] BuildOrientations()
        {
            var result = new RotationCell[Cells.Length][][];
            for (int i = 0; i < Cells.Length; i++)
            {
                result[i] = new RotationCell[4][]; result[i][0] = Cells[i];
                for (int turn = 1; turn < 4; turn++) result[i][turn] = Clockwise(result[i][turn - 1]);
            }
            return result;
        }
        internal static RotationCell[][] SharedOrientations(string type) => Orientations[Array.IndexOf(Types, type)];
        public static bool IsType(string type) => Array.IndexOf(Types, type) >= 0;
        public static RotationCell[] Get(string type)
            => (RotationCell[])SharedShape(type).Clone();
        // Presentation-only lookup. Gameplay pieces always own their mutable shape via Get/Clone.
        internal static RotationCell[] SharedShape(string type)
        {
            int index = Array.IndexOf(Types, type);
            if (index < 0) throw new ArgumentException("Unknown Rotation shape: " + type);
            return Cells[index];
        }
        public static RotationCell[] Clockwise(IEnumerable<RotationCell> cells) => cells.Select(c => new RotationCell(c.y, -c.x)).ToArray();
        private static RotationCell[] Make(params int[] values) => Enumerable.Range(0, values.Length / 2)
            .Select(i => new RotationCell(values[i * 2], values[i * 2 + 1])).ToArray();
    }
}
