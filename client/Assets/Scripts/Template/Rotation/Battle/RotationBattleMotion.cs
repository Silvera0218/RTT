using System;
using System.Collections.Generic;
using Rotation.Levels;

namespace Rotation.Battle
{
    [Serializable]
    public sealed class RotationMotionSettings
    {
        public float softSeconds = .085f;
        public float rapidBaseSeconds = .14f;
        public float rapidPerCellSeconds = .012f;
        public float rapidMaxSeconds = .32f;
        public float landingSeconds = .17f;
        public float landingPixels = 2.8f;
        public float landingCompression = .10f;
        public float rotateDamping = .82f;
        public float rotateFrequency = 15.5f;
        public float compactStepSeconds = .22f;
        public float projectionSeconds = .4f;
        public float spreadSeconds = 1.2f;
        public float trailDelaySeconds = .035f;
        public float trailMaxAlpha = .48f;
        public float trailFullSpeed = 36f;
        public float fallParticleStep = .24f;
        public float fallParticleLife = .46f;
        public void Validate()
        {
            foreach (float value in new[] { softSeconds, rapidBaseSeconds, rapidPerCellSeconds, rapidMaxSeconds,
                landingSeconds, landingPixels, landingCompression, rotateDamping, rotateFrequency, compactStepSeconds, projectionSeconds, spreadSeconds,
                trailDelaySeconds, trailMaxAlpha, trailFullSpeed, fallParticleStep, fallParticleLife })
                if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0)
                    throw new InvalidOperationException("Battle motion parameters must be finite and positive.");
            if (rapidMaxSeconds < rapidBaseSeconds || landingCompression >= 1 || rotateDamping >= 1 || trailMaxAlpha >= 1)
                throw new InvalidOperationException("Battle motion limits are invalid.");
        }
        public static float FallProgress(float progress)
        { float p = Math.Max(0, Math.Min(1, progress)); return p * (.25f + .75f * p); }
    }

    /// <summary>Presentation seconds only; never changes simulation time or stored coordinates.</summary>
    public static class RotationClearFeedback
    {
        public const float Anticipation = .06f, HoldAt = .055f, HoldSeconds = .045f;
        public const float BurstSpeed = 1.25f, BurstScale = 2.55f, PopupDelay = .12f;
        public static bool Strong(int cells, int combo) => cells >= 12 || combo >= 2;
        public static float BurstAge(float elapsed)
        {
            float age = Math.Max(0, elapsed - Anticipation);
            return age - Math.Min(HoldSeconds, Math.Max(0, age - HoldAt));
        }
        public static float BlockScale(float elapsed)
        {
            if (elapsed < Anticipation) return 1 - .2f * Math.Max(0, elapsed) / Anticipation;
            float remaining = 1 - Math.Min(1, BurstAge(elapsed) / .19f);
            return .8f * remaining * remaining * remaining;
        }
        public static float Flash(float elapsed)
        {
            if (elapsed < Anticipation) return .22f * Math.Max(0, elapsed) / Anticipation;
            return .65f * Math.Max(0, 1 - BurstAge(elapsed) / .17f);
        }
        public static void Recoil(float elapsed, bool strong, out float x, out float y)
        {
            float age = BurstAge(elapsed), fade = Math.Max(0, 1 - age / .14f);
            float power = strong ? 1 : .55f;
            x = elapsed < Anticipation ? 0 : (float)Math.Sin(age * 85) * 5.5f * fade * power;
            y = elapsed < Anticipation ? 0 : (float)Math.Sin(age * 65) * 3.5f * fade * power;
        }
    }

    /// <summary>Outline/settled-structure framing and linear view transitions, independent of falling pieces.</summary>
    public sealed class RotationProjectionMotion
    {
        private bool initialized;
        private float fromPitch, targetPitch, fromOrigin, targetOrigin, elapsed, duration;
        public float Pitch { get; private set; }
        public float OriginY { get; private set; }
        public float ManualZoom { get; private set; } = 1;
        public bool Active => initialized && elapsed < duration;
        public bool AdjustZoom(float factor, float minimum, float maximum)
        {
            if (float.IsNaN(factor) || factor <= 0) return false;
            float value = Math.Max(minimum, Math.Min(maximum, ManualZoom * factor));
            if (value == ManualZoom) return false;
            ManualZoom = value; return true;
        }

        /// <summary>Converts frame-owned half extents to layout coordinates without scanning board cells.</summary>
        public static void Fit(float halfWidth, float halfHeight, float width, float height, float spawnHeight,
            float verticalOffsetCells, out float pitch, out float originY)
        {
            const float minimumHalfExtent = 4, referenceHalfExtent = 3, padding = 3, referenceTop = 15;
            halfWidth = Math.Max(minimumHalfExtent, halfWidth);
            halfHeight = Math.Max(minimumHalfExtent, halfHeight);
            // Preserve the initial layout's axis position. Content growth and spawn-height changes only affect scale.
            float referencePitch = Math.Max(1, Math.Min(width / (2 * referenceHalfExtent + padding),
                height / (referenceTop + referenceHalfExtent + padding)));
            originY = (verticalOffsetCells - (referenceTop - referenceHalfExtent) * .5f) * referencePitch;
            float verticalRoom = Math.Max(0, height * .5f - Math.Abs(originY));
            // Respect the space on both sides of the fixed axis while retaining the feed-lane zoom limit.
            float top = Math.Max(halfHeight, spawnHeight + 2);
            pitch = Math.Max(1, Math.Min(Math.Min(width / (2 * halfWidth + padding), height / (top + halfHeight + padding)),
                verticalRoom / (halfHeight + padding * .5f)));
        }

        public void SetTarget(float pitch, float originY, float seconds, bool immediate = false)
        {
            if (!initialized || immediate)
            {
                initialized = true;
                Pitch = fromPitch = targetPitch = pitch;
                OriginY = fromOrigin = targetOrigin = originY;
                elapsed = duration = 0;
                return;
            }
            if (pitch == targetPitch && originY == targetOrigin) return;
            fromPitch = Pitch; fromOrigin = OriginY;
            targetPitch = pitch; targetOrigin = originY;
            elapsed = 0; duration = seconds;
        }

        public bool Tick(float delta)
        {
            if (!Active) return false;
            elapsed = Math.Min(duration, elapsed + Math.Max(0, delta));
            float progress = elapsed / duration;
            Pitch = fromPitch + (targetPitch - fromPitch) * progress;
            OriginY = fromOrigin + (targetOrigin - fromOrigin) * progress;
            return true;
        }

        public void Reset() { initialized = false; elapsed = duration = 0; ManualZoom = 1; }
    }

    /// <summary>Only integer, collision-checked rows reach the model; interpolation offsets remain transient.</summary>
    public sealed class RotationFallMotion
    {
        private readonly RotationMotionSettings settings;
        private float time, softOffset, startOffset;
        private int moved;
        public bool Rapid { get; private set; }
        public int GridDistance { get; private set; }
        public float Duration { get; private set; }
        public bool Soft => !Rapid && softOffset > 0;
        public float OffsetY => Rapid ? startOffset + moved - (GridDistance + startOffset) * Progress
            : softOffset * (1 - RotationMotionSettings.FallProgress(time / settings.softSeconds));
        private float Progress => RotationMotionSettings.FallProgress(time / Duration);
        public RotationFallMotion(RotationMotionSettings settings) { this.settings = settings; }
        public void BeginSoft() { softOffset = 1 + OffsetY; time = 0; }
        public void TickSoft(float delta)
        { if (!Soft) return; time += Math.Max(0, delta); if (time >= settings.softSeconds) { softOffset = 0; time = 0; } }
        public bool BeginRapid(int gridDistance)
        {
            startOffset = OffsetY; softOffset = 0; GridDistance = Math.Max(0, gridDistance); moved = 0; time = 0;
            Duration = Math.Min(settings.rapidMaxSeconds, settings.rapidBaseSeconds + GridDistance * settings.rapidPerCellSeconds);
            return Rapid = GridDistance > 0 || startOffset > 0;
        }
        public bool TickRapid(float delta, Func<bool> moveDown)
        {
            if (!Rapid) return false;
            time = Math.Min(Duration, time + Math.Max(0, delta));
            float travel = (GridDistance + startOffset) * Progress;
            int rows = time >= Duration ? GridDistance : Math.Min(GridDistance, Math.Max(0, (int)Math.Floor(travel - startOffset)));
            while (moved < rows)
            {
                if (!moveDown()) { Reset(); return true; }
                moved++;
            }
            if (time < Duration) return false;
            Reset(); return true;
        }
        public void Reset() { Rapid = false; softOffset = startOffset = time = 0; }
    }

    /// <summary>Grid-space history of one falling piece. Projection changes cannot generate a trail.</summary>
    public sealed class RotationFallTrail
    {
        public const int Copies = 4, MaxImages = Copies * RotationShapes.MaxPieceCells;
        private const int Capacity = 32;
        private readonly struct Sample
        {
            public readonly double Time;
            public readonly float Y;
            public Sample(double time, float y) { Time = time; Y = y; }
        }
        private readonly RotationMotionSettings settings;
        private readonly Sample[] history = new Sample[Capacity];
        private readonly RotationCell[] shape = new RotationCell[RotationShapes.MaxPieceCells];
        private readonly string[] colors = new string[RotationShapes.MaxPieceCells];
        private int first, count, serial, anchorX, cellCount;
        private float currentY;
        private double clock, motionStart, lastMovement = double.NegativeInfinity;
        private double Lifetime => Copies * settings.trailDelaySeconds;
        public bool Active => count > 1 && clock - lastMovement < Lifetime;
        public RotationFallTrail(RotationMotionSettings settings) { this.settings = settings; }
        private Sample At(int index) => history[(first + index) % Capacity];
        public bool Tick(float delta)
        {
            bool visible = Active;
            if (delta > 0 && !float.IsNaN(delta) && !float.IsInfinity(delta)) clock += delta;
            return visible || Active;
        }
        public void Record(int pieceSerial, IReadOnlyList<RotationBoardCell> cells, float offsetY)
        {
            if (cells.Count == 0 || cells.Count > RotationShapes.MaxPieceCells) { Clear(); return; }
            float y = cells[0].y + offsetY;
            bool continuous = count > 0 && serial == pieceSerial && anchorX == cells[0].x && cellCount == cells.Count;
            for (int i = 0; continuous && i < cells.Count; i++)
                continuous = shape[i].x == cells[i].x - cells[0].x && shape[i].y == cells[i].y - cells[0].y && colors[i] == cells[i].color;
            if (!continuous)
            {
                Seed(pieceSerial, cells, y); return;
            }
            var previous = At(count - 1);
            if (previous.Time == clock && count > 1) previous = At(count - 2);
            if (y > previous.Y + .001f) { Seed(pieceSerial, cells, y); return; }
            if (y < previous.Y - .001f && clock > previous.Time)
            {
                if (lastMovement < previous.Time) motionStart = previous.Time;
                lastMovement = clock;
            }
            currentY = y; Push(y);
        }
        private void Seed(int pieceSerial, IReadOnlyList<RotationBoardCell> cells, float y)
        {
            Clear(); serial = pieceSerial; anchorX = cells[0].x; cellCount = cells.Count; currentY = y;
            for (int i = 0; i < cells.Count; i++)
            {
                shape[i] = new RotationCell(cells[i].x - anchorX, cells[i].y - cells[0].y);
                colors[i] = cells[i].color;
            }
            Push(y);
        }
        private void Push(float y)
        {
            if (count > 0 && At(count - 1).Time == clock) { history[(first + count - 1) % Capacity] = new Sample(clock, y); return; }
            if (count == Capacity) { first = (first + 1) % Capacity; count--; }
            history[(first + count) % Capacity] = new Sample(clock, y); count++;
        }
        public bool Echo(int index, out float offsetY, out float alpha)
        {
            offsetY = alpha = 0;
            if (index < 0 || index >= Copies || !Active) return false;
            double delay = (index + 1) * settings.trailDelaySeconds, at = clock - delay;
            if (at < motionStart || at < At(0).Time) return false;
            for (int i = 1; i < count; i++)
            {
                var after = At(i);
                if (after.Time < at) continue;
                var before = At(i - 1);
                float t = (float)((at - before.Time) / (after.Time - before.Time));
                float y = before.Y + (after.Y - before.Y) * t;
                offsetY = y - currentY;
                if (offsetY <= .02f) return false;
                float speed = offsetY / (float)delay;
                alpha = settings.trailMaxAlpha * Math.Min(1, speed / settings.trailFullSpeed) * (Copies - index) / Copies;
                return true;
            }
            return false;
        }
        public void Clear() { first = count = cellCount = 0; lastMovement = double.NegativeInfinity; motionStart = clock; }
    }

    public sealed class RotationLandingMotion
    {
        private readonly RotationMotionSettings settings;
        private readonly HashSet<int> cells = new HashSet<int>();
        private float age, strength;
        public bool Active => cells.Count > 0 && age < settings.landingSeconds;
        private float Progress => Math.Min(1, age / settings.landingSeconds);
        private float Fade => (1 - Progress) * (1 - Progress);
        public float OffsetX => Active ? (float)Math.Sin(age * 85) * settings.landingPixels * strength * Fade * .55f : 0;
        public float OffsetY => Active ? (float)Math.Cos(age * 95) * settings.landingPixels * strength * Fade : 0;
        public RotationLandingMotion(RotationMotionSettings settings) { this.settings = settings; }
        public void Begin(IEnumerable<RotationBoardCell> landed, int distance)
        {
            cells.Clear(); foreach (var cell in landed) cells.Add(cell.id);
            age = 0; strength = .45f + .55f * Math.Min(1, Math.Max(0, distance) / 10f);
        }
        public float Scale(int id) => Active && cells.Contains(id)
            ? 1 - settings.landingCompression * strength * (float)Math.Cos(Progress * Math.PI * 3) * Fade : 1;
        public void Tick(float delta) { if (Active) age += Math.Max(0, delta); }
        public void Reset() { cells.Clear(); age = 0; }
    }

    public sealed class RotationTurnMotion
    {
        private readonly RotationMotionSettings settings;
        private double angle, velocity, target, elapsed, limit;
        public float Degrees => (float)(angle * 180 / Math.PI);
        public RotationTurnMotion(RotationMotionSettings settings) { this.settings = settings; }
        public void Begin(int direction, float maxSeconds)
        { angle = elapsed = 0; velocity = direction * .55; target = direction * Math.PI / 2; limit = maxSeconds; }
        public bool Tick(float delta)
        {
            double remaining = Math.Min(Math.Max(0, delta), Math.Max(0, limit - elapsed)); elapsed += remaining;
            while (remaining > 0)
            {
                double step = Math.Min(remaining, 1.0 / 120); remaining -= step;
                velocity += (-2 * settings.rotateDamping * settings.rotateFrequency * velocity
                    - settings.rotateFrequency * settings.rotateFrequency * (angle - target)) * step;
                angle += velocity * step;
            }
            bool done = elapsed >= limit || Math.Abs(angle - target) < .0025 && Math.Abs(velocity) < .035;
            if (done) angle = target;
            return done;
        }
    }

    /// <summary>Reveals new ring cells as a sweep around the axis, starting at the original centre of mass.</summary>
    public sealed class RotationSpreadTimeline
    {
        private readonly Dictionary<int, float> arrivals = new Dictionary<int, float>();
        public RotationSpreadTimeline(RotationBattleEvent animation)
        {
            RotationBattleGeometry.SpreadOrientation(animation.Before, out double start, out _);
            foreach (var cell in animation.Cells)
                arrivals.Add(cell.id, (float)(RotationBattleGeometry.SpreadAngle(cell.Position, start, animation.Direction) / (2 * Math.PI)));
        }
        public float Scale(int id, float progress)
        {
            if (!arrivals.TryGetValue(id, out float arrival)) return 1;
            // Leave the final tenth of the sweep for the last cells to finish appearing.
            return Math.Max(0, Math.Min(1, (progress - arrival * .9f) / .1f));
        }
    }

    /// <summary>v5 source/target occupancy scheduling allows trains to follow a vacated cell together.</summary>
    public sealed class RotationCompactTimeline
    {
        private readonly struct Point
        {
            public readonly float X, Y, At;
            public Point(float x, float y, float at) { X = x; Y = y; At = at; }
        }
        private readonly struct Occupancy
        {
            public readonly int Id, Dx, Dy;
            public readonly float Start, End;
            public readonly bool Source;
            public Occupancy(int id, int dx, int dy, float start, bool source)
            { Id = id; Dx = dx; Dy = dy; Start = start; End = start + 1; Source = source; }
        }
        private readonly Dictionary<int, List<Point>> paths = new Dictionary<int, List<Point>>();
        private bool hasSampleProgress;
        private float sampleProgress, sampleAt;
        public float Steps { get; private set; }
        public RotationCompactTimeline(RotationBattleEvent animation)
        {
            foreach (var cell in animation.Before) paths.Add(cell.id, new List<Point> { new Point(cell.x, cell.y, 0) });
            if (animation.Steps.Length == 0)
            {
                // Tool-created cells and radial repacking have explicit endpoints rather than grid steps.
                foreach (var cell in animation.After)
                {
                    if (!paths.TryGetValue(cell.id, out var path)) paths.Add(cell.id, new List<Point> { new Point(cell.x, cell.y, 0) });
                    else if (path[0].X != cell.x || path[0].Y != cell.y) path.Add(new Point(cell.x, cell.y, 1));
                }
                Steps = 1;
                return;
            }
            var occupied = new Dictionary<RotationCell, Occupancy>();
            foreach (var step in animation.Steps)
            {
                var path = paths[step.CellId]; var last = path[path.Count - 1]; float start = last.At;
                int dx = step.To.x - step.From.x, dy = step.To.y - step.From.y;
                if (occupied.TryGetValue(step.From, out var source)) start = Math.Max(start, source.End);
                if (occupied.TryGetValue(step.To, out var target))
                    start = Math.Max(start, target.Source && target.Id != step.CellId && target.Dx == dx && target.Dy == dy ? target.Start : target.End);
                if (start > last.At) path.Add(new Point(last.X, last.Y, start));
                path.Add(new Point(step.To.x, step.To.y, start + 1));
                occupied[step.From] = new Occupancy(step.CellId, dx, dy, start, true);
                occupied[step.To] = new Occupancy(step.CellId, dx, dy, start, false);
                Steps = Math.Max(Steps, start + 1);
            }
        }
        public void Position(int id, float progress, out float x, out float y)
            => Sample(id, progress, out x, out y, out _, out _, out _);
        public void Sample(int id, float progress, out float x, out float y, out float angleDegrees, out float scaleX, out float scaleY)
        {
            angleDegrees = 0; scaleX = scaleY = 1;
            var path = paths[id];
            // Every cell in a rendered frame shares this curve value. Recompute on any progress
            // change (including backwards demo seeks), without changing the original curve math.
            if (!hasSampleProgress || sampleProgress != progress)
            { sampleProgress = progress; sampleAt = Ease(progress) * Steps; hasSampleProgress = true; }
            float at = sampleAt;
            var last = path[0];
            for (int i = 1; i < path.Count; i++)
            {
                var next = path[i];
                if (at <= next.At)
                {
                    float p = next.At == last.At ? 1 : Math.Max(0, Math.Min(1, (at - last.At) / (next.At - last.At)));
                    float dx = next.X - last.X, dy = next.Y - last.Y;
                    x = last.X + dx * p; y = last.Y + dy * p;
                    if (Math.Abs(dx) > .001f || Math.Abs(dy) > .001f)
                    {
                        bool finalStep = i == path.Count - 1;
                        if (finalStep && p > .76f)
                        {
                            // Constant-volume jelly settle (Sx * Sy = 1) on reaching the pocket bottom.
                            float settlePhase = (p - .76f) / .24f;
                            float squash = 1f - .22f * (float)Math.Sin(settlePhase * Math.PI);
                            if (Math.Abs(dx) > Math.Abs(dy) && Math.Abs(dy) < .01f) { scaleX = squash; scaleY = 1f / squash; }
                            else { scaleX = 1f / squash; scaleY = squash; }
                        }
                        else
                        {
                            float flowWindow = finalStep ? p / .76f : p;
                            float pulse = (float)Math.Sin(Math.Max(0f, Math.Min(1f, flowWindow)) * Math.PI);
                            float carry = !finalStep && p > .5f ? .18f : i > 1 && p < .5f ? .18f : 0f;
                            float stretch = 1f + Math.Max(carry, .40f * pulse);
                            if (Math.Abs(dx) > .01f && Math.Abs(dy) > .01f)
                            {
                                angleDegrees = (dx * dy > 0 ? -42f : 42f) * pulse;
                                scaleX = 1f / stretch; scaleY = stretch;
                            }
                            else if (Math.Abs(dx) > Math.Abs(dy))
                            {
                                scaleX = stretch; scaleY = 1f / stretch;
                            }
                            else
                            {
                                scaleX = 1f / stretch; scaleY = stretch;
                            }
                        }
                    }
                    return;
                }
                last = next;
            }
            x = last.X; y = last.Y;
        }
        private static float Ease(float progress)
        {
            if (progress <= 0) return 0; if (progress >= 1) return 1;
            double lo = 0, hi = 1, t = .5;
            for (int i = 0; i < 18; i++)
            {
                t = (lo + hi) / 2;
                double x = 3 * (1 - t) * (1 - t) * t * .77 + 3 * (1 - t) * t * t * .175 + t * t * t;
                if (x < progress) lo = t; else hi = t;
            }
            return (float)(3 * (1 - t) * t * t + t * t * t);
        }
    }

    /// <summary>Read by the view only. No model coordinates or prefab transforms are changed by rendering.</summary>
    public sealed class RotationBattleVisualFrame
    {
        public float ActiveOffsetY, TurnDegrees, ClearElapsed;
        public bool Resolving, FreezeProjection;
        public string NextPreview;
        public string NextPreviewColor;
        public float Radius, MinY, MaxY;
        public RotationCompactTimeline Compact;
        public RotationLandingMotion Landing;
    }
}
