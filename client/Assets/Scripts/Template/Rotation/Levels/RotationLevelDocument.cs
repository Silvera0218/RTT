using System;
using System.Collections.Generic;
using System.Linq;

namespace Rotation.Levels
{
    [Serializable]
    public struct RotationCell : IEquatable<RotationCell>
    {
        public int x;
        public int y;
        public RotationCell(int x, int y) { this.x = x; this.y = y; }
        public bool Equals(RotationCell other) => x == other.x && y == other.y;
        public override bool Equals(object obj) => obj is RotationCell other && Equals(other);
        public override int GetHashCode() => unchecked(x * 397 ^ y);
    }

    [Serializable]
    public struct RotationColorTarget
    {
        public int x;
        public int y;
        public string color;
        public RotationColorTarget(int x, int y, string color) { this.x = x; this.y = y; this.color = color; }
        public RotationCell Position => new RotationCell(x, y);
        public static bool IsValidColor(string value) => value == "I" || value == "J" || value == "L"
            || value == "O" || value == "S" || value == "T" || value == "Z";
    }

    [Serializable]
    public sealed class RotationPhaseConfig
    {
        public string id;
        public string name;
        public string style = "geometry";
        public int goal;
        public int drops;
        public RotationCell[] cells = Array.Empty<RotationCell>();
        // Missing entries are unrestricted. Targets stay at their outline coordinates when the board rotates.
        public RotationColorTarget[] colorTargets = Array.Empty<RotationColorTarget>();
        public RotationPhaseConfig Clone() => new RotationPhaseConfig
        { id = id, name = name, style = style, goal = goal, drops = drops, cells = cells == null ? null : (RotationCell[])cells.Clone(),
            colorTargets = colorTargets == null ? Array.Empty<RotationColorTarget>() : (RotationColorTarget[])colorTargets.Clone() };
    }

    [Serializable]
    public sealed class RotationLevelConfig
    {
        public string id;
        public string name;
        public RotationPhaseConfig[] phases = Array.Empty<RotationPhaseConfig>();
        public int Goal => phases[0].goal;
        public int Drops => phases[0].drops;
        public RotationLevelConfig Clone() => new RotationLevelConfig
        { id = id, name = name, phases = phases?.Select(p => p?.Clone()).ToArray() };
        public void SetBudget(int goal, int drops)
        {
            foreach (var phase in phases) { phase.goal = goal; phase.drops = drops; }
        }
    }

    [Serializable]
    public sealed class RotationLevelDocument
    {
        public const string AssetPath = "Assets/YooAssets/DefaultPackage/Config/Json/RotationLevelCfgs.json";
        public const string Address = "Config/RotationLevelCfgs";
        public int version = 1;
        public RotationLevelConfig[] levels = Array.Empty<RotationLevelConfig>();
        public RotationLevelDocument Clone() => new RotationLevelDocument
        { version = version, levels = levels?.Select(l => l?.Clone()).ToArray() };
    }

    public sealed class RotationLevelValidation
    {
        public readonly List<string> Errors = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        public void ThrowIfInvalid()
        {
            if (Errors.Count != 0) throw new FormatException("Rotation关卡配置无效：\n" + string.Join("\n", Errors));
        }
    }

    public static class RotationLevelValidator
    {
        public static RotationLevelValidation Validate(RotationLevelDocument doc)
        {
            var result = new RotationLevelValidation();
            if (doc == null) { result.Errors.Add("配置为空"); return result; }
            if (doc.version != 1) result.Errors.Add("不支持的配置版本：" + doc.version);
            if (doc.levels == null || doc.levels.Length == 0) { result.Errors.Add("至少需要一关"); return result; }
            var levels = new HashSet<string>(StringComparer.Ordinal);
            var phases = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < doc.levels.Length; i++)
            {
                var level = doc.levels[i]; string lp = "第" + (i + 1) + "关";
                if (level == null) { result.Errors.Add(lp + "为空"); continue; }
                if (string.IsNullOrWhiteSpace(level.id) || !levels.Add(level.id)) result.Errors.Add(lp + " ID为空或重复");
                if (string.IsNullOrWhiteSpace(level.name)) result.Errors.Add(lp + "名称为空");
                if (level.phases == null || level.phases.Length == 0) { result.Errors.Add(lp + "至少需要一阶段"); continue; }
                int standard = i < 2 ? 2 : i < 5 ? 3 : i < 10 ? 4 : 5;
                if (level.phases.Length != standard) result.Warnings.Add(lp + "阶段数为" + level.phases.Length + "，生成默认值为" + standard);
                for (int j = 0; j < level.phases.Length; j++)
                {
                    var phase = level.phases[j]; string pp = lp + " / 阶段" + (j + 1);
                    if (phase == null) { result.Errors.Add(pp + "为空"); continue; }
                    if (string.IsNullOrWhiteSpace(phase.id) || !phases.Add(phase.id)) result.Errors.Add(pp + " ID为空或重复");
                    if (string.IsNullOrWhiteSpace(phase.name)) result.Errors.Add(pp + "名称为空");
                    if (phase.style != "geometry" && phase.style != "object") result.Errors.Add(pp + "风格无效");
                    if (phase.goal <= 0 || phase.drops <= 0) result.Errors.Add(pp + "分数和投放次数必须为正整数");
                    if (level.phases[0] != null && (phase.goal != level.Goal || phase.drops != level.Drops)) result.Errors.Add(pp + "与整关预算不一致");
                    if (phase.cells == null || phase.cells.Length == 0) { result.Errors.Add(pp + "轮廓为空"); continue; }
                    var occupied = new HashSet<RotationCell>();
                    foreach (var c in phase.cells)
                    {
                        if (Math.Abs((long)c.x) > 6 || Math.Abs((long)c.y) > 6) result.Errors.Add(pp + "坐标超出-6～6");
                        if (c.x == 0 && c.y == 0) result.Errors.Add(pp + "占用了轴心");
                        if (!occupied.Add(c)) result.Errors.Add(pp + "有重复格子");
                    }
                    var colored = new HashSet<RotationCell>();
                    foreach (var target in phase.colorTargets ?? Array.Empty<RotationColorTarget>())
                    {
                        if (!occupied.Contains(target.Position)) result.Errors.Add(pp + "颜色要求不在轮廓内");
                        if (!colored.Add(target.Position)) result.Errors.Add(pp + "有重复颜色要求");
                        if (!RotationColorTarget.IsValidColor(target.color)) result.Errors.Add(pp + "颜色要求无效：" + target.color);
                    }
                    var previous = j > 0 ? level.phases[j - 1]?.cells : null;
                    if (previous != null && previous.Length > 0)
                    {
                        if (previous.Any(c => !occupied.Contains(c))) result.Warnings.Add(pp + "未包含上一阶段全部格子");
                        if (MeanRadius(phase.cells) <= MeanRadius(previous)) result.Warnings.Add(pp + "平均曼哈顿半径未递增");
                    }
                }
            }
            return result;
        }

        private static double MeanRadius(RotationCell[] cells) => cells.Average(c => Math.Abs((double)c.x) + Math.Abs((double)c.y));
    }
}
