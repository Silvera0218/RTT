using System;

namespace Rotation.Battle
{
    // Presentation only. Never delays settlement or contributes to controller Busy.
    internal sealed class RotationAxisFeedback
    {
        private const float PulseSeconds = .14f, GlowSeconds = .23f;
        private float age = GlowSeconds;
        private bool pending, successful;
        private float Duration => successful ? GlowSeconds : PulseSeconds;
        public float Scale => 1f + .05f * Wave(PulseSeconds);
        public bool HasGlow => successful && age < GlowSeconds;
        public float GlowAlpha => successful ? .58f * Wave(GlowSeconds) : 0f;

        // Resolve emits Clear immediately after Rotate only when that turn fills
        // the current outline. Do not scan past Lock, Compact, Phase or another turn.
        public static bool HasDirectClear(RotationBattleEvent next)
            => next != null && next.Kind == RotationBattleEventKind.Clear && next.Cells.Length > 0;

        public void BeginTurn(bool success)
        {
            Reset();
            pending = true; successful = success;
        }
        public void CompleteTurn()
        {
            if (!pending) return;
            pending = false; age = 0;
        }
        public bool Tick(float delta)
        {
            if (age >= Duration) return false;
            age = Math.Min(Duration, age + Math.Max(0, delta));
            return true; // Include the final frame to restore scale and hide glow.
        }
        public void Reset() { pending = successful = false; age = GlowSeconds; }
        private float Wave(float duration)
            => age > 0 && age < duration ? (float)Math.Sin(Math.PI * age / duration) : 0f;
    }
}
