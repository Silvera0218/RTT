using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;
using UnityEngine;

namespace Rotation.Battle
{
    // Presentation only: fixed storage, bounded bursts, no GameObject or material per particle.
    internal sealed class RotationTargetParticles
    {
        internal const int Capacity = 24;
        internal struct Particle
        {
            internal Vector2 Position, Velocity;
            internal string Color;
            internal float Age, Life, Size, Angle, Spin;
        }
        private struct Edge { internal Vector2 Position, Normal; internal string Color; }
        private readonly Particle[] particles = new Particle[Capacity];
        private readonly List<Edge> edges = new List<Edge>();
        private RotationColorTarget[] targets = Array.Empty<RotationColorTarget>();
        private bool[] matched = Array.Empty<bool>();
        private bool baselinePending;
        private float ambient;
        private uint random = 0x91a28b17u;
        internal int Count { get; private set; }
        internal Particle At(int index) => particles[index];
        private float Random01() { random = unchecked(random * 1664525u + 1013904223u); return (random >> 8) / 16777216f; }

        internal void Observe(RotationColorTarget[] current, IReadOnlyDictionary<RotationCell, string> occupants, bool settled)
        {
            if (!targets.SequenceEqual(current))
            {
                Clear(); targets = (RotationColorTarget[])current.Clone(); matched = new bool[targets.Length]; baselinePending = true;
                var colors = targets.ToDictionary(t => t.Position, t => t.color);
                foreach (var target in targets)
                {
                    void Add(int x, int y)
                    {
                        if (colors.TryGetValue(new RotationCell(target.x + x, target.y + y), out var color) && color == target.color) return;
                        edges.Add(new Edge { Position = new Vector2(target.x + x * .5f, target.y + y * .5f), Normal = new Vector2(x,y), Color = target.color });
                    }
                    Add(1,0); Add(-1,0); Add(0,1); Add(0,-1);
                }
            }
            if (!settled) return;
            int budget = 6;
            for (int i = 0; i < targets.Length; i++)
            {
                var target = targets[i];
                bool correct = occupants.TryGetValue(target.Position, out var color) && color == target.color;
                if (correct && !matched[i] && !baselinePending)
                    for (int n = 0; n < 3 && budget > 0; n++, budget--)
                        Emit(new Vector2(target.x, target.y), new Vector2((Random01() - .5f) * 1.5f, .8f + Random01()), target.color, true);
                matched[i] = correct;
            }
            baselinePending = false;
        }
        internal bool Tick(float delta)
        {
            if (delta <= 0 || float.IsNaN(delta) || float.IsInfinity(delta)) return false;
            bool wasVisible = Count > 0;
            int alive = 0;
            for (int i = 0; i < Count; i++)
            {
                var p = particles[i]; p.Age += delta;
                if (p.Age >= p.Life) continue;
                p.Position += p.Velocity * delta; p.Velocity.y -= .65f * delta; p.Angle += p.Spin * delta;
                particles[alive++] = p;
            }
            Count = alive;
            if (edges.Count > 0)
            {
                ambient += delta;
                // Global cadence, not multiplied by target count. No catch-up burst after a long frame.
                if (ambient >= .8f)
                {
                    ambient = 0;
                    var edge = edges[Mathf.Min(edges.Count - 1, (int)(Random01() * edges.Count))];
                    Emit(edge.Position, edge.Normal * .30f + Vector2.up * .40f, edge.Color, false);
                }
            }
            return wasVisible || Count > 0;
        }
        private void Emit(Vector2 position, Vector2 velocity, string color, bool burst)
        {
            if (Count == Capacity) return;
            particles[Count++] = new Particle { Position = position, Velocity = velocity, Color = color,
                Life = burst ? .65f : .85f, Size = burst ? .18f : .12f,
                Angle = (Random01() - .5f) * 25, Spin = (Random01() - .5f) * 100 };
        }
        internal void Clear()
        {
            Count = 0; ambient = 0; edges.Clear(); targets = Array.Empty<RotationColorTarget>(); matched = Array.Empty<bool>(); baselinePending = false;
        }
    }
}
