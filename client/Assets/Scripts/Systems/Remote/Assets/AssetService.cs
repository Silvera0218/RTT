using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Core;
using UnityEngine.SceneManagement;

namespace MiniGameKit.Assets.YooAsset
{
    public sealed class AssetService : IAssetService
    {
        private readonly MiniGameKitSettings settings;
        private readonly IAssetPackageAdapter adapter;
        private readonly Dictionary<AssetKey, IAssetPackageOperation> serviceOwnedAssets =
            new Dictionary<AssetKey, IAssetPackageOperation>();
        private readonly Dictionary<IDisposable, IDisposable> clientOwnedOperations =
            new Dictionary<IDisposable, IDisposable>();
        private Task initializeTask;
        private bool isInitialized;
        private bool isDisposed;

        public AssetService(MiniGameKitSettings settings)
            : this(settings, new YooAssetPackageAdapter())
        {
        }

        internal AssetService(MiniGameKitSettings settings, IAssetPackageAdapter adapter)
        {
            this.settings = settings != null ? settings : throw new ArgumentNullException(nameof(settings));
            this.adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
        }

        public Task InitializeAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (isInitialized)
                return Task.CompletedTask;

            if (initializeTask == null)
                initializeTask = InitializeCoreAsync(cancellationToken);
            return initializeTask;
        }

        public T Load<T>(string address) where T : UnityEngine.Object
        {
            RequireInitialized();
            string normalizedAddress = AssetAddress.Validate(address);
            var key = new AssetKey(typeof(T), normalizedAddress);
            if (serviceOwnedAssets.TryGetValue(key, out IAssetPackageOperation cached))
                return RequireAsset<T>(cached, normalizedAddress);

            IAssetPackageOperation operation = adapter.LoadAsset(normalizedAddress, typeof(T), true);
            try
            {
                EnsureSucceeded(operation.Succeeded, "load", normalizedAddress, operation.Error);
                T asset = RequireAsset<T>(operation, normalizedAddress);
                serviceOwnedAssets.Add(key, operation);
                return asset;
            }
            catch
            {
                operation.Dispose();
                throw;
            }
        }

        public async Task<IAssetHandle<T>> LoadAsync<T>(
            string address,
            CancellationToken cancellationToken)
            where T : UnityEngine.Object
        {
            RequireInitialized();
            string normalizedAddress = AssetAddress.Validate(address);
            cancellationToken.ThrowIfCancellationRequested();
            IAssetPackageOperation operation = adapter.LoadAsset(normalizedAddress, typeof(T), false);

            try
            {
                await operation.Completion;
                cancellationToken.ThrowIfCancellationRequested();
                ThrowIfDisposed();
                EnsureSucceeded(operation.Succeeded, "load async", normalizedAddress, operation.Error);
                T asset = RequireAsset<T>(operation, normalizedAddress);
                YooAssetHandle<T> handle = null;
                handle = new YooAssetHandle<T>(asset, released => ReleaseClientHandle(released));
                clientOwnedOperations.Add(handle, operation);
                return handle;
            }
            catch
            {
                operation.Dispose();
                throw;
            }
        }

        public async Task<ISceneHandle> LoadSceneAsync(
            string sceneAddress,
            LoadSceneMode mode,
            CancellationToken cancellationToken)
        {
            RequireInitialized();
            string normalizedAddress = AssetAddress.Validate(sceneAddress);
            cancellationToken.ThrowIfCancellationRequested();
            IScenePackageOperation operation = adapter.LoadScene(normalizedAddress, mode, false);

            try
            {
                await operation.Completion;
                cancellationToken.ThrowIfCancellationRequested();
                ThrowIfDisposed();
                EnsureSucceeded(operation.Succeeded, "load scene", normalizedAddress, operation.Error);
                if (!operation.Scene.IsValid() || !operation.Scene.isLoaded)
                {
                    throw new YooAssetOperationException(
                        settings.PackageName,
                        "load scene",
                        normalizedAddress,
                        "operation completed without a loaded scene");
                }

                YooSceneHandle handle = null;
                handle = new YooSceneHandle(operation.Scene, released => ReleaseClientHandle(released));
                clientOwnedOperations.Add(handle, operation);
                return handle;
            }
            catch
            {
                operation.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            if (isDisposed)
                return;

            isDisposed = true;
            foreach (IDisposable operation in clientOwnedOperations.Values)
                operation.Dispose();
            clientOwnedOperations.Clear();

            foreach (IAssetPackageOperation operation in serviceOwnedAssets.Values)
                operation.Dispose();
            serviceOwnedAssets.Clear();
            adapter.Dispose();
        }

        private async Task InitializeCoreAsync(CancellationToken cancellationToken)
        {
            settings.ValidateForStartup();
            await adapter.InitializeAsync(settings, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            ThrowIfDisposed();
            isInitialized = true;
        }

        private void ReleaseClientHandle(IDisposable handle)
        {
            if (!clientOwnedOperations.TryGetValue(handle, out IDisposable operation))
                return;

            clientOwnedOperations.Remove(handle);
            operation.Dispose();
        }

        private T RequireAsset<T>(IAssetPackageOperation operation, string address)
            where T : UnityEngine.Object
        {
            T asset = operation.Asset as T;
            if (asset == null)
            {
                throw new YooAssetOperationException(
                    settings.PackageName,
                    "resolve asset",
                    address,
                    $"asset is null or is not {typeof(T).Name}");
            }

            return asset;
        }

        private void EnsureSucceeded(bool succeeded, string phase, string target, string error)
        {
            if (!succeeded)
            {
                throw new YooAssetOperationException(
                    settings.PackageName,
                    phase,
                    target,
                    string.IsNullOrWhiteSpace(error) ? "unknown error" : error);
            }
        }

        private void RequireInitialized()
        {
            ThrowIfDisposed();
            if (!isInitialized)
                throw new InvalidOperationException("AssetService must be initialized before loading assets.");
        }

        private void ThrowIfDisposed()
        {
            if (isDisposed)
                throw new ObjectDisposedException(nameof(AssetService));
        }

        private readonly struct AssetKey : IEquatable<AssetKey>
        {
            public AssetKey(Type type, string address)
            {
                Type = type;
                Address = address;
            }

            private Type Type { get; }
            private string Address { get; }

            public bool Equals(AssetKey other) => Type == other.Type && Address == other.Address;
            public override bool Equals(object obj) => obj is AssetKey other && Equals(other);
            public override int GetHashCode()
            {
                unchecked
                {
                    return ((Type != null ? Type.GetHashCode() : 0) * 397)
                        ^ (Address != null ? Address.GetHashCode() : 0);
                }
            }
        }
    }
}
