using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Core;
using UnityEngine;

namespace MiniGameKit.UI
{
    /// <summary>
    /// Loads configured UI prefabs and owns their asset, mount, and view lifetimes.
    /// </summary>
    public sealed class UIViewLoader : IUIViewLoader
    {
        private readonly IAssetService assetService;
        private readonly IUIService uiService;
        private readonly UIConfig uiConfig;
        private readonly List<ILoadedHandle> loadedViews = new List<ILoadedHandle>();
        private bool isDisposed;

        /// <summary>
        /// Creates a loader backed by the application asset service and UI composition contracts.
        /// </summary>
        public UIViewLoader(IAssetService assetService, IUIService uiService, UIConfig uiConfig)
        {
            this.assetService = assetService ?? throw new ArgumentNullException(nameof(assetService));
            this.uiService = uiService ?? throw new ArgumentNullException(nameof(uiService));
            this.uiConfig = uiConfig ?? throw new ArgumentNullException(nameof(uiConfig));
        }

        /// <summary>
        /// Loads, mounts, and tracks the configured UI prefab for a view identity.
        /// </summary>
        public async Task<ILoadedUIViewHandle<TView>> LoadAsync<TView>(
            UIViewKey viewKey,
            CancellationToken cancellationToken)
            where TView : Component
        {
            ThrowIfDisposed();
            if (uiConfig.Get(viewKey).IsBuiltIn)
                throw new InvalidOperationException("UI view is authored on the application root: " + viewKey);
            IAssetHandle<GameObject> assetHandle = await LoadPrefabAsync(
                uiConfig.Get(viewKey).Address,
                cancellationToken);
            try
            {
                using (var measurement = LoadingOperation.Measure("Instantiate/" + viewKey))
                {
                    ILoadedUIViewHandle<TView> loadedHandle = CreateLoadedView<TView>(assetHandle, viewKey);
                    assetHandle = null;
                    measurement.Complete();
                    return loadedHandle;
                }
            }
            catch
            {
                assetHandle?.Dispose();
                throw;
            }
        }

        private async Task<IAssetHandle<GameObject>> LoadPrefabAsync(string address, CancellationToken cancellationToken)
        {
            IAssetHandle<GameObject> handle = await assetService.LoadAsync<GameObject>(address, cancellationToken);
            try
            {
                ThrowIfDisposed();
                cancellationToken.ThrowIfCancellationRequested();
                if (handle == null || handle.Asset == null)
                    throw new InvalidOperationException("UI view prefab is null: " + address);
                return handle;
            }
            catch
            {
                handle?.Dispose();
                throw;
            }
        }

        private ILoadedUIViewHandle<TView> CreateLoadedView<TView>(
            IAssetHandle<GameObject> assetHandle,
            UIViewKey viewKey)
            where TView : Component
        {
            GameObject instance = UnityEngine.Object.Instantiate(assetHandle.Asset);
            IUIViewHandle mountHandle = null;
            try
            {
                TView view = RequireView<TView>(instance, viewKey);
                mountHandle = uiService.Mount(instance.transform, viewKey);
                var loadedHandle = new LoadedViewHandle<TView>(this, view, mountHandle, assetHandle);
                Register(loadedHandle);
                return loadedHandle;
            }
            catch
            {
                mountHandle?.Dispose();
                if (mountHandle == null)
                    DestroyInstance(instance);
                throw;
            }
        }

        private TView RequireView<TView>(GameObject instance, UIViewKey viewKey) where TView : Component
        {
            TView view = instance.GetComponent<TView>();
            if (view == null)
                throw new InvalidOperationException("UI view " + viewKey + " root is missing " + typeof(TView).Name + ".");
            return view;
        }

        private void Register(ILoadedHandle loadedHandle)
        {
            ThrowIfDisposed();
            loadedViews.Add(loadedHandle);
        }

        /// <summary>Releases all loaded views and prevents future load requests.</summary>
        public void Dispose()
        {
            if (isDisposed)
                return;

            isDisposed = true;
            Exception firstException = null;
            for (int i = loadedViews.Count - 1; i >= 0; i--)
            {
                try
                {
                    loadedViews[i].Dispose();
                }
                catch (Exception exception) when (firstException == null)
                {
                    firstException = exception;
                }
                catch
                {
                }
            }

            loadedViews.Clear();
            if (firstException != null)
                ExceptionDispatchInfo.Capture(firstException).Throw();
        }

        private static void DestroyInstance(GameObject instance)
        {
            if (UnityEngine.Application.isPlaying)
                UnityEngine.Object.Destroy(instance);
            else
                UnityEngine.Object.DestroyImmediate(instance);
        }

        private void Release(ILoadedHandle handle)
        {
            loadedViews.Remove(handle);
        }

        private void ThrowIfDisposed()
        {
            if (isDisposed)
                throw new ObjectDisposedException(nameof(UIViewLoader));
        }

        private interface ILoadedHandle : IDisposable
        {
        }

        private sealed class LoadedViewHandle<TView> : ILoadedUIViewHandle<TView>, ILoadedHandle
            where TView : Component
        {
            private UIViewLoader owner;
            private IUIViewHandle mountHandle;
            private IAssetHandle<GameObject> assetHandle;

            public LoadedViewHandle(
                UIViewLoader owner,
                TView view,
                IUIViewHandle mountHandle,
                IAssetHandle<GameObject> assetHandle)
            {
                this.owner = owner;
                View = view;
                this.mountHandle = mountHandle;
                this.assetHandle = assetHandle;
            }

            public TView View { get; private set; }

            public void Dispose()
            {
                UIViewLoader currentOwner = owner;
                if (currentOwner == null)
                    return;

                owner = null;
                Exception firstException = UnbindView();
                firstException = DisposeOwned(mountHandle, firstException);
                firstException = DisposeOwned(assetHandle, firstException);
                mountHandle = null;
                assetHandle = null;
                View = null;
                currentOwner.Release(this);
                if (firstException != null)
                    ExceptionDispatchInfo.Capture(firstException).Throw();
            }

            private Exception UnbindView()
            {
                try
                {
                    if (View is IUIViewLifecycle lifecycle)
                        lifecycle.Unbind();
                }
                catch (Exception exception)
                {
                    return exception;
                }
                return null;
            }

            private static Exception DisposeOwned(IDisposable disposable, Exception firstException)
            {
                try
                {
                    disposable?.Dispose();
                }
                catch (Exception exception) when (firstException == null)
                {
                    return exception;
                }
                catch
                {
                }
                return firstException;
            }
        }
    }
}
