using UnityEngine;

namespace Rotation.Battle
{
    internal sealed class RotationItemHintTiming
    {
        private const float Period = 1.6f;
        private float phase;
        private int slot = -1;

        internal float Tick(int nextSlot, float delta)
        {
            if (nextSlot != slot || nextSlot < 0) phase = 0;
            else phase = Mathf.Repeat(phase + delta, Period);
            slot = nextSlot;
            return nextSlot < 0 ? 1 : 1.25f - .25f * Mathf.Cos(phase * (2 * Mathf.PI / Period));
        }
    }
}
