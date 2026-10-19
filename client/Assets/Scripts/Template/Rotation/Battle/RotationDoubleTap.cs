using UnityEngine;

namespace Rotation.Battle
{
    /// <summary>Business combination over the shared input service's already-qualified taps.</summary>
    public sealed class RotationDoubleTap
    {
        private bool pending;
        private float at;
        private Vector2 position;
        public bool Tap(float now, Vector2 point, float seconds, float distance)
        {
            bool match = pending && now >= at && now - at <= seconds && (point - position).sqrMagnitude <= distance * distance;
            pending = !match; at = now; position = point; return match;
        }
        public void Reset() => pending = false;
    }
}
