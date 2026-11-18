using System;
using UnityEngine;

namespace MiniGameKit.Effects
{
    /// <summary>Optional local playback speed and one short hold, measured in owner-visible seconds.</summary>
    public readonly struct UIEffectTiming
    {
        public readonly float Speed, HoldAt, HoldSeconds;
        public UIEffectTiming(float speed, float holdAt = 0, float holdSeconds = 0)
        { Speed = speed; HoldAt = holdAt; HoldSeconds = holdSeconds; }
        public bool Valid => Finite(Speed) && Speed > 0 && Finite(HoldAt) && HoldAt >= 0
            && Finite(HoldSeconds) && HoldSeconds >= 0;
        private static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
        public float Sample(float elapsed)
        {
            float age = Math.Max(0, elapsed);
            return (age - Math.Min(HoldSeconds, Math.Max(0, age - HoldAt))) * Speed;
        }
    }

    public readonly struct UIEffectRequest
    {
        public readonly RectTransform Parent;
        public readonly Vector2 Position, Size;
        public readonly object Owner;
        public readonly UIEffectTiming Timing;
        public UIEffectRequest(RectTransform parent, Vector2 position, Vector2 size, object owner, UIEffectTiming? timing = null)
        { Parent = parent; Position = position; Size = size; Owner = owner; Timing = timing ?? new UIEffectTiming(1); }
    }

    /// <summary>Service identity plus slot generation prevents a returned lease from controlling a later playback.</summary>
    public readonly struct UIEffectHandle
    {
        public bool IsActive => Service != null && Service.IsActive(this);
        internal readonly UIEffectService Service;
        internal readonly int Slot;
        internal readonly ulong Generation;
        internal UIEffectHandle(UIEffectService service, int slot, ulong generation)
        { Service = service; Slot = slot; Generation = generation; }
    }

    public interface IUIEffectService : IDisposable
    {
        bool TryPlay(int effectId, in UIEffectRequest request, out UIEffectHandle handle);
        bool Stop(UIEffectHandle handle);
        bool SetPaused(UIEffectHandle handle, bool paused);
        bool SetPosition(UIEffectHandle handle, Vector2 position);
        void SetOwnerPaused(object owner, bool paused);
        void ReturnOwner(object owner);
        void Tick(float delta);
    }
}
