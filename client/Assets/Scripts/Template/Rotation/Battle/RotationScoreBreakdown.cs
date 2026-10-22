using System;

namespace Rotation.Battle
{
    public enum RotationClearSource { Perfect, Blast, Glass, Tool, Fallback }
    public enum RotationScoreKind { Base, Color, Diamond, Heavy, Blast, Combo }

    /// <summary>Presentation snapshot of an award. Never awards score or enters the save protocol.</summary>
    public readonly struct RotationScoreBreakdown
    {
        public readonly int Base, Color, Diamond, Heavy, Blast, Combo;
        public int Total => checked(Base + Color + Diamond + Heavy + Blast + Combo);
        public RotationScoreBreakdown(int basis, int color, int diamond, int heavy = 0, int blast = 0, int combo = 0)
        {
            if (basis < 0 || color < 0 || diamond < 0 || heavy < 0 || blast < 0 || combo < 0)
                throw new ArgumentOutOfRangeException(nameof(basis));
            Base = basis; Color = color; Diamond = diamond; Heavy = heavy; Blast = blast; Combo = combo;
        }
        public int Points(RotationScoreKind kind)
        {
            switch (kind)
            {
                case RotationScoreKind.Base: return Base;
                case RotationScoreKind.Color: return Color;
                case RotationScoreKind.Diamond: return Diamond;
                case RotationScoreKind.Heavy: return Heavy;
                case RotationScoreKind.Blast: return Blast;
                default: return Combo;
            }
        }
        public RotationScoreBreakdown WithHeavy(int points) => new RotationScoreBreakdown(Base, Color, Diamond, points, Blast, Combo);
        public RotationScoreBreakdown WithBlast(int points) => new RotationScoreBreakdown(Base, Color, Diamond, Heavy, points, Combo);
    }
}
