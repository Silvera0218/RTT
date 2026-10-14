using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Core;
using UnityEngine;
using UnityEngine.U2D;

namespace MiniGameKit.UI
{
    public sealed class UISpriteAtlasService : IUISpriteAtlasService
    {
        private const string AddressPrefix = "UI/Sprites/";

        private readonly IAssetService assetService;
        private readonly CancellationTokenSource lifetimeCancellation = new CancellationTokenSource();
        private readonly Dictionary<string, IAssetHandle<SpriteAtlas>> requestedAtlases =
            new Dictionary<string, IAssetHandle<SpriteAtlas>>(StringComparer.Ordinal);
        private readonly Dictionary<string, Task<IAssetHandle<SpriteAtlas>>> pendingAtlasLoads =
            new Dictionary<string, Task<IAssetHandle<SpriteAtlas>>>(StringComparer.Ordinal);
        private bool isDisposed;

        public UISpriteAtlasService(IAssetService assetService)
        {
            this.assetService = assetService ?? throw new ArgumentNullException(nameof(assetService));
            SpriteAtlasManager.atlasRequested += OnAtlasRequested;
        }

        public Task<IAssetHandle<SpriteAtlas>> LoadAsync(
            string atlasName,
            CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            string address = GetAddress(atlasName);
            return assetService.LoadAsync<SpriteAtlas>(address, cancellationToken);
        }

        public void Dispose()
        {
            if (isDisposed)
                return;

            isDisposed = true;
            SpriteAtlasManager.atlasRequested -= OnAtlasRequested;
            lifetimeCancellation.Cancel();
            lifetimeCancellation.Dispose();

            foreach (IAssetHandle<SpriteAtlas> handle in requestedAtlases.Values)
                handle.Dispose();
            requestedAtlases.Clear();
            pendingAtlasLoads.Clear();
        }

        private void OnAtlasRequested(string atlasName, Action<SpriteAtlas> callback)
        {
            if (isDisposed || callback == null)
                return;

            _ = CompleteAtlasRequestAsync(atlasName, callback);
        }

        private async Task CompleteAtlasRequestAsync(string atlasName, Action<SpriteAtlas> callback)
        {
            try
            {
                if (requestedAtlases.TryGetValue(atlasName, out IAssetHandle<SpriteAtlas> cached))
                {
                    callback(cached.Asset);
                    return;
                }

                if (!pendingAtlasLoads.TryGetValue(
                        atlasName,
                        out Task<IAssetHandle<SpriteAtlas>> loadTask))
                {
                    loadTask = assetService.LoadAsync<SpriteAtlas>(
                        GetAddress(atlasName),
                        lifetimeCancellation.Token);
                    pendingAtlasLoads.Add(atlasName, loadTask);
                }

                IAssetHandle<SpriteAtlas> loaded = await loadTask;
                pendingAtlasLoads.Remove(atlasName);
                if (isDisposed)
                {
                    loaded?.Dispose();
                    return;
                }

                if (!requestedAtlases.TryGetValue(atlasName, out cached))
                {
                    cached = loaded;
                    requestedAtlases.Add(atlasName, cached);
                }
                else if (!ReferenceEquals(cached, loaded))
                {
                    loaded?.Dispose();
                }

                if (cached?.Asset != null)
                    callback(cached.Asset);
            }
            catch (OperationCanceledException) when (isDisposed)
            {
            }
            catch (Exception exception)
            {
                if (!string.IsNullOrEmpty(atlasName))
                    pendingAtlasLoads.Remove(atlasName);
                Debug.LogException(exception);
            }
        }

        private static string GetAddress(string atlasName)
        {
            if (string.IsNullOrWhiteSpace(atlasName))
                throw new ArgumentException("UI sprite atlas name must not be empty.", nameof(atlasName));

            for (int i = 0; i < atlasName.Length; i++)
            {
                char value = atlasName[i];
                if (value < 0x21 || value > 0x7e || value == '/' || value == '\\')
                {
                    throw new ArgumentException(
                        "UI sprite atlas name must be a printable ASCII leaf name.",
                        nameof(atlasName));
                }
            }

            return AddressPrefix + atlasName;
        }

        private void ThrowIfDisposed()
        {
            if (isDisposed)
                throw new ObjectDisposedException(nameof(UISpriteAtlasService));
        }
    }
}
