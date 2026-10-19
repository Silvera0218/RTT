using System;
using System.Threading;
using System.Threading.Tasks;

namespace MiniGameKit.UI
{
    /// <summary>
    /// Coordinates the configured loading overlay across application startup and scene transitions.
    /// </summary>
    public sealed class LoadingOverlayService : ILoadingOverlayService
    {
        private readonly IUIViewLoader viewLoader;
        private readonly UIViewKey loadingViewKey;
        private ILoadedUIViewHandle<LoadingView> viewHandle;
        private PendingLoadOperation pendingLoad;
        private int visibilityVersion;
        private bool isDisposed;
        private bool loadFailureReported;

        /// <summary>Creates the service with the loader that owns the overlay view lifetime.</summary>
        public LoadingOverlayService(IUIViewLoader viewLoader, UIViewKey loadingViewKey)
        {
            this.viewLoader = viewLoader ?? throw new ArgumentNullException(nameof(viewLoader));
            loadingViewKey.Validate(nameof(loadingViewKey));
            this.loadingViewKey = loadingViewKey;
        }

        /// <summary>Shows the loading overlay, coalescing concurrent load requests.</summary>
        public Task ShowAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (viewHandle != null)
                return Task.CompletedTask;

            PendingLoadOperation operation = pendingLoad;
            if (operation != null)
                return operation.Task;

            operation = new PendingLoadOperation(visibilityVersion);
            pendingLoad = operation;
            operation.Task = LoadAndShowAsync(operation, cancellationToken);
            return operation.Task;
        }

        private async Task LoadAndShowAsync(
            PendingLoadOperation operation,
            CancellationToken cancellationToken)
        {
            ILoadedUIViewHandle<LoadingView> loadedHandle = null;
            try
            {
                loadedHandle = await viewLoader.LoadAsync<LoadingView>(
                    loadingViewKey,
                    cancellationToken);

                if (isDisposed ||
                    operation.VisibilityVersion != visibilityVersion ||
                    !ReferenceEquals(pendingLoad, operation))
                {
                    ILoadedUIViewHandle<LoadingView> staleHandle = loadedHandle;
                    loadedHandle = null;
                    staleHandle.Dispose();
                    return;
                }

                viewHandle = loadedHandle;
                loadedHandle = null;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception error)
            {
                if (!loadFailureReported)
                {
                    loadFailureReported = true;
                    UnityEngine.Debug.LogError("[UI.Resource] Loading overlay " + loadingViewKey + " unavailable: " + error.Message + "; startup continues.");
                }
            }
            finally
            {
                if (ReferenceEquals(pendingLoad, operation))
                    pendingLoad = null;

                loadedHandle?.Dispose();
            }
        }

        /// <summary>Updates the visible overlay progress and status.</summary>
        public void SetProgress(float progress, string status)
        {
            ThrowIfDisposed();
            viewHandle?.View.SetProgress(progress, status);
        }

        /// <summary>Hides and releases the loading overlay when it is visible.</summary>
        public void Hide()
        {
            if (isDisposed)
                return;

            visibilityVersion++;
            pendingLoad = null;
            viewHandle?.Dispose();
            viewHandle = null;
        }

        /// <summary>Releases overlay ownership and prevents further use.</summary>
        public void Dispose()
        {
            if (isDisposed)
                return;

            Hide();
            isDisposed = true;
        }

        private void ThrowIfDisposed()
        {
            if (isDisposed)
                throw new ObjectDisposedException(nameof(LoadingOverlayService));
        }

        private sealed class PendingLoadOperation
        {
            public PendingLoadOperation(int visibilityVersion)
            {
                VisibilityVersion = visibilityVersion;
            }

            public int VisibilityVersion { get; }
            public Task Task { get; set; }
        }
    }
}
