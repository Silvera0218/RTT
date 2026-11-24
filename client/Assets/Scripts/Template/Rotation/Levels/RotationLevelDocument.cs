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
    public struct RotationMineCell : IEquatable<RotationMineCell>
    {
        public int x;
        public int y;
        public int radius;
        public RotationMineCell(int x, int y, int radius) { this.x = x; this.y = y; this.radius = radius; }
        public RotationCell Position => new RotationCell(x, y);
        public bool Equals(RotationMineCell other) => x == other.x && y == other.y && radius == other.radius;
        public override bool Equals(object obj) => obj is RotationMineCell other && Equals(other);
        public override int GetHashCode() => unchecked((x * 397 ^ y) * 397 ^ radius);
    }

    [Serializable]
    public struct RotationInitialBoardCell : IEquatable<RotationInitialBoardCell>
    {
        public int x;
        public int y;
        public string color;
        public bool crate;
        public RotationInitialBoardCell(int x, int y, string color, bool crate = false)
        { this.x = x; this.y = y; this.color = color; this.crate = crate; }
        public RotationCell Position => new RotationCell(x, y);
        public bool Equals(RotationInitialBoardCell other) => x == other.x && y == other.y && color == other.color && crate == other.crate;
        public override bool Equals(object obj) => obj is RotationInitialBoardCell other && Equals(other);
        public override int GetHashCode() => unchecked(((x * 397 ^ y) * 397 ^ (color?.GetHashCode() ?? 0)) * 397 ^ (crate ? 1 : 0));
    }

    [Serializable]
    public sealed class RotationLevelDeckConfig
    {
        public string[] colors = Array.Empty<string>();
        public string[] excludeShapes = Array.Empty<string>();
        // -1 uses the legacy stage-based rule; 0 disables; 1..100 sets exact percentage chance per spawn.
        public int waterPercent = -1;
        public int cementPercent = -1;
        public string firstPieceColor = string.Empty;
        public int dotInterval;
        public int endgameDotThreshold;

        public bool IsDefault => (colors == null || colors.Length == 0)
            && (excludeShapes == null || excludeShapes.Length == 0)
            && waterPercent < 0 && cementPercent < 0
            && string.IsNullOrEmpty(firstPieceColor)
            && dotInterval <= 0 && endgameDotThreshold <= 0;

        public RotationLevelDeckConfig Clone() => new RotationLevelDeckConfig
        {
            colors = colors == null ? Array.Empty<string>() : (string[])colors.Clone(),
            excludeShapes = excludeShapes == null ? Array.Empty<string>() : (string[])excludeShapes.Clone(),
            waterPercent = waterPercent,
            cementPercent = cementPercent,
            firstPieceColor = firstPieceColor ?? string.Empty,
            dotInterval = dotInterval,
            endgameDotThreshold = endgameDotThreshold
        };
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
        public RotationMineCell[] mines = Array.Empty<RotationMineCell>();
        public RotationPhaseConfig Clone() => new RotationPhaseConfig
        {
            id = id, name = name, style = style, goal = goal, drops = drops,
            cells = cells == null ? null : (RotationCell[])cells.Clone(),
            mines = mines == null ? Array.Empty<RotationMineCell>() : (RotationMineCell[])mines.Clone()
        };
    }

    [Serializable]
    public sealed class RotationLevelConfig
    {
        public string id;
        public string name;
        public string axisShape = RotationAxisGeometry.Point;
        // Initial-orientation shaft cells, used only when axisShape is "custom".
        public RotationCell[] axisCells = Array.Empty<RotationCell>();
        public int skyTheme;
        public string torqueMode = string.Empty;
        public int lockTorqueDrops;
        public RotationLevelDeckConfig deck;
        public RotationInitialBoardCell[] initialBoard = Array.Empty<RotationInitialBoardCell>();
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
        public bool IsCwOnly => torqueMode == "cwOnly";
        public bool AllowsDot => deck != null && (deck.dotInterval > 0 || deck.endgameDotThreshold > 0);
        public bool HasCrates => initialBoard != null && initialBoard.Any(c => c.crate);
        public bool HasCustomDeck => deck != null && !deck.IsDefault;
        public bool AllowsWater(bool legacyDefault)
            => deck != null && deck.waterPercent >= 0 ? deck.waterPercent > 0 : legacyDefault;
        public bool AllowsCement(bool legacyDefault)
            => deck != null && deck.cementPercent >= 0 ? deck.cementPercent > 0 : legacyDefault;
        public double WaterChance(bool legacyDefault, int legacyDenominator)
            => deck != null && deck.waterPercent >= 0 ? deck.waterPercent / 100.0
                : legacyDefault ? 1.0 / legacyDenominator : 0.0;
        public double CementChance(bool legacyDefault, int legacyDenominator)
            => deck != null && deck.cementPercent >= 0 ? deck.cementPercent / 100.0
                : legacyDefault ? 1.0 / legacyDenominator : 0.0;
        public RotationLevelConfig Clone() => new RotationLevelConfig
        {
            id = id, name = name, axisShape = axisShape,
            axisCells = axisCells == null ? Array.Empty<RotationCell>() : (RotationCell[])axisCells.Clone(),
            skyTheme = skyTheme,
            torqueMode = torqueMode ?? string.Empty,
            lockTorqueDrops = lockTorqueDrops,
            deck = deck?.Clone(),
            initialBoard = initialBoard == null ? Array.Empty<RotationInitialBoardCell>() : (RotationInitialBoardCell[])initialBoard.Clone(),
            phases = phases?.Select(p => p?.Clone()).ToArray()
        };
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
            // Solid 5-cell C/bowl centred on the origin so (0,0) can never be occupied by blocks.
            Turns(-1,1, 1,1, -1,0, 0,0, 1,0)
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
                if (level.skyTheme < 0 || level.skyTheme > 3) result.Errors.Add(lp + "天空主题无效：" + level.skyTheme);
                if (!string.IsNullOrEmpty(level.torqueMode) && level.torqueMode != "normal" && level.torqueMode != "cwOnly")
                    result.Errors.Add(lp + "旋转模式无效：" + level.torqueMode);
                if (level.lockTorqueDrops < 0) result.Errors.Add(lp + "锁轴步数不能为负");
                if (level.deck != null && !level.deck.IsDefault)
                {
                    if (level.deck.waterPercent < -1 || level.deck.waterPercent > 100) result.Errors.Add(lp + "水玻璃概率无效");
                    if (level.deck.cementPercent < -1 || level.deck.cementPercent > 100) result.Errors.Add(lp + "水泥概率无效");
                    if (level.deck.waterPercent >= 0 && level.deck.cementPercent >= 0 && level.deck.waterPercent + level.deck.cementPercent > 100)
                        result.Errors.Add(lp + "水玻璃与水泥概率之和超过100");
                    if (level.deck.dotInterval < 0 || level.deck.endgameDotThreshold < 0) result.Errors.Add(lp + "小豆参数不能为负");
                    var validTypes = new HashSet<string>(StringComparer.Ordinal) { "I", "O", "T", "L", "J", "S", "Z" };
                    if (level.deck.colors != null)
                        foreach (var col in level.deck.colors)
                            if (!validTypes.Contains(col)) result.Errors.Add(lp + "发牌颜色无效：" + col);
                    if (level.deck.excludeShapes != null)
                    {
                        var excluded = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var sh in level.deck.excludeShapes)
                        {
                            if (!validTypes.Contains(sh)) result.Errors.Add(lp + "排除形状无效：" + sh);
                            excluded.Add(sh);
                        }
                        if (excluded.Count >= validTypes.Count) result.Errors.Add(lp + "不能排除全部基础形状");
                    }
                    if (!string.IsNullOrEmpty(level.deck.firstPieceColor)
                        && !validTypes.Contains(level.deck.firstPieceColor)
                        && level.deck.firstPieceColor != "water"
                        && level.deck.firstPieceColor != "cement")
                        result.Errors.Add(lp + "首块颜色无效：" + level.deck.firstPieceColor);
                }
                var seededCells = new HashSet<RotationCell>();
                var crateCells = new List<RotationCell>();
                if (level.initialBoard != null && level.initialBoard.Length > 0)
                {
                    var validColors = new HashSet<string>(StringComparer.Ordinal) { "I", "O", "T", "L", "J", "S", "Z", "water", "cement", "crate" };
                    foreach (var cell in level.initialBoard)
                    {
                        if (Math.Abs((long)cell.x) > 6 || Math.Abs((long)cell.y) > 6) result.Errors.Add(lp + "预置方块越界");
                        if (axisCells.Contains(cell.Position)) result.Errors.Add(lp + "预置方块占用转轴");
                        if (!seededCells.Add(cell.Position)) result.Errors.Add(lp + "预置方块重复");
                        if (!cell.crate && !validColors.Contains(cell.color ?? "")) result.Errors.Add(lp + "预置方块颜色无效：" + cell.color);
                        if (cell.crate) crateCells.Add(cell.Position);
                    }
                }
                if (level.phases == null || level.phases.Length == 0) { result.Errors.Add(lp + "至少需要一阶段"); continue; }
                var allMines = new List<RotationMineCell>();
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
                    if (phase.mines != null && phase.mines.Length > 0)
                    {
                        var seenM = new HashSet<RotationCell>();
                        foreach (var m in phase.mines)
                        {
                            if (!occupied.Contains(m.Position)) result.Errors.Add(pp + "引爆雷不在轮廓内");
                            if (m.radius <= 0 || m.radius > 3 || !seenM.Add(m.Position)) result.Errors.Add(pp + "引爆雷配置无效或重复");
                            if (seededCells.Contains(m.Position)) result.Warnings.Add(pp + "引爆雷(" + m.x + "," + m.y + ")与预置方块重叠");
                            allMines.Add(m);
                        }
                    }
                    var previous = j > 0 ? level.phases[j - 1]?.cells : null;
                    if (previous != null && previous.Length > 0)
                    {
                        if (previous.Any(c => !occupied.Contains(c))) result.Warnings.Add(pp + "未包含上一阶段全部格子");
                        if (MeanRadius(phase.cells) <= MeanRadius(previous)) result.Warnings.Add(pp + "平均曼哈顿半径未递增");
                    }
                }
                if (crateCells.Count > 0)
                {
                    if (allMines.Count == 0)
                        result.Warnings.Add(lp + "包含预置木箱但未配置引爆雷");
                    else
                        foreach (var crate in crateCells)
                        {
                            bool covered = allMines.Any(m => Math.Max(Math.Abs(crate.x - m.x), Math.Abs(crate.y - m.y)) <= m.radius);
                            if (!covered)
                                result.Warnings.Add(lp + "预置木箱(" + crate.x + "," + crate.y + ")不在任何引爆雷爆炸范围内");
                        }
                }
            }
            return result;
        }

        private static double MeanRadius(RotationCell[] cells) => cells.Average(c => Math.Abs((double)c.x) + Math.Abs((double)c.y));
    }
}
