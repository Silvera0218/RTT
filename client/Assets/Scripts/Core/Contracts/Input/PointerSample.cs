using UnityEngine;

namespace MiniGameKit.Core.Input
{
    /// <summary>A pointer position in screen pixels. Mouse uses pointer ID -1.</summary>
    public readonly struct PointerSample
    {
        /// <summary>Stable contact identifier; mouse uses -1.</summary>
        public int PointerId { get; }
        /// <summary>Physical device used for ownership and touch priority.</summary>
        public PointerDevice Device { get; }
        /// <summary>Lifecycle phase reported by the backend for this frame.</summary>
        public PointerPhase Phase { get; }
        /// <summary>Current position in screen pixels.</summary>
        public Vector2 Position { get; }

        /// <summary>Creates one immutable contact sample without polling an engine.</summary>
        public PointerSample(int pointerId, PointerDevice device, PointerPhase phase, Vector2 position)
        {
            PointerId = pointerId;
            Device = device;
            Phase = phase;
            Position = position;
        }
    }
}
