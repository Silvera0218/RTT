using System;
using UnityEngine;

namespace MiniGameKit.Effects
{
    public readonly struct UIEffectRequest
    {
        public readonly RectTransform Parent;
        public readonly Vector2 Position, Size;
        public readonly object Owner;
        public UIEffectRequest(RectTransform parent, Vector2 position, Vector2 size, object owner)
        { Parent = parent; Position = position; Size = size; Owner = owner; }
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
