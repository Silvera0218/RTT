using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;

namespace Rotation.Battle
{
    internal readonly struct RotationOutlineRun
    {
        // Doubled grid coordinates represent cell-edge vertices without rounding.
        public readonly RotationCell Start, End;
        public readonly int StartTurn, EndTurn;
        public RotationOutlineRun(RotationCell start, RotationCell end, int startTurn, int endTurn)
        { Start = start; End = end; StartTurn = startTurn; EndTurn = endTurn; }
        public int Length => (Math.Abs(End.x - Start.x) + Math.Abs(End.y - Start.y)) / 2;
    }

    internal readonly struct RotationOutlineSlice
    {
        public readonly float X0, X1, Bottom0, Top0, Bottom1, Top1, U0, U1;
        public RotationOutlineSlice(float x0, float x1, float bottom0, float top0, float bottom1, float top1, float u0, float u1)
        { X0 = x0; X1 = x1; Bottom0 = bottom0; Top0 = top0; Bottom1 = bottom1; Top1 = top1; U0 = u0; U1 = u1; }
    }

    /// <summary>Boundary topology and tiled stroke geometry, independent of Unity and gameplay state.</summary>
    internal static class RotationOutlineGeometry
    {
        // Mono's default List.Sort path creates a comparison delegate on each call.
        private static readonly Comparison<float> CutComparison = CompareCuts;
        private static int CompareCuts(float left, float right) => left.CompareTo(right);
        private readonly struct Edge
        {
            public readonly RotationCell Start, End;
            public Edge(int x0, int y0, int x1, int y1)
            { Start = new RotationCell(x0, y0); End = new RotationCell(x1, y1); }
        }
        public static RotationOutlineRun[] BuildRuns(IEnumerable<RotationCell> cells)
        {
            var occupied = new HashSet<RotationCell>(cells); var edges = new List<Edge>();
            foreach (var cell in occupied.OrderBy(c => c.x).ThenBy(c => c.y))
            {
                int x = cell.x * 2, y = cell.y * 2;
                if (!occupied.Contains(new RotationCell(cell.x, cell.y - 1))) edges.Add(new Edge(x - 1, y - 1, x + 1, y - 1));
                if (!occupied.Contains(new RotationCell(cell.x + 1, cell.y))) edges.Add(new Edge(x + 1, y - 1, x + 1, y + 1));
                if (!occupied.Contains(new RotationCell(cell.x, cell.y + 1))) edges.Add(new Edge(x + 1, y + 1, x - 1, y + 1));
                if (!occupied.Contains(new RotationCell(cell.x - 1, cell.y))) edges.Add(new Edge(x - 1, y + 1, x - 1, y - 1));
            }
            var outgoing = edges.Select((edge, index) => new { edge, index }).GroupBy(e => e.edge.Start)
                .ToDictionary(g => g.Key, g => g.Select(e => e.index).ToArray());
            var visited = new bool[edges.Count]; var result = new List<RotationOutlineRun>();
            for (int first = 0; first < edges.Count; first++)
            {
                if (visited[first]) continue;
                var loop = new List<Edge>(); int index = first;
                do
                {
                    if (visited[index]) throw new InvalidOperationException("Outline boundary is not a closed loop.");
                    var edge = edges[index]; visited[index] = true; loop.Add(edge);
                    // Prefer a left turn at diagonal contacts, keeping touching islands in separate loops.
                    index = outgoing[edge.End].OrderByDescending(next => TurnPriority(Turn(edge, edges[next]))).First();
                } while (index != first);
                var starts = Enumerable.Range(0, loop.Count).Where(i => Turn(loop[(i + loop.Count - 1) % loop.Count], loop[i]) != 0).ToArray();
                for (int i = 0; i < starts.Length; i++)
                {
                    int start = starts[i], next = starts[(i + 1) % starts.Length], end = (next + loop.Count - 1) % loop.Count;
                    result.Add(new RotationOutlineRun(loop[start].Start, loop[end].End,
                        Turn(loop[(start + loop.Count - 1) % loop.Count], loop[start]), Turn(loop[end], loop[next])));
                }
            }
            return result.ToArray();
        }
        private static int Turn(Edge a, Edge b) => Math.Sign((a.End.x - a.Start.x) * (b.End.y - b.Start.y)
            - (a.End.y - a.Start.y) * (b.End.x - b.Start.x));
        private static int TurnPriority(int turn) => turn > 0 ? 2 : turn == 0 ? 1 : 0;

        public static float Pitch(float cellSize, float nativePeriod)
            => cellSize / Math.Max(1, (int)Math.Floor(cellSize / nativePeriod + .5));

        // Caller-owned buffers retain capacity across zoom frames; only their contents are replaced.
        public static void BuildSlices(float length, float width, float pitch, float phase, int startTurn, int endTurn,
            List<float> cuts, List<RotationOutlineSlice> result)
        {
            if (length <= 0 || width <= 0 || pitch <= 0 || float.IsNaN(length + width + pitch + phase)
                || float.IsInfinity(length + width + pitch + phase) || phase < 0 || phase >= 1
                || Math.Abs(startTurn) > 1 || Math.Abs(endTurn) > 1) throw new ArgumentException("Invalid outline stroke.");
            float half = width * .5f, min = startTurn == 0 ? 0 : -half, max = length + (endTurn == 0 ? 0 : half);
            int first = (int)Math.Floor(phase + min / pitch), last = (int)Math.Ceiling(phase + max / pitch);
            if ((long)last - first > 4096) throw new ArgumentException("Outline stroke exceeds the tile budget.");
            cuts.Clear(); result.Clear(); cuts.Add(min); cuts.Add(max);
            if (half > min && half < max) cuts.Add(half);
            float endCut = length - half;
            if (endCut > min && endCut < max) cuts.Add(endCut);
            for (int tile = first; tile <= last; tile++)
            {
                float cut = (tile - phase) * pitch; if (cut > min && cut < max) cuts.Add(cut);
            }
            cuts.Sort(CutComparison);
            void Bounds(float x, out float bottom, out float top)
            {
                bottom = -half; top = half;
                if (startTurn > 0) top = Math.Min(top, x);
                if (startTurn < 0) bottom = Math.Max(bottom, -x);
                if (endTurn > 0) top = Math.Min(top, length - x);
                if (endTurn < 0) bottom = Math.Max(bottom, x - length);
            }
            for (int i = 1; i < cuts.Count; i++)
            {
                float x0 = cuts[i - 1], x1 = cuts[i]; if (x1 - x0 < .00001f) continue;
                Bounds(x0, out float b0, out float t0); Bounds(x1, out float b1, out float t1);
                if (b0 > t0 || b1 > t1) continue;
                int tile = (int)Math.Floor(phase + ((double)x0 + x1) * .5 / pitch);
                float u0 = Math.Max(0, Math.Min(1, phase + x0 / pitch - tile));
                float u1 = Math.Max(0, Math.Min(1, phase + x1 / pitch - tile));
                result.Add(new RotationOutlineSlice(x0, x1, b0, t0, b1, t1, u0, u1));
            }
        }
    }
}
