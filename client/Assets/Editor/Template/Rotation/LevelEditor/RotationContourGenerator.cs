using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;

namespace Rotation.LevelEditor
{
    /// <summary>v5 feature analysis and ordering, with exact-count partitions for editor-generated phases.</summary>
    public static partial class RotationContourGenerator
    {
        private static readonly RotationCell[] Directions = { new RotationCell(1, 0), new RotationCell(-1, 0), new RotationCell(0, 1), new RotationCell(0, -1) };
        public sealed class Metrics
        {
            public int CellCount, MaxManhattanRadius, MinManhattanRadius;
            public double AverageManhattanRadius, AverageEuclideanRadius;
        }
        private sealed class Features
        {
            public readonly double[] Sectors = Enumerable.Repeat(1d, 8).ToArray();
            public double AverageSector, Aspect, DiagonalRatio;
            public bool Horizontal, Central;
        }
        private sealed class Unit
        {
            public RotationCell[] Members;
            public double Dm, Score;
        }
        public sealed class GeneratedPhase
        {
            public string Name;
            public RotationCell[] Cells;
            public Metrics Metrics;
            public int AddedCells;
        }

        private static int Distance(RotationCell c) => Math.Abs(c.x) + Math.Abs(c.y);
        private static double Euclidean(RotationCell c) => Math.Sqrt(c.x * c.x + c.y * c.y);
        private static int Sector(RotationCell c) => (int)Math.Floor((Math.Atan2(c.y, c.x) + Math.PI) / (2 * Math.PI) * 8) % 8;
        private static RotationCell Add(RotationCell a, RotationCell b) => new RotationCell(a.x + b.x, a.y + b.y);
        private static bool Origin(RotationCell c) => c.x == 0 && c.y == 0;
        private static int Round(double n) => (int)Math.Floor(n + .5);
        // Authoring suggestion only; existing levels retain their own phase counts.
        public static int PhaseCountForLevel(int level) => level <= 2 ? 2 : level <= 5 ? 3 : level <= 10 ? 4 : 7;
        public static RotationCell[] Sanitize(IEnumerable<RotationCell> cells, int bound = 6) => (cells ?? Enumerable.Empty<RotationCell>())
            .Where(c => !Origin(c) && Math.Abs((long)c.x) <= bound && Math.Abs((long)c.y) <= bound).Distinct().OrderByDescending(c => c.y).ThenBy(c => c.x).ToArray();
        public static Metrics ComputeMetrics(IEnumerable<RotationCell> cells)
        {
            var cs = Sanitize(cells);
            if (cs.Length == 0) return new Metrics();
            return new Metrics { CellCount = cs.Length, AverageManhattanRadius = Math.Round(cs.Average(Distance), 2, MidpointRounding.AwayFromZero),
                AverageEuclideanRadius = Math.Round(cs.Average(Euclidean), 2, MidpointRounding.AwayFromZero), MaxManhattanRadius = cs.Max(Distance), MinManhattanRadius = cs.Min(Distance) };
        }
        private static Features Analyze(IEnumerable<RotationCell> cells)
        {
            var cs = Sanitize(cells); var set = new HashSet<RotationCell>(cs); var f = new Features();
            int maxX = 1, maxY = 1, diagonal = 0, horizontal = 0, nonzeroX = 0, central = 0;
            foreach (var c in cs)
            {
                f.Sectors[Sector(c)] = Math.Max(f.Sectors[Sector(c)], Distance(c));
                maxX = Math.Max(maxX, Math.Abs(c.x)); maxY = Math.Max(maxY, Math.Abs(c.y));
                if (Math.Abs(c.x) == Math.Abs(c.y)) diagonal++;
                if (c.x != 0) { nonzeroX++; if (set.Contains(new RotationCell(-c.x, c.y))) horizontal++; }
                if (set.Contains(new RotationCell(-c.x, -c.y))) central++;
            }
            f.AverageSector = Math.Max(1, f.Sectors.Average()); f.Aspect = (double)maxX / maxY;
            f.DiagonalRatio = cs.Length == 0 ? 0 : (double)diagonal / cs.Length;
            f.Horizontal = nonzeroX == 0 || (double)horizontal / nonzeroX >= .72;
            f.Central = cs.Length != 0 && (double)central / cs.Length >= .85;
            return f;
        }
        private static List<RotationCell> Enclosed(HashSet<RotationCell> occupied, int bound = 6)
        {
            int limit = bound + 1; var blocked = new HashSet<RotationCell>(occupied) { new RotationCell(0, 0) };
            var start = new RotationCell(-limit, -limit); var outside = new HashSet<RotationCell> { start }; var queue = new List<RotationCell> { start };
            for (int i = 0; i < queue.Count; i++) foreach (var d in Directions)
            {
                var next = Add(queue[i], d);
                if (Math.Abs(next.x) <= limit && Math.Abs(next.y) <= limit && !blocked.Contains(next) && outside.Add(next)) queue.Add(next);
            }
            var result = new List<RotationCell>();
            for (int y = -bound; y <= bound; y++) for (int x = -bound; x <= bound; x++)
            { var c = new RotationCell(x, y); if (!blocked.Contains(c) && !outside.Contains(c)) result.Add(c); }
            return result;
        }
        private static RotationCell[] InnerRing() => new[] { new RotationCell(-1, 1), new RotationCell(0, 1), new RotationCell(1, 1),
            new RotationCell(-1, 0), new RotationCell(1, 0), new RotationCell(-1, -1), new RotationCell(0, -1), new RotationCell(1, -1) };

