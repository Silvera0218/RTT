using UnityEngine;

namespace MiniGameKit.Core
{
    /// <summary>包装 Unity 全局随机流；不负责 seed 或任何具体游戏规则。</summary>
    public sealed class UnityRandomSource : IRandomSource
    {
        /// <inheritdoc />
        public float Value => Random.value;

        /// <inheritdoc />
        public int Range(int minInclusive, int maxExclusive)
        {
            return Random.Range(minInclusive, maxExclusive);
        }

        /// <inheritdoc />
        public float Range(float minInclusive, float maxInclusive)
        {
            return Random.Range(minInclusive, maxInclusive);
        }
    }
}
