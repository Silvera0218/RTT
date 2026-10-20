using System;
using System.Globalization;

namespace Rotation.Battle
{
    /// <summary>Immutable rules snapshot; values originate in C_常量表.xlsx / ConstCfgs.</summary>
    public sealed class RotationBattleRules
    {
        public const string Revision = "v5-ordinary-1";
        public readonly int MinX, MaxX, MinY, MaxY, InitialLives, PointsPerCell;
        public readonly int LineMinimum, ConnectedMinimum, FirstBonus, SecondBonus, BonusEnd;
        public readonly int ReviveExtraDrops;
        public readonly double FallSeconds, TorqueThreshold, ComboStep, ClearCoins, CoinLogMultiplier, OverflowDivisor;
        public RotationBattleRules(Func<string, string> read)
        {
            int Integer(string key) => int.Parse(read("rotation_battle_" + key), CultureInfo.InvariantCulture);
            double Number(string key) => double.Parse(read("rotation_battle_" + key), CultureInfo.InvariantCulture);
            MinX = Integer("minX"); MaxX = Integer("maxX"); MinY = Integer("minY"); MaxY = Integer("maxY");
            InitialLives = Integer("lives"); PointsPerCell = Integer("pointsPerCell");
            LineMinimum = Integer("lineMinimum"); ConnectedMinimum = Integer("connectedMinimum");
            FirstBonus = Integer("firstBonus"); SecondBonus = Integer("secondBonus"); BonusEnd = Integer("bonusEnd");
            ReviveExtraDrops = Integer("revive_extraDrops");
            FallSeconds = Number("fallSeconds"); TorqueThreshold = Number("torqueThreshold");
            ComboStep = Number("comboStep"); ClearCoins = Number("clearCoins");
            CoinLogMultiplier = Number("coinLogMultiplier"); OverflowDivisor = Number("overflowDivisor");
            if (ReviveExtraDrops <= 0 || MinX >= 0 || MaxX <= 0 || MinY >= 0 || MaxY < 16 || InitialLives != 3 || PointsPerCell <= 0
                || LineMinimum < 2 || ConnectedMinimum < LineMinimum || BonusEnd < 5 || FirstBonus < 0 || SecondBonus < 0
                || !Positive(FallSeconds) || !Positive(TorqueThreshold) || !Positive(OverflowDivisor)
                || !Finite(ComboStep) || ComboStep < 0 || !Finite(ClearCoins) || ClearCoins < 0
                || !Finite(CoinLogMultiplier) || CoinLogMultiplier < 0)
                throw new FormatException("rotation_battle_ constants are invalid.");
        }
        public bool InBounds(int x, int y) => x >= MinX && x <= MaxX && y >= MinY && y <= MaxY;
        public int ColorBonus(int count)
        {
            if (count < LineMinimum) return 0;
            int a = FirstBonus, b = SecondBonus;
            if (count == LineMinimum) return a;
            for (int n = LineMinimum + 2; n <= Math.Min(count, BonusEnd); n++) { int next = checked(a + b); a = b; b = next; }
            return checked(b + Math.Max(0, count - BonusEnd) * (b - a));
        }
        public static int Round(double value) => checked((int)Math.Floor(value + .5));
        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        private static bool Positive(double value) => Finite(value) && value > 0;
    }
}