        public static RotationCell[] Expand(IEnumerable<RotationCell> cells, int targetCells = 0, int maxCoord = 5)
        {
            var current = Sanitize(cells).ToList(); if (current.Count == 0) current.AddRange(InnerRing());
            maxCoord = Math.Max(3, Math.Min(6, maxCoord)); if (targetCells == 0) targetCells = current.Count + 8;
            var f = Analyze(current); var occupied = new HashSet<RotationCell>(current);
            for (int safety = 0; current.Count < targetCells && safety < 120; safety++)
            {
                var candidates = new List<Unit>(); var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int y = -maxCoord; y <= maxCoord; y++) for (int x = -maxCoord; x <= maxCoord; x++)
                {
                    var c = new RotationCell(x, y); if (Origin(c) || occupied.Contains(c)) continue;
                    var group = new List<RotationCell> { c };
                    if (f.Central)
                    {
                        group.Add(new RotationCell(-x, -y));
                        if (f.Horizontal) { group.Add(new RotationCell(-x, y)); group.Add(new RotationCell(x, -y)); }
                        group = group.Where(p => !Origin(p) && !occupied.Contains(p)).Distinct().ToList();
                    }
                    else if (f.Horizontal && x != 0 && !occupied.Contains(new RotationCell(-x, y)))
                        group = new List<RotationCell> { new RotationCell(Math.Abs(x), y), new RotationCell(-Math.Abs(x), y) };
                    string groupKey = string.Join(";", group.Select(p => p.x + "," + p.y).OrderBy(k => k, StringComparer.Ordinal));
                    if (!seen.Add(groupKey) || !group.All(p => Directions.Any(d => occupied.Contains(Add(p, d))))) continue;
                    double bias = f.Sectors[Sector(c)] / f.AverageSector;
                    double aspect = f.Aspect > 1.25 ? Math.Abs(y) * .35 : f.Aspect < .8 ? Math.Abs(x) * .35 : 0;
                    double diagonal = f.DiagonalRatio > .32 ? Math.Abs(Math.Abs(x) - Math.Abs(y)) * .18 : 0;
                    candidates.Add(new Unit { Members = group.ToArray(), Dm = Distance(c), Score = Distance(c) / Math.Max(.75, Math.Min(1.35, bias)) + aspect + diagonal + Euclidean(c) * .08 });
                }
                if (candidates.Count == 0) break;
                candidates = candidates.OrderBy(c => c.Score).ThenBy(c => c.Dm).ToList();
                var chosen = candidates.FirstOrDefault(c => { var test = new HashSet<RotationCell>(occupied); test.UnionWith(c.Members); return Enclosed(test, maxCoord).Count == 0; }) ?? candidates[0];
                foreach (var p in chosen.Members) if (occupied.Add(p)) current.Add(p);
            }
            return Sanitize(current, maxCoord);
        }

