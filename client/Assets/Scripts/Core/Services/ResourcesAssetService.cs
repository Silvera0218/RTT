using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MiniGameKit.Core
{
    public sealed class ResourcesAssetService : IAssetService
    {
        private readonly List<IDisposable> handles = new List<IDisposable>();
        private bool isInitialized;
        private bool isDisposed;

        public Task InitializeAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            cancellationToken.ThrowIfCancellationRequested();
            isInitialized = true;
            return Task.CompletedTask;
        }

        public async Task<IAssetHandle<T>> LoadAsync<T>(string address, CancellationToken cancellationToken)
            where T : UnityEngine.Object
        {
            RequireInitialized();
            string normalizedAddress = AssetAddress.Validate(address);
            cancellationToken.ThrowIfCancellationRequested();

            ResourceRequest request = Resources.LoadAsync<T>(normalizedAddress);
            await AwaitOperationAsync(request, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            T asset = request.asset as T;
            if (asset == null)
            {
                throw new FileNotFoundException(
                    "Resources asset was not found or had the wrong type: " + normalizedAddress,
                    normalizedAddress);
            }

            var handle = new ResourceAssetHandle<T>(asset, ReleaseAssetHandle);
            handles.Add(handle);
            return handle;
        }

        public T Load<T>(string address) where T : UnityEngine.Object
        {
            RequireInitialized();
            string normalizedAddress = AssetAddress.Validate(address);
            T asset = Resources.Load<T>(normalizedAddress);
            if (asset == null)
            {
                throw new FileNotFoundException(
                    "Resources asset was not found or had the wrong type: " + normalizedAddress,
                    normalizedAddress);
            }

            var handle = new ResourceAssetHandle<T>(asset, ReleaseAssetHandle);
            handles.Add(handle);
            return asset;
        }

        public async Task<ISceneHandle> LoadSceneAsync(
            string sceneName,
            LoadSceneMode mode,
            CancellationToken cancellationToken)
        {
            RequireInitialized();
            if (string.IsNullOrWhiteSpace(sceneName))
            {
                throw new ArgumentException("Scene name is required.", nameof(sceneName));
            }

            cancellationToken.ThrowIfCancellationRequested();
            AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName, mode);
            if (operation == null)
            {
                throw new InvalidOperationException("Unity did not create a load operation for scene: " + sceneName);
            }

            await AwaitOperationAsync(operation, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            Scene scene = SceneManager.GetSceneByName(sceneName);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                throw new InvalidOperationException("Unity completed the scene operation without a loaded scene: " + sceneName);
            }

            var handle = new SceneAssetHandle(scene, ReleaseSceneHandle);
            handles.Add(handle);
            return handle;
        }

        public void Dispose()
        {
            if (isDisposed)
            {
                return;
            }

            isDisposed = true;
            for (int i = handles.Count - 1; i >= 0; i--)
            {
                handles[i].Dispose();
            }

            handles.Clear();
        }

        private static Task AwaitOperationAsync(AsyncOperation operation, CancellationToken cancellationToken)
        {
            if (operation.isDone)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.CompletedTask;
            }

            var completion = new TaskCompletionSource<bool>();
            CancellationTokenRegistration cancellation = cancellationToken.Register(
                () => completion.TrySetCanceled(cancellationToken));
            operation.completed += _ => completion.TrySetResult(true);
            return AwaitAndDisposeRegistrationAsync(completion.Task, cancellation);
        }

        private static async Task AwaitAndDisposeRegistrationAsync(
            Task task,
            CancellationTokenRegistration registration)
        {
            using (registration)
            {
                await task;
            }
        }

        private void ReleaseAssetHandle<T>(ResourceAssetHandle<T> handle) where T : UnityEngine.Object
        {
            handles.Remove(handle);
            T asset = handle.Asset;
            if (asset != null && !(asset is GameObject) && !(asset is Component))
            {
                Resources.UnloadAsset(asset);
            }
        }

        private void ReleaseSceneHandle(SceneAssetHandle handle)
        {
            handles.Remove(handle);
            Scene scene = handle.Scene;
            if (scene.IsValid() && scene.isLoaded)
            {
                SceneManager.UnloadSceneAsync(scene);
            }
        }

        private void RequireInitialized()
        {
            ThrowIfDisposed();
            if (!isInitialized)
            {
                throw new InvalidOperationException("ResourcesAssetService must be initialized before loading assets.");
            }
        }

        private void ThrowIfDisposed()
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException(nameof(ResourcesAssetService));
            }
        }
    }
}
