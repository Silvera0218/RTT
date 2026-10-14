using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Core;
using UnityEngine;

namespace MiniGameKit.Data
{
    public interface IConfigAssetProvider
    {
        Task<TextAsset> LoadTextAssetAsync(string assetKey, CancellationToken ct = default);
        void Release(string assetKey);
        void ReleaseAll();
    }

    /// <summary>Compatibility name: all config loads use the injected application asset service.
    /// Owns one lease per request until Release; never initializes a second package.</summary>
    public sealed class ResourcesConfigAssetProvider : IConfigAssetProvider, IDisposable
    {
        private readonly IAssetService assets;
        private readonly Dictionary<string, Stack<IAssetHandle<TextAsset>>> leases =
            new Dictionary<string, Stack<IAssetHandle<TextAsset>>>(StringComparer.Ordinal);
        private bool disposed;

        public ResourcesConfigAssetProvider(IAssetService assets)
        {
            this.assets = assets ?? throw new ArgumentNullException(nameof(assets));
        }

        public async Task<TextAsset> LoadTextAssetAsync(string assetKey, CancellationToken ct = default)
        {
            if (disposed) throw new ObjectDisposedException(nameof(ResourcesConfigAssetProvider));
            if (string.IsNullOrWhiteSpace(assetKey)) throw new ArgumentException("Config key is required.", nameof(assetKey));
            // Collector contract: Config/<JSON leaf stem>; legacy containers pass Config/Json/<stem>.
            string address = "Config/" + Path.GetFileNameWithoutExtension(assetKey.Replace('\\', '/'));
            IAssetHandle<TextAsset> lease = await assets.LoadAsync<TextAsset>(address, ct);
            try
            {
                ct.ThrowIfCancellationRequested();
                if (disposed) throw new ObjectDisposedException(nameof(ResourcesConfigAssetProvider));
                if (!leases.TryGetValue(assetKey, out Stack<IAssetHandle<TextAsset>> owners))
                {
                    owners = new Stack<IAssetHandle<TextAsset>>();
                    leases.Add(assetKey, owners);
                }
                owners.Push(lease);
                return lease.Asset;
            }
            catch
            {
                lease.Dispose();
                throw;
            }
        }

        public void Release(string assetKey)
        {
            if (!leases.TryGetValue(assetKey, out Stack<IAssetHandle<TextAsset>> owners)) return;
            owners.Pop().Dispose();
            if (owners.Count == 0) leases.Remove(assetKey);
        }

        public void ReleaseAll()
        {
            foreach (Stack<IAssetHandle<TextAsset>> owners in leases.Values)
                while (owners.Count > 0) owners.Pop().Dispose();
            leases.Clear();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ReleaseAll();
        }
    }
}
