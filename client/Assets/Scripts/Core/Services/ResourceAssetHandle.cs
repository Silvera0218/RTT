using System;
using MiniGameKit.Core;

namespace MiniGameKit.Core
{
    internal sealed class ResourceAssetHandle<T> : IAssetHandle<T> where T : UnityEngine.Object
    {
        private readonly Action<ResourceAssetHandle<T>> release;

        public ResourceAssetHandle(T asset, Action<ResourceAssetHandle<T>> release)
        {
            Asset = asset != null ? asset : throw new ArgumentNullException(nameof(asset));
            this.release = release;
        }

        public T Asset { get; private set; }

        public void Dispose()
        {
            if (Asset == null)
            {
                return;
            }

            release?.Invoke(this);
            Asset = null;
        }
    }
}