        public static GeneratedPhase[] GeneratePhases(IEnumerable<RotationCell> targetCells, int phaseCount = 3, string baseName = "", bool autoExpandSmall = false)
        {
            // Each generated phase adds at least two cells; the 13x13 grid has 168 usable cells.
            if (phaseCount < 1 || phaseCount > 84) throw new ArgumentOutOfRangeException(nameof(phaseCount), "生成阶段数须为1～84；每阶段至少增加2格，实际容量还取决于轮廓和对称分组。");
            int count = phaseCount; var final = Sanitize(targetCells);
            if (final.Length == 0) throw new InvalidOperationException("终态轮廓为空，请先绘制轮廓或选择母版。");
            int minimumFinal = count == 1 ? final.Length : 8 + (count - 1) * 4;
            if (autoExpandSmall && final.Length < minimumFinal) final = Expand(final, Math.Min(168, minimumFinal), 6);
            if (count == 1) return new[] { new GeneratedPhase { Name = "阶段1", Cells = final, Metrics = ComputeMetrics(final), AddedCells = final.Length } };
            if (final.Length < count * 2) throw new InvalidOperationException("终态仅有" + final.Length + "格，无法生成" + count + "个每阶段至少增加2格的阶段；请减少阶段数或允许扩展终态。");
            var finalSet = new HashSet<RotationCell>(final); var f = Analyze(final);
            int minDm = final.Min(Distance); var geo = new Dictionary<RotationCell, int>(); var queue = new List<RotationCell>();
            foreach (var c in final) if (Distance(c) <= Math.Max(2, minDm)) { geo[c] = Distance(c); queue.Add(c); }
            for (int i = 0; i < queue.Count; i++) foreach (var d in Directions)
            { var next = Add(queue[i], d); if (finalSet.Contains(next) && !geo.ContainsKey(next)) { geo[next] = geo[queue[i]] + 1; queue.Add(next); } }
            Func<RotationCell, double> score = c => .75 * Distance(c) + .15 * (Distance(c) / Math.Max(1, f.Sectors[Sector(c)]) * f.AverageSector)
                + .10 * (geo.TryGetValue(c, out int distance) ? distance : Distance(c) + 2) + .03 * Euclidean(c);
            var units = new List<Unit>(); var visited = new HashSet<RotationCell>();
            foreach (var c in final)
            {
                if (!visited.Add(c)) continue;
                var members = new List<RotationCell> { c }; var others = new List<RotationCell>();
                if (f.Horizontal && f.Central) { others.Add(new RotationCell(-c.x, c.y)); others.Add(new RotationCell(c.x, -c.y)); others.Add(new RotationCell(-c.x, -c.y)); }
                else if (f.Central) others.Add(new RotationCell(-c.x, -c.y));
                else if (f.Horizontal && c.x != 0) others.Add(new RotationCell(-c.x, c.y));
                foreach (var p in others) if (finalSet.Contains(p) && visited.Add(p)) members.Add(p);
                units.Add(new Unit { Members = members.ToArray(), Dm = members.Average(Distance), Score = members.Min(score) });
            }
            var ordered = new List<Unit>(); var grown = new HashSet<RotationCell> { new RotationCell(0, 0) };
            Func<Unit, bool> connected = u => u.Members.Any(p => Directions.Any(d => grown.Contains(Add(p, d))));
            while (units.Count != 0)
            {
                // OrderBy is stable like modern JS Array.sort. Distances here are integer/half-integer shells.
                units = units.OrderBy(u => u.Dm).ThenBy(u => connected(u) ? 0 : 1).ThenBy(u => u.Score).ToList();
                var next = units[0]; units.RemoveAt(0); ordered.Add(next); grown.UnionWith(next.Members);
            }
            // Partition complete symmetry groups. Backtracking prevents an early large group from
            // consuming cells needed by later phases; memoization bounds the search by grid size.
            int total = final.Length;
            var sizes = new int[ordered.Count + 1];
            var radii = new long[ordered.Count + 1];
            for (int i = 0; i < ordered.Count; i++)
            {
                sizes[i + 1] = sizes[i] + ordered[i].Members.Length;
                radii[i + 1] = radii[i] + ordered[i].Members.Sum(Distance);
            }
            var cuts = new int[count];
            var failed = new HashSet<(int, int)>();
            bool CanGrow(int from, int to) => sizes[to] - sizes[from] >= 2
                && (from == 0 || radii[to] * sizes[from] > radii[from] * sizes[to]);
            bool Partition(int from, int remaining)
            {
                if (failed.Contains((from, remaining))) return false;
                int phase = count - remaining;
                if (remaining == 1)
                {
                    if (!CanGrow(from, ordered.Count)) return false;
                    cuts[phase] = ordered.Count; return true;
                }
                double target = sizes[from] + (double)(total - sizes[from]) / remaining;
                var candidates = Enumerable.Range(from + 1, ordered.Count - from)
                    .Where(to => ordered.Count - to >= remaining - 1 && total - sizes[to] >= (remaining - 1) * 2 && CanGrow(from, to))
                    .OrderBy(to => Math.Abs(sizes[to] - target));
                foreach (int to in candidates)
                    if (Partition(to, remaining - 1)) { cuts[phase] = to; return true; }
                failed.Add((from, remaining)); return false;
            }
            if (!Partition(0, count)) throw new InvalidOperationException("当前终态的格数、半径或对称分组无法切分为" + count + "个递增阶段；请减少阶段数、调整终态或手工编排。");
            var result = new List<GeneratedPhase>(); var accumulated = new HashSet<RotationCell>(); int cursor = 0, previousCount = 0;
            for (int i = 0; i < count; i++)
            {
                while (cursor < cuts[i]) accumulated.UnionWith(ordered[cursor++].Members);
                var cells = Sanitize(accumulated);
                result.Add(new GeneratedPhase { Name = i == count - 1 && !string.IsNullOrEmpty(baseName) ? baseName : "阶段" + (i + 1),
                    Cells = cells, Metrics = ComputeMetrics(cells), AddedCells = cells.Length - previousCount });
                previousCount = accumulated.Count;
            }
            return result.ToArray();
        }
    }
}
