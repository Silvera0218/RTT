using System;
using MiniGameKit.Core;

namespace MiniGameKit.Assets.YooAsset
{
    internal sealed class YooAssetHandle<T> : IAssetHandle<T> where T : UnityEngine.Object
    {
        private readonly Action<YooAssetHandle<T>> release;
        private bool isDisposed;

        internal YooAssetHandle(T asset, Action<YooAssetHandle<T>> release)
        {
            Asset = asset != null ? asset : throw new ArgumentNullException(nameof(asset));
            this.release = release ?? throw new ArgumentNullException(nameof(release));
        }

        public T Asset { get; }

        public void Dispose()
        {
            if (isDisposed)
                return;

            isDisposed = true;
            release(this);
        }
    }
}
