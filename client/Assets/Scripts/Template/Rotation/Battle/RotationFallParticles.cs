using System;
using System.Collections.Generic;
using Rotation.Levels;

namespace Rotation.Battle
{
    /// <summary>Distance-spaced square flecks in board coordinates, independent of the simulation and camera.</summary>
    public sealed class RotationFallParticles
    {
        public const int Capacity = 512;
        /// <summary>Colour id resolved by <see cref="RotationScoreFeedback.CellColor"/> to the combo gold.</summary>
        public const string ComboColor = "combo";
        public struct Particle
        {
            public float X, Y, VelocityX, VelocityY, Gravity, Drag, Grow, Age, Life, InitialSize, Opacity, Whiten;
            public string Color;
            public float Size => Grow > 0 ? InitialSize * (1 + Grow * Age / Life) : InitialSize * (1 - .65f * Age / Life);
            public float Alpha => Opacity * (1 - Age / Life);
        }
        private readonly RotationMotionSettings settings;
        private readonly Particle[] particles = new Particle[Capacity];
        private readonly RotationCell[] shape = new RotationCell[RotationShapes.MaxPieceCells];
        private readonly string[] colors = new string[RotationShapes.MaxPieceCells];
        private readonly bool[] emitters = new bool[RotationShapes.MaxPieceCells];
        private readonly HashSet<RotationCell> contacts = new HashSet<RotationCell>();
        private int first, count, serial, anchorX, cellCount;
        private float previousY, remainder;
        private double clock, previousTime;
        private bool tracking;
        private uint random = 0x81734a21u;
        public int Count => count;
        public Particle At(int index) => particles[(first + index) % Capacity];
        public RotationFallParticles(RotationMotionSettings settings) { this.settings = settings; }
        private float Random01()
        { random = unchecked(random * 1664525u + 1013904223u); return (random >> 8) / 16777216f; }

