using System;
using UnityEngine;

namespace MiniGameKit.Effects
{
    public enum UIEffectPlayback { Once, Loop, EnterLoop, Hold }

    [Serializable]
    public sealed class UIEffectDefinition
    {
        public int id;
        public PooledUIEffect prefab;
        public UIEffectPlayback playback;
        public string animation = "animation";
        public string loopAnimation;
        [Min(1)] public int capacity = 1;
        [Min(.01f)] public float scale = 1;
    }

    [CreateAssetMenu(menuName = "MiniGameKit/Effects/UI Effect Catalog")]
    public sealed class UIEffectCatalog : ScriptableObject
    {
        [SerializeField] private UIEffectDefinition[] effects;
        public UIEffectDefinition[] Effects => effects;
        public void Validate()
        {
            if (effects == null || effects.Length == 0) throw new InvalidOperationException("UI effect catalog is empty.");
            for (int i = 0; i < effects.Length; i++)
            {
                var entry = effects[i];
                if (entry == null || entry.prefab == null || entry.capacity < 1 || entry.scale <= 0 || float.IsNaN(entry.scale) || float.IsInfinity(entry.scale))
                    throw new InvalidOperationException("Invalid UI effect definition at index " + i);
                for (int j = 0; j < i; j++) if (effects[j].id == entry.id) throw new InvalidOperationException("Duplicate UI effect id: " + entry.id);
                entry.prefab.ValidateDefinition(entry);
            }
        }
    }
}
