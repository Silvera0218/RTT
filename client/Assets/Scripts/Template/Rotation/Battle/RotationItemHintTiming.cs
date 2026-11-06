using System;

namespace Rotation.Battle
{
    // No timers, tasks or allocations: advanced by the owning battle's unscaled presentation tick.
    internal sealed class RotationItemHintTiming
    {
        internal const float IdleSeconds = 5, CycleSeconds = 2.4f, CooldownSeconds = 15;
        private float idle, elapsed, cooldown;
        private int lastSlot = -1;
        private int suspendedSlot = -1;
        internal int ActiveSlot { get; private set; } = -1;
        internal bool Ready => idle >= IdleSeconds && cooldown <= 0 && ActiveSlot < 0;
        internal float Scale => ActiveSlot < 0 ? 1 : 1 + .25f * (float)(.5 - .5 * Math.Cos(elapsed / CycleSeconds * Math.PI * 2));
        internal void Tick(float delta, bool available, bool interacting, bool moving)
        {
            if (float.IsNaN(delta) || float.IsInfinity(delta) || delta < 0) delta = 0;
            delta = Math.Min(delta, .1f); // No catch-up burst after suspension or a stalled frame.
            if (!available) { Interrupt(); return; }
            cooldown = Math.Max(0, cooldown - delta);
            if (interacting) { Interrupt(); return; }
            idle = Math.Min(IdleSeconds, idle + delta);
            // Brief automatic soft-fall frames freeze the breath rather than repeatedly
            // restarting the 15-second cooldown. Settlement suspends advice in the owner.
            if (moving) return;
            if (ActiveSlot < 0) return;
            elapsed += delta;
            if (elapsed >= CycleSeconds * 2) Stop();
        }
        internal int Start(int candidates)
        {
            if (!Ready) return -1;
            // Resume only after a fresh analysis still recommends the same owned tool.
            // Hidden time must neither advance the breath nor consume its cooldown.
            if (suspendedSlot >= 0 && (candidates & (1 << suspendedSlot)) != 0)
            {
                ActiveSlot = lastSlot = suspendedSlot; suspendedSlot = -1; return ActiveSlot;
            }
            suspendedSlot = -1; elapsed = 0;
            for (int offset = 1; offset <= 3; offset++)
            {
                int slot = (lastSlot + offset) % 3;
                if ((candidates & (1 << slot)) == 0) continue;
                ActiveSlot = lastSlot = slot; elapsed = 0; return slot;
            }
            return -1;
        }
        internal void Suspend()
        {
            if (ActiveSlot < 0) return;
            suspendedSlot = ActiveSlot; ActiveSlot = -1;
        }
        internal void Stop()
        { if (ActiveSlot >= 0 || suspendedSlot >= 0) cooldown = CooldownSeconds; ActiveSlot = suspendedSlot = -1; elapsed = 0; }
        internal void Interrupt() { Stop(); idle = 0; }
    }
}