        public bool Tick(float delta)
        {
            bool visible = count > 0;
            if (delta <= 0 || float.IsNaN(delta) || float.IsInfinity(delta)) return visible;
            clock += delta;
            int alive = 0;
            for (int i = 0; i < count; i++)
            {
                var p = At(i); p.Age += delta;
                if (p.Age >= p.Life) continue;
                p.X += p.VelocityX * delta;
                p.Y += p.VelocityY * delta - .5f * p.Gravity * delta * delta;
                p.VelocityY -= p.Gravity * delta;
                if (p.Drag > 0) { float keep = Math.Max(0, 1 - p.Drag * delta); p.VelocityX *= keep; p.VelocityY *= keep; }
                particles[(first + alive++) % Capacity] = p;
            }
            count = alive;
            return visible;
        }
        public void Record(int pieceSerial, IReadOnlyList<RotationBoardCell> cells, float offsetY)
        {
            if (cells.Count == 0 || cells.Count > RotationShapes.MaxPieceCells) { Break(); return; }
            float y = cells[0].y + offsetY;
            bool continuous = tracking && serial == pieceSerial && anchorX == cells[0].x && cellCount == cells.Count;
            for (int i = 0; continuous && i < cells.Count; i++)
                continuous = shape[i].x == cells[i].x - cells[0].x && shape[i].y == cells[i].y - cells[0].y && colors[i] == cells[i].color;
            if (!continuous || y > previousY + .001f)
            {
                Break(); tracking = true; serial = pieceSerial; anchorX = cells[0].x; cellCount = cells.Count;
                for (int i = 0; i < cells.Count; i++)
                {
                    shape[i] = new RotationCell(cells[i].x - anchorX, cells[i].y - cells[0].y); colors[i] = cells[i].color;
                    emitters[i] = true;
                    for (int j = 0; j < cells.Count; j++)
                        if (cells[j].x == cells[i].x && cells[j].y > cells[i].y) { emitters[i] = false; break; }
                }
                previousY = y; previousTime = clock; return;
            }
            float travel = previousY - y;
            if (travel > .001f && clock > previousTime)
            {
                float speed = travel / (float)(clock - previousTime);
                float strength = .35f + .65f * Math.Min(1, speed / settings.trailFullSpeed);
                // Sample the path between frames; only the top cell in each column emits.
                for (float distance = settings.fallParticleStep - remainder; distance <= travel + .0001f; distance += settings.fallParticleStep)
                    for (int i = 0; i < cells.Count; i++)
                    {
                        if (emitters[i]) Emit(cells[i].x, cells[i].y + offsetY + travel - distance + .48f, cells[i].color, strength);
                    }
                remainder = (remainder + travel) % settings.fallParticleStep;
                if (settings.fallParticleStep - remainder < .0001f) remainder = 0;
            }
            previousY = y; previousTime = clock;
        }
        private void Emit(float x, float y, string color, float strength)
        {
            if (count == Capacity) { first = (first + 1) % Capacity; count--; }
            particles[(first + count++) % Capacity] = new Particle
            {
                X = x + (Random01() - .5f) * .95f, Y = y,
                VelocityX = (Random01() - .5f) * 1.5f, VelocityY = .35f + Random01() * .85f,
                InitialSize = .09f + Random01() * .14f,
                Life = settings.fallParticleLife * (.83f + Random01() * .3f),
                Opacity = (.65f + Random01() * .3f) * strength, Whiten = .12f + Random01() * .3f, Color = color
            };
        }
        public void Impact(RotationBattleEvent entry, int distance)
        {
            if (entry.Kind != RotationBattleEventKind.Lock) return;
            if (entry.Cells.Length == 0) return;
            // Rebuild from this event's frozen before-state, never from the current live board.
            contacts.Clear(); foreach (var cell in entry.Axis) contacts.Add(cell);
            foreach (var cell in entry.Before) contacts.Add(cell.Position);
            float strength = .45f + .55f * Math.Min(1, Math.Max(0, distance) / 10f);
            foreach (var cell in entry.Cells)
                foreach (var direction in RotationBattleGeometry.Neighbours)
                {
                    int x = cell.x + direction.x, y = cell.y + direction.y;
                    if (!contacts.Contains(new RotationCell(x, y))) continue;
                    for (int i = 0; i < 10; i++)
                    {
                        float tangent = (Random01() - .5f) * .9f;
                        float speed = (2.5f + Random01() * 4) * strength;
                        float spread = (Random01() - .5f) * 5 * strength;
                        if (count == Capacity) { first = (first + 1) % Capacity; count--; }
                        particles[(first + count++) % Capacity] = new Particle
                        {
                            X = cell.x + direction.x * .42f - direction.y * tangent,
                            Y = cell.y + direction.y * .42f + direction.x * tangent,
                            VelocityX = -direction.x * speed - direction.y * spread,
                            VelocityY = -direction.y * speed + direction.x * spread + 1.5f,
                            Gravity = 10, InitialSize = .10f + Random01() * .12f,
                            Life = settings.fallParticleLife * (1 + Random01() * .3f),
                            Opacity = .85f + Random01() * .15f, Whiten = .2f + Random01() * .35f, Color = cell.color
                        };
                    }
                }
        }
        private void Add(Particle particle)
        {
            if (count == Capacity) { first = (first + 1) % Capacity; count--; }
            particles[(first + count++) % Capacity] = particle;
        }
        /// <summary>
        /// Subtle per-cell flecks support the main Spine/region burst. Large clears use fewer rays.
        /// </summary>
        public void ClearBurst(RotationBattleEvent entry)
        {
            if (entry == null || entry.Kind != RotationBattleEventKind.Clear) return;
            FrostBurst(entry);
            if (entry.Cells.Length == 0) return;
            int rays = entry.Cells.Length > 24 ? 2 : 3;
            float life = settings.fallParticleLife;
            foreach (var cell in entry.Cells)
            {
                Add(new Particle { X = cell.x, Y = cell.y, Grow = 1.5f, InitialSize = .5f, Life = .24f,
                    Opacity = .3f, Whiten = .78f, Color = cell.color });
                float offset = Random01() * Mathf2Pi;
                for (int r = 0; r < rays; r++)
                {
                    float angle = offset + r * Mathf2Pi / rays, cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
                    float speed = 3.4f * (.85f + Random01() * .3f);
                    Add(new Particle
                    {
                        X = cell.x + cos * .18f, Y = cell.y + sin * .18f, VelocityX = cos * speed, VelocityY = sin * speed,
                        Drag = 4.5f, InitialSize = .24f, Life = life * (.55f + Random01() * .15f),
                        Opacity = .35f, Whiten = .08f, Color = cell.color
                    });
                }
            }
        }
        public void FrostBurst(RotationBattleEvent entry)
        {
            if (entry == null || entry.Before == null || entry.After == null) return;
            var beforeIce = new Dictionary<int, int>(entry.Before.Length);
            var beforeIds = new HashSet<int>();
            foreach (var b in entry.Before)
            {
                beforeIds.Add(b.id);
                if (b.ice > 0) beforeIce[b.id] = b.ice;
            }
            foreach (var a in entry.After)
            {
                if (beforeIce.TryGetValue(a.id, out int prevIce) && a.ice < prevIce)
                {
                    for (int r = 0; r < 6; r++)
                    {
                        float angle = (r + Random01() * .6f) * Mathf2Pi / 6f;
                        float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
                        float speed = 3.2f + Random01() * 2.8f;
                        Add(new Particle
                        {
                            X = a.x + cos * .22f, Y = a.y + sin * .22f,
                            VelocityX = cos * speed, VelocityY = sin * speed + 1.2f,
                            Gravity = 8.5f, Drag = 2.2f, InitialSize = .16f + Random01() * .11f,
                            Life = .48f + Random01() * .18f, Opacity = .92f, Whiten = .65f, Color = "I"
                        });
                    }
                }
                else if (entry.Kind == RotationBattleEventKind.Phase && !beforeIds.Contains(a.id))
                {
                    for (int r = 0; r < 4; r++)
                    {
                        float angle = (r + Random01() * .5f) * Mathf2Pi / 4f;
                        float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
                        Add(new Particle
                        {
                            X = a.x + cos * .15f, Y = a.y + sin * .15f,
                            VelocityX = cos * 2.4f, VelocityY = sin * 2.4f,
                            Drag = 3.5f, InitialSize = .15f, Life = .38f,
                            Opacity = .82f, Whiten = .45f, Color = a.IsCrate ? "O" : a.color
                        });
                    }
                }
            }
        }
        /// <summary>Combo halftone ripple: concentric dot rings from the clear centroid; one ring per combo step, max three.</summary>
        public void ComboRipple(RotationBattleEvent entry)
        {
            if (entry == null || entry.Kind != RotationBattleEventKind.Clear || entry.Combo < 2 || entry.Cells.Length == 0) return;
            float cx = 0, cy = 0;
            foreach (var cell in entry.Cells) { cx += cell.x; cy += cell.y; }
            cx /= entry.Cells.Length; cy /= entry.Cells.Length;
            int rings = Math.Min(3, entry.Combo - 1);
            for (int ring = 0; ring < rings; ring++)
            {
                int dots = 16 + ring * 4;
                float speed = 6.2f - ring * 1.3f, offset = ring * Mathf2Pi / (2 * dots);
                for (int i = 0; i < dots; i++)
                {
                    float angle = offset + i * Mathf2Pi / dots, cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
                    Add(new Particle
                    {
                        X = cx + cos * .4f, Y = cy + sin * .4f, VelocityX = cos * speed, VelocityY = sin * speed,
                        Drag = 1.8f, InitialSize = (i & 1) == 0 ? .2f - ring * .03f : .13f - ring * .02f,
                        Life = .6f + ring * .1f, Opacity = .95f, Whiten = (i & 1) == 0 ? .05f : .45f, Color = ComboColor
                    });
                }
            }
        }
        private const float Mathf2Pi = (float)(Math.PI * 2);
        public void Break() { tracking = false; remainder = 0; }
        public void Clear() { first = count = 0; Break(); }
    }
}
