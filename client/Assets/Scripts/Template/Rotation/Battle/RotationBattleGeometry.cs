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
        // A relaxed single-cell search proves enclosure only; narrow paths are not proof that
        // every future piece is unusable. Water may also move diagonally while filling gaps.
        internal static bool HasEnclosedTarget(HashSet<RotationCell> occupied, RotationCell[] target,
            RotationBattleRules rules, bool water, List<RotationCell> activeCells,
            ref byte[] marks, ref int[] queue)
        {
            int missing = 0;
            foreach (var cell in target) if (!occupied.Contains(cell)) missing++;
            if (missing == 0) return false;
            int width = rules.MaxX - rules.MinX + 1;
            int capacity = checked(width * (rules.MaxY - rules.MinY + 1));
            if (marks.Length < capacity) { marks = new byte[capacity]; queue = new int[capacity]; }
            else Array.Clear(marks, 0, capacity);
            // Reuse a dense board-sized flood buffer. No hash nodes/iterators per visited cell.
            var visited = marks; var pending = queue; int count = 0;
            int Index(int x, int y) => (y - rules.MinY) * width + x - rules.MinX;
            foreach (var cell in occupied)
                if (rules.InBounds(cell.x, cell.y)) visited[Index(cell.x, cell.y)] = 1;
            foreach (var cell in target)
            {
                if (!rules.InBounds(cell.x, cell.y)) return true;
                visited[Index(cell.x, cell.y)] |= 4;
            }
            void Visit(int x, int y)
            {
                if (!rules.InBounds(x, y)) return;
                int index = Index(x, y);
                if ((visited[index] & 3) != 0) return;
                if ((visited[index] & 4) != 0) missing--;
                visited[index] |= 2; pending[count++] = index;
            }
            // Use every boundary, not just the current inlet: later board turns change entry sides.
            for (int x = rules.MinX; x <= rules.MaxX; x++) { Visit(x, rules.MinY); Visit(x, rules.MaxY); }
            for (int y = rules.MinY; y <= rules.MaxY; y++) { Visit(rules.MinX, y); Visit(rules.MaxX, y); }
            // A saved falling piece or a tool may already have placed a piece inside a cavity.
            foreach (var cell in activeCells) Visit(cell.x, cell.y);
            var directions = water ? SpreadDirections : Neighbours;
            for (int i = 0; i < count && missing > 0; i++)
            {
                int x = pending[i] % width + rules.MinX, y = pending[i] / width + rules.MinY;
                foreach (var direction in directions) Visit(x + direction.x, y + direction.y);
            }
            return missing > 0;
        }
        internal static RotationCell[] FindEnclosedTargets(HashSet<RotationCell> occupied, RotationCell[] target,
            RotationBattleRules rules, bool water, List<RotationCell> activeCells,
            ref byte[] marks, ref int[] queue)
        {
            if (target == null || target.Length == 0) return Array.Empty<RotationCell>();
            int width = rules.MaxX - rules.MinX + 1;
            int capacity = checked(width * (rules.MaxY - rules.MinY + 1));
            if (marks.Length < capacity) { marks = new byte[capacity]; queue = new int[capacity]; }
            else Array.Clear(marks, 0, capacity);
            var visited = marks; var pending = queue; int count = 0;
            int Index(int x, int y) => (y - rules.MinY) * width + x - rules.MinX;
            foreach (var cell in occupied)
                if (rules.InBounds(cell.x, cell.y)) visited[Index(cell.x, cell.y)] = 1;
            foreach (var cell in target)
                if (rules.InBounds(cell.x, cell.y)) visited[Index(cell.x, cell.y)] |= 4;
            void Visit(int x, int y)
            {
                if (!rules.InBounds(x, y)) return;
                int index = Index(x, y);
                if ((visited[index] & 3) != 0) return;
                visited[index] |= 2; pending[count++] = index;
            }
            for (int x = rules.MinX; x <= rules.MaxX; x++) { Visit(x, rules.MinY); Visit(x, rules.MaxY); }
            for (int y = rules.MinY; y <= rules.MaxY; y++) { Visit(rules.MinX, y); Visit(rules.MaxX, y); }
            foreach (var cell in activeCells) Visit(cell.x, cell.y);
            var directions = water ? SpreadDirections : Neighbours;
            for (int i = 0; i < count; i++)
            {
                int x = pending[i] % width + rules.MinX, y = pending[i] / width + rules.MinY;
                foreach (var direction in directions) Visit(x + direction.x, y + direction.y);
            }
            List<RotationCell> enclosed = null;
            foreach (var cell in target)
            {
                if (rules.InBounds(cell.x, cell.y) && (visited[Index(cell.x, cell.y)] & 3) != 0) continue;
                (enclosed ?? (enclosed = new List<RotationCell>())).Add(cell);
            }
            return enclosed == null ? Array.Empty<RotationCell>() : enclosed.ToArray();
        }
        internal static List<List<RotationBoardCell>> ColorGroups(IEnumerable<RotationBoardCell> cells)
        {
            var remaining = cells.Where(c => !c.IsCement && !c.IsCrate && !c.IsFrozen).ToDictionary(c => c.Position);
            var groups = new List<List<RotationBoardCell>>();
            foreach (var start in cells)
            {
                if (start.IsCement || start.IsCrate || start.IsFrozen || !remaining.Remove(start.Position)) continue;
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
            var map = cells.Where(c => !c.IsCement && !c.IsCrate && !c.IsFrozen).ToDictionary(c => c.Position);
            var result = new List<List<RotationBoardCell>>();
            foreach (var c in cells)
            {
                if (c.IsCement || c.IsCrate || c.IsFrozen) continue;
                foreach (var d in LineDirections)
                {
                    if (map.TryGetValue(new RotationCell(c.x - d.x, c.y - d.y), out var previous) && previous.color == c.color) continue;
                    var line = new List<RotationBoardCell>();
                    var p = c.Position;
                    while (map.TryGetValue(p, out var next) && next.color == c.color)
                    { line.Add(next); p = new RotationCell(p.x + d.x, p.y + d.y); }
                    if (LogicalBlockCount(line) >= minimum) result.Add(line);
                }
            }
            return result;
        }
        internal static int LogicalBlockCount(IEnumerable<RotationBoardCell> cells) => cells.Count();
    }
}
