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
    public sealed class RotationPhaseConfig
    {
        public string id;
        public string name;
        public string style = "geometry";
        public int goal;
        public int drops;
        public RotationCell[] cells = Array.Empty<RotationCell>();
        public RotationPhaseConfig Clone() => new RotationPhaseConfig
        { id = id, name = name, style = style, goal = goal, drops = drops, cells = cells == null ? null : (RotationCell[])cells.Clone() };
    }

    [Serializable]
    public sealed class RotationLevelConfig
    {
        public string id;
        public string name;
        public string axisShape = RotationAxisGeometry.Point;
        // Initial-orientation shaft cells, used only when axisShape is "custom".
        public RotationCell[] axisCells = Array.Empty<RotationCell>();
        public RotationPhaseConfig[] phases = Array.Empty<RotationPhaseConfig>();
        public int Goal => phases[0].goal; // Legacy score budget; only v1 validation/editor export reads this.
        public int TargetCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < phases.Length; i++) count = checked(count + phases[i].cells.Length);
                return count;
            }
        }
        public int Drops => phases[0].drops;
        public RotationLevelConfig Clone() => new RotationLevelConfig
        { id = id, name = name, axisShape = axisShape, axisCells = axisCells == null ? Array.Empty<RotationCell>() : (RotationCell[])axisCells.Clone(),
            phases = phases?.Select(p => p?.Clone()).ToArray() };
        public bool HasCustomAxis => axisShape == RotationAxisGeometry.Custom;
        // Cached by shape name and axisCells (reference, plus contents for custom shafts edited in place by Undo).
        [NonSerialized] private string cachedAxisShape;
        [NonSerialized] private RotationCell[] cachedAxisSource, cachedAxisCopy;
        [NonSerialized] private RotationCell[][] cachedAxisTurns;
        [NonSerialized] private RotationCell[] cachedAxisFootprint;
        /// <summary>Shaft cells for a saved orientation. Shared arrays: never mutate.</summary>
        public RotationCell[] AxisCells(int turns = 0) { EnsureAxis(); return cachedAxisTurns[(turns % 4 + 4) % 4]; }
        /// <summary>Union of the four shaft orientations; outlines cannot use these cells.</summary>
        public RotationCell[] AxisFootprint() { EnsureAxis(); return cachedAxisFootprint; }
        /// <summary>Only record orientation when rotation changes the shaft's occupied cells.</summary>
        public bool AxisNeedsOrientation
        {
            get
            {
                EnsureAxis();
                return cachedAxisFootprint.Length != cachedAxisTurns[0].Length;
            }
        }
        private void EnsureAxis()
        {
            if (cachedAxisTurns != null && cachedAxisShape == axisShape && ReferenceEquals(cachedAxisSource, axisCells)
                && (!HasCustomAxis || axisCells == null || axisCells.SequenceEqual(cachedAxisCopy))) return;
            cachedAxisShape = axisShape; cachedAxisSource = axisCells;
            cachedAxisCopy = axisCells == null ? Array.Empty<RotationCell>() : (RotationCell[])axisCells.Clone();
            cachedAxisTurns = HasCustomAxis ? RotationAxisGeometry.BuildTurns(axisCells ?? Array.Empty<RotationCell>()) : RotationAxisGeometry.PresetTurns(axisShape);
            cachedAxisFootprint = RotationAxisGeometry.Footprint(cachedAxisTurns);
        }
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

    /// <summary>
    /// Solid shaft shapes centred on the origin. The shaft turns with the board (one counter-clockwise turn per
    /// positive board rotation), while outlines stay fixed, so outlines must avoid every orientation's cells.
    /// Returned arrays are shared and must never be mutated.
    /// </summary>
    public static class RotationAxisGeometry
    {
        public const string Point = "point";
        public const string Custom = "custom";
        /// <summary>Custom shaft cells must stay within -CustomRadius..CustomRadius on both axes.</summary>
        public const int CustomRadius = 3;
        // Preset order is also the Level Editor popup order; "custom" is listed after them.
        public static readonly string[] Shapes = { Point, "bar", "T", "cross", "L", "Z", "C" };
        public static readonly string[] DisplayNames = { "单点", "一字", "T形", "十字", "L形", "Z形", "C形" };
        private static readonly RotationCell[][][] Orientations =
        {
            Turns(0,0),
            Turns(-1,0, 0,0, 1,0),
            Turns(-1,0, 0,0, 1,0, 0,-1),
            Turns(0,0, -1,0, 1,0, 0,-1, 0,1),
            Turns(0,1, 0,0, 0,-1, 1,-1),
            Turns(-1,1, 0,1, 0,0, 0,-1, 1,-1),
            // Hollow 3x3 C opening to +x; the free centre is reachable only through the opening.
            Turns(1,1, 0,1, -1,1, -1,0, -1,-1, 0,-1, 1,-1)
        };
        private static readonly RotationCell[][] Footprints = Orientations.Select(Footprint).ToArray();
        private static RotationCell[][] Turns(params int[] values)
            => BuildTurns(Enumerable.Range(0, values.Length / 2).Select(i => new RotationCell(values[i * 2], values[i * 2 + 1])).ToArray());
        /// <summary>Builds the four counter-clockwise orientations of initial-orientation shaft cells.</summary>
        public static RotationCell[][] BuildTurns(RotationCell[] cells)
        {
            var turns = new RotationCell[4][];
            turns[0] = (RotationCell[])cells.Clone();
            for (int i = 1; i < 4; i++) turns[i] = turns[i - 1].Select(c => new RotationCell(-c.y, c.x)).ToArray();
            return turns;
        }
        public static RotationCell[] Footprint(RotationCell[][] turns) => turns.SelectMany(c => c).Distinct().ToArray();
        private static int Index(string shape) => Math.Max(0, Array.IndexOf(Shapes, shape));
        public static bool IsPreset(string shape) => Array.IndexOf(Shapes, shape) >= 0;
        public static bool IsValid(string shape) => shape == Custom || IsPreset(shape);
        public static string DisplayName(string shape) => shape == Custom ? "自定义" : DisplayNames[Index(shape)];
        /// <summary>Preset orientations. Unknown, empty or custom names fall back to the single-point shaft.</summary>
        public static RotationCell[][] PresetTurns(string shape) => Orientations[Index(shape)];
        /// <summary>Preset cells for a saved orientation. Custom shafts are read through RotationLevelConfig.AxisCells.</summary>
        public static RotationCell[] Cells(string shape, int turns = 0) => Orientations[Index(shape)][(turns % 4 + 4) % 4];
        /// <summary>True when every cell is 4-connected to the others.</summary>
        public static bool IsConnected(RotationCell[] cells)
        {
            if (cells == null || cells.Length <= 1) return true;
            var remaining = new HashSet<RotationCell>(cells); var queue = new Queue<RotationCell>();
            queue.Enqueue(cells[0]); remaining.Remove(cells[0]);
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                foreach (var n in new[] { new RotationCell(c.x + 1, c.y), new RotationCell(c.x - 1, c.y), new RotationCell(c.x, c.y + 1), new RotationCell(c.x, c.y - 1) })
                    if (remaining.Remove(n)) queue.Enqueue(n);
            }
            return remaining.Count == 0;
        }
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
                if (!string.IsNullOrEmpty(level.axisShape) && !RotationAxisGeometry.IsValid(level.axisShape)) result.Errors.Add(lp + "转轴形状无效：" + level.axisShape);
                else if (level.HasCustomAxis)
                {
                    var shaft = level.axisCells ?? Array.Empty<RotationCell>();
                    int r = RotationAxisGeometry.CustomRadius;
                    if (shaft.Length == 0) result.Errors.Add(lp + "自定义转轴为空");
                    if (shaft.Any(c => Math.Abs((long)c.x) > r || Math.Abs((long)c.y) > r)) result.Errors.Add(lp + "自定义转轴超出-" + r + "～" + r);
                    if (shaft.Distinct().Count() != shaft.Length) result.Errors.Add(lp + "自定义转轴有重复格子");
                    if (!RotationAxisGeometry.IsConnected(shaft)) result.Warnings.Add(lp + "自定义转轴不连通");
                }
                var axisCells = new HashSet<RotationCell>(level.AxisCells(0));
                if (level.phases == null || level.phases.Length == 0) { result.Errors.Add(lp + "至少需要一阶段"); continue; }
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
                        else if (axisCells.Contains(c)) result.Errors.Add(pp + "占用了转轴格(" + c.x + "," + c.y + ")");
                        if (!occupied.Add(c)) result.Errors.Add(pp + "有重复格子");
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
