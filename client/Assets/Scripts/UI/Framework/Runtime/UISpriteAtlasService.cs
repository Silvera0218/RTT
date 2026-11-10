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
        private readonly HashSet<string> reportedAtlasFailures = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<PreloadedAtlasHandle>> preloadedAtlases =
            new Dictionary<string, List<PreloadedAtlasHandle>>(StringComparer.Ordinal);

        public UISpriteAtlasService(IAssetService assetService)
        {
            this.assetService = assetService ?? throw new ArgumentNullException(nameof(assetService));
            SpriteAtlasManager.atlasRequested += OnAtlasRequested;
        }

        public async Task<IAssetHandle<SpriteAtlas>> LoadAsync(
            string atlasName,
            CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            string address = GetAddress(atlasName);
            var loaded = await assetService.LoadAsync<SpriteAtlas>(address, cancellationToken);
            if (isDisposed || cancellationToken.IsCancellationRequested)
            {
                loaded?.Dispose(); cancellationToken.ThrowIfCancellationRequested(); ThrowIfDisposed();
            }
            if (loaded == null || loaded.Asset == null)
            {
                loaded?.Dispose(); throw new InvalidOperationException("UI atlas is missing: " + address);
            }
            var handle = new PreloadedAtlasHandle(this, atlasName, loaded);
            if (!preloadedAtlases.TryGetValue(atlasName, out var handles))
                preloadedAtlases.Add(atlasName, handles = new List<PreloadedAtlasHandle>());
            handles.Add(handle);
            reportedAtlasFailures.Remove(atlasName);
            return handle;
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
            // Explicit preload handles belong to their callers; releasing this service never double-disposes them.
            preloadedAtlases.Clear();
            reportedAtlasFailures.Clear();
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
                // Reuse page-owned preloads for Unity's atlas binding callback. Taking another cached
                // lease here would keep battle atlases alive until application shutdown.
                if (preloadedAtlases.TryGetValue(atlasName, out var preloads) && preloads.Count > 0)
                {
                    callback(preloads[0].Asset);
                    return;
                }
                if (requestedAtlases.TryGetValue(atlasName, out IAssetHandle<SpriteAtlas> cached))
                {
                    callback(cached.Asset);
                    return;
                }

                if (!pendingAtlasLoads.TryGetValue(
                        atlasName,
                        out Task<IAssetHandle<SpriteAtlas>> loadTask))
                {
                    loadTask = LoadRequestedAtlasAsync(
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
                if (loaded == null || loaded.Asset == null)
                {
                    loaded?.Dispose();
                    throw new InvalidOperationException("Loaded UI atlas is empty: " + GetAddress(atlasName));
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
                {
                    reportedAtlasFailures.Remove(atlasName);
                    callback(cached.Asset);
                }
            }
            catch (OperationCanceledException) when (isDisposed)
            {
            }
            catch (Exception exception)
            {
                if (!string.IsNullOrEmpty(atlasName))
                    pendingAtlasLoads.Remove(atlasName);
                if (reportedAtlasFailures.Add(atlasName ?? string.Empty))
                    Debug.LogError("[UI.Resource] UI/Sprites/" + atlasName + ": " + exception.Message + "; failed atlas binding skipped.");
            }
        }

        private async Task<IAssetHandle<SpriteAtlas>> LoadRequestedAtlasAsync(
            string address,
            CancellationToken cancellationToken)
        {
            // Unity may request an atlas before the startup resource step has finished.
            // Share its initialization task and keep this request pending until assets are ready.
            await assetService.InitializeAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            ThrowIfDisposed();
            return await assetService.LoadAsync<SpriteAtlas>(address, cancellationToken);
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

        private sealed class PreloadedAtlasHandle : IAssetHandle<SpriteAtlas>
        {
            private UISpriteAtlasService owner;
            private IAssetHandle<SpriteAtlas> handle;
            private readonly string name;
            public SpriteAtlas Asset => handle?.Asset;
            public PreloadedAtlasHandle(UISpriteAtlasService owner, string name, IAssetHandle<SpriteAtlas> handle)
            { this.owner = owner; this.name = name; this.handle = handle; }
            public void Dispose()
            {
                if (handle == null) return;
                if (owner.preloadedAtlases.TryGetValue(name, out var handles))
                { handles.Remove(this); if (handles.Count == 0) owner.preloadedAtlases.Remove(name); }
                var released = handle; handle = null; owner = null; released.Dispose();
            }
        }

        private void ThrowIfDisposed()
        {
            if (isDisposed)
                throw new ObjectDisposedException(nameof(UISpriteAtlasService));
        }
    }
}
