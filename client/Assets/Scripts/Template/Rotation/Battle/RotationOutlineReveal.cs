using System;

namespace Rotation.Battle
{
    // One cached perimeter table per intro. No temporary arrays or geometry generation while ticking.
    internal sealed class RotationOutlineReveal
    {
        internal const float Duration = .9f;
        private float[] starts = Array.Empty<float>();
        private float total, elapsed = Duration;
        private bool reverse;
        internal bool Active => elapsed < Duration;
        internal void Begin(RotationOutlineRun[] runs, bool clockwise)
        {
            if (starts.Length != runs.Length) starts = new float[runs.Length];
            total = 0;
            for (int i = 0; i < runs.Length; i++) { starts[i] = total; total += runs[i].Length; }
            reverse = clockwise; elapsed = total > 0 ? 0 : Duration;
        }
        internal bool Tick(float delta)
        {
            if (!Active || delta <= 0 || float.IsNaN(delta) || float.IsInfinity(delta)) return false;
            elapsed = Math.Min(Duration, elapsed + delta); return true;
        }
        internal void Finish() => elapsed = Duration;
        internal void Range(int index, float length, out float start, out float end)
        {
            if (!Active) { start = 0; end = 1; return; }
            float offset = reverse ? total - starts[index] - length : starts[index];
            float fraction = Math.Max(0, Math.Min(1, (total * elapsed / Duration - offset) / length));
            start = reverse ? 1 - fraction : 0; end = reverse ? 1 : fraction;
        }
    }
}
