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
        private readonly LoadingView builtInView;
        private ILoadedUIViewHandle<LoadingView> viewHandle;
        private PendingLoadOperation pendingLoad;
        private int visibilityVersion;
        private bool isDisposed;
        private bool loadFailureReported;

        /// <summary>Uses a persistent, scene-authored view without acquiring a remote asset handle.</summary>
        public LoadingOverlayService(LoadingView builtInView)
        {
            this.builtInView = builtInView != null ? builtInView : throw new ArgumentNullException(nameof(builtInView));
            builtInView.ValidateStartupBindings();
            builtInView.SetProgress(0f, string.Empty);
        }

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
            cancellationToken.ThrowIfCancellationRequested();
            if (builtInView != null)
            {
                visibilityVersion++;
                builtInView.Show();
                return Task.CompletedTask;
            }
            if (viewHandle != null)
            {
                visibilityVersion++;
                return Task.CompletedTask;
            }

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
            if (builtInView != null) builtInView.SetProgress(progress, status);
            else viewHandle?.View.SetProgress(progress, status);
        }

        /// <summary>Keeps coverage through a rendered frame of the destination UI.</summary>
        public async Task HideAfterPresentationAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            int version = visibilityVersion;
            LoadingView view = builtInView != null ? builtInView : viewHandle?.View;
            if (view != null) await MiniGameKit.Core.LoadingOperation.RunAsync("FirstPresentation",
                () => view.WaitForPresentationAsync(cancellationToken));
            cancellationToken.ThrowIfCancellationRequested();
            if (!isDisposed && version == visibilityVersion)
            { SetProgress(1f, "加载完成"); Hide(); }
        }

        public async Task<bool> WaitForRetryAsync(string title, string message, bool canEditAccount, CancellationToken cancellationToken)
        {
            await ShowAsync(cancellationToken);
            LoadingView view = builtInView != null ? builtInView : viewHandle?.View;
            if (view == null) throw new InvalidOperationException("Loading recovery view is unavailable.");
            return await view.WaitForRetryAsync(title, message, canEditAccount, cancellationToken);
        }

        /// <summary>Hides and releases the loading overlay when it is visible.</summary>
        public void Hide()
        {
            if (isDisposed)
                return;

            visibilityVersion++;
            pendingLoad = null;
            if (builtInView != null) builtInView.gameObject.SetActive(false);
            viewHandle?.Dispose();
            viewHandle = null;
        }

        /// <summary>Releases overlay ownership and prevents further use.</summary>
        public void Dispose()
        {
            if (isDisposed)
                return;

            // The application root owns the built-in view, including startup failure/retry coverage.
            if (builtInView == null) Hide();
            visibilityVersion++;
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
