using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;

namespace Rotation.Battle
{
    internal static class RotationBattleGeometry
    {
        internal static void SpreadOrientation(IReadOnlyList<RotationBoardCell> board, out double start, out int direction)
        {
            double x = 0, y = 0;
            foreach (var cell in board) { x += cell.x; y += cell.y; }
            direction = x > 0 || x == 0 && y >= 0 ? -1 : 1;
            start = x != 0 || y != 0 ? Math.Atan2(y, x) : Math.PI / 2;
        }
        internal static double SpreadAngle(RotationCell point, double start, int direction)
        {
            double angle = direction * (Math.Atan2(point.y, point.x) - start);
            return (angle % (2 * Math.PI) + 2 * Math.PI) % (2 * Math.PI);
        }
        internal static readonly RotationCell[] Neighbours =
        { new RotationCell(1,0), new RotationCell(-1,0), new RotationCell(0,1), new RotationCell(0,-1) };
        internal static readonly int[] Kicks = { 0, -1, 1, -2, 2 };
        internal static readonly RotationCell[] LineDirections = { new RotationCell(1, 0), new RotationCell(0, 1) };
        internal static readonly RotationCell[] SpreadDirections =
        { new RotationCell(1,0), new RotationCell(-1,0), new RotationCell(0,1), new RotationCell(0,-1),
            new RotationCell(1,1), new RotationCell(1,-1), new RotationCell(-1,1), new RotationCell(-1,-1) };
        internal static HashSet<RotationCell> Occupied(IEnumerable<RotationBoardCell> board)
        {
            var set = new HashSet<RotationCell>(board.Select(c => c.Position));
            set.Add(new RotationCell(0, 0)); return set;
        }
        internal static List<List<RotationBoardCell>> ColorGroups(IEnumerable<RotationBoardCell> cells)
        {
            var remaining = cells.ToDictionary(c => c.Position);
            var groups = new List<List<RotationBoardCell>>();
            foreach (var start in cells)
            {
                if (!remaining.Remove(start.Position)) continue;
                var group = new List<RotationBoardCell> { start };
                for (int i = 0; i < group.Count; i++)
                    foreach (var d in Neighbours)
                    {
                        var p = new RotationCell(group[i].x + d.x, group[i].y + d.y);
                        if (remaining.TryGetValue(p, out var cell) && cell.color == start.color)
                        { remaining.Remove(p); group.Add(cell); }
                    }
                groups.Add(group);
            }
            return groups;
        }
        internal static List<List<RotationBoardCell>> Lines(IEnumerable<RotationBoardCell> cells, int minimum)
        {
            var map = cells.ToDictionary(c => c.Position);
            var result = new List<List<RotationBoardCell>>();
            foreach (var c in cells)
                foreach (var d in LineDirections)
                {
                    if (map.TryGetValue(new RotationCell(c.x - d.x, c.y - d.y), out var previous) && previous.color == c.color) continue;
                    var line = new List<RotationBoardCell>();
                    var p = c.Position;
                    while (map.TryGetValue(p, out var next) && next.color == c.color)
                    { line.Add(next); p = new RotationCell(p.x + d.x, p.y + d.y); }
                    if (line.Count >= minimum) result.Add(line);
                }
            return result;
        }
        internal static bool Enclosed(List<RotationBoardCell> board, RotationCell[] target)
        {
            if (board.Count == 0) return false;
            var blocked = Occupied(board);
            var missing = target.Where(c => !blocked.Contains(c)).ToArray();
            if (missing.Length == 0) return false;
            var all = blocked.Concat(missing).ToArray();
            int minX = all.Min(c => c.x) - 1, maxX = all.Max(c => c.x) + 1;
            int minY = all.Min(c => c.y) - 1, maxY = all.Max(c => c.y) + 1;
            var start = new RotationCell(minX, minY);
            var visited = new HashSet<RotationCell> { start };
            var queue = new List<RotationCell> { start };
            for (int i = 0; i < queue.Count; i++)
                foreach (var d in Neighbours)
                {
                    var p = new RotationCell(queue[i].x + d.x, queue[i].y + d.y);
                    if (p.x < minX || p.x > maxX || p.y < minY || p.y > maxY || blocked.Contains(p) || !visited.Add(p)) continue;
                    queue.Add(p);
                }
            return missing.Any(c => !visited.Contains(c));
        }
        internal static bool Unreachable(List<RotationBoardCell> board, RotationCell[] target, int spawnY, RotationBattleRules rules)
        {
            var rotated = board.Select(c => c.Clone()).ToList();
            var visited = new HashSet<(int x, int y, int r)>();
            var queue = new List<(int x, int y, int r)>();
            for (int turn = 0; turn < 4; turn++)
            {
                var occupied = Occupied(rotated);
                var missing = new HashSet<RotationCell>(target.Where(c => !occupied.Contains(c)));
                foreach (string type in RotationShapes.Types)
                {
                    var shapes = RotationShapes.SharedOrientations(type);
                    visited.Clear(); queue.Clear();
                    void Add(int x, int y, int r)
                    {
                        var pose = (x, y, r);
                        if (visited.Contains(pose)) return;
                        foreach (var cell in shapes[r])
                            if (!rules.InBounds(cell.x + x, cell.y + y) || occupied.Contains(new RotationCell(cell.x + x, cell.y + y))) return;
                        visited.Add(pose); queue.Add(pose);
                    }
                    Add(0, spawnY, 0);
                    for (int i = 0; i < queue.Count && missing.Count > 0; i++)
                    {
                        var p = queue[i];
                        foreach (var c in shapes[p.r]) missing.Remove(new RotationCell(c.x + p.x, c.y + p.y));
                        foreach (var d in Neighbours) Add(p.x + d.x, p.y + d.y, p.r);
                        foreach (int kick in Kicks) Add(p.x + kick, p.y, (p.r + 1) % 4);
                    }
                    if (missing.Count == 0) return false;
                }
                foreach (var c in rotated) { int x = c.x; c.x = -c.y; c.y = x; }
            }
            return true;
        }
    }
}
