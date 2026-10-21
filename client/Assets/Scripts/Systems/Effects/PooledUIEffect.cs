using MiniGameKit.Core;
using UnityEngine;

namespace MiniGameKit.Effects
{
    /// <summary>Renderer adapter. All components and renderer references must be authored on the prefab.</summary>
    public abstract class PooledUIEffect : MonoBehaviour, IPoolable
    {
        public abstract void ValidateDefinition(UIEffectDefinition definition);
        public abstract void Prepare(UIEffectDefinition definition);
        public abstract void Play();
        /// <returns>True when a one-shot has finished and can be returned.</returns>
        public abstract bool Tick(float delta);
        public abstract void SetPaused(bool paused);
        public virtual void OnRent() { }
        public abstract void OnReturn();
        /// <summary>Release renderer buffers before the owner releases its prefab asset lease.</summary>
        public virtual void ReleaseResources() { }
    }
}
