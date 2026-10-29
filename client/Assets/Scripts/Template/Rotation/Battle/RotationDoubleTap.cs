using UnityEngine;

namespace Rotation.Battle
{
    public enum RotationTapResult { None, Single, Double }

    /// <summary>Defers single taps so a qualified double tap never rotates before dropping.</summary>
    public sealed class RotationDoubleTap
    {
        private bool pending;
        private float at;
        private Vector2 position;
        public RotationTapResult Tap(float now, Vector2 point, float seconds, float distance)
        {
            if (pending && now < at) Reset();
            bool match = pending && now >= at && now - at <= seconds && (point - position).sqrMagnitude <= distance * distance;
            var result = match ? RotationTapResult.Double : pending ? RotationTapResult.Single : RotationTapResult.None;
            // An unrelated second tap confirms the first single and starts its own window.
            pending = !match; at = now; position = point; return result;
        }
        public bool ConsumeSingle(float now, float seconds)
        {
            if (!pending) return false;
            if (now < at) { Reset(); return false; }
            // The exact deadline still belongs to the existing inclusive double-tap window.
            if (now - at <= seconds) return false;
            Reset(); return true;
        }
        public void Reset() => pending = false;
    }
}
