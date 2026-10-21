using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.UI;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MiniGameKit.Application
{
    /// <summary>
    /// Owns the single persistent application host and its ordered startup/shutdown.
    /// Products provide composition and lifecycle hooks instead of hiding Unity callbacks.
    /// Serialized field names remain compatible with existing project AppRoot prefabs.
    /// </summary>
    [DefaultExecutionOrder(-10000)]
    [DisallowMultipleComponent]
    public abstract class ApplicationRootBase : MonoBehaviour
    {
        private static ApplicationRootBase current;

        [SerializeField] private UnityEngine.Camera mainCamera = null;
        [SerializeField] private UIRoot uiRoot = null;
        [SerializeField] private UIConfig uiConfig = null;
        [SerializeField] private EventSystem eventSystem = null;
        [SerializeField] private Transform servicesRoot = null;

        private readonly CancellationTokenSource startupCancellation = new CancellationTokenSource();
        private ApplicationFlowCoordinator applicationFlow;
        private Task shutdownTask;
        private bool ownsApplication;

        /// <summary>Gets the authored persistent camera.</summary>
        protected UnityEngine.Camera MainCamera => mainCamera;
        /// <summary>Gets the authored UI layer hierarchy.</summary>
        protected UIRoot UIRoot => uiRoot;
        /// <summary>Gets the product's UI configuration asset.</summary>
        protected UIConfig UIConfig => uiConfig;
        /// <summary>Gets the persistent UI event system.</summary>
        protected EventSystem EventSystem => eventSystem;
        /// <summary>Gets the parent for process-lifetime service objects.</summary>
        protected Transform ServicesRoot => servicesRoot;

        /// <summary>
        /// Creates the context and ordered product modules after all startup validation.
        /// The coordinator owns the resulting services once initialization begins.
        /// </summary>
        protected abstract AppServiceContext CreateApplicationContext(out IEnumerable<IApplicationModule> modules);

        /// <summary>Validates product references before any UI validation or service creation.</summary>
        protected virtual void ValidateProjectReferences() { }

        /// <summary>Validates product contracts after the UI root and configuration are validated.</summary>
        protected virtual void ValidateApplication() { }

        /// <summary>Runs after modules receive the pause/resume event.</summary>
        protected virtual void OnApplicationPaused(bool paused) { }

        /// <summary>Runs after modules receive the quit event; synchronous persistence belongs here.</summary>
        protected virtual void OnApplicationQuitting() { }

        /// <summary>
        /// Runs after startup cancellation and before coordinator shutdown. Await final persistence here.
        /// Shutdown must complete even when this hook fails; it does not receive the cancelled startup token.
        /// </summary>
        protected virtual Task BeforeApplicationShutdownAsync() => Task.CompletedTask;

        /// <summary>Releases product-owned references after coordinator shutdown, including failure paths.</summary>
        protected virtual void OnApplicationShutdown() { }

        /// <summary>Lets a product offer recovery using UI that survives disposal of a failed service scope.</summary>
        protected virtual Task<bool> WaitForStartupRetryAsync(Exception error, CancellationToken token)
            => Task.FromResult(false);

        protected void Awake()
        {
            if (current != null && current != this)
            {
                Destroy(gameObject);
                return;
            }

            current = this;
            ownsApplication = true;
            DontDestroyOnLoad(gameObject);

            try
            {
                if (mainCamera == null || uiRoot == null || uiConfig == null || eventSystem == null
                    || servicesRoot == null)
                {
                    throw new InvalidOperationException(GetType().Name
                        + " is missing one or more required infrastructure references.");
                }

                ValidateProjectReferences();
                uiRoot.ValidateForStartup();
                uiConfig.ValidateForStartup();
                ValidateApplication();
                AppServiceContext context = CreateApplicationContext(out IEnumerable<IApplicationModule> modules);
                applicationFlow = new ApplicationFlowCoordinator(context, modules);
            }
            catch (Exception exception)
            {
                enabled = false;
                Debug.LogException(exception, this);
            }
        }

        protected async void Start()
        {
            if (!ownsApplication || current != this || applicationFlow == null || shutdownTask != null)
                return;

            try
            {
                while (!startupCancellation.IsCancellationRequested)
                {
                    try
                    {
                        await applicationFlow.InitializeAsync(startupCancellation.Token);
                        return;
                    }
                    catch (OperationCanceledException) when (startupCancellation.IsCancellationRequested) { throw; }
                    catch (Exception error)
                    {
                        Debug.LogException(error, this);
                        await applicationFlow.ShutdownAsync();
                        if (!await WaitForStartupRetryAsync(error, startupCancellation.Token)) return;
                        startupCancellation.Token.ThrowIfCancellationRequested();
                        OnApplicationShutdown();
                        AppServiceContext context = CreateApplicationContext(out IEnumerable<IApplicationModule> modules);
                        applicationFlow = new ApplicationFlowCoordinator(context, modules);
                    }
                }
            }
            catch (OperationCanceledException) when (startupCancellation.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        protected void OnApplicationPause(bool paused)
        {
            if (!ownsApplication || shutdownTask != null)
                return;

            try { applicationFlow?.OnApplicationPause(paused); }
            catch (Exception exception) { Debug.LogException(exception, this); }
            try { OnApplicationPaused(paused); }
            catch (Exception exception) { Debug.LogException(exception, this); }
        }

        protected void OnApplicationQuit()
        {
            if (!ownsApplication || shutdownTask != null)
                return;

            try { applicationFlow?.OnApplicationQuit(); }
            catch (Exception exception) { Debug.LogException(exception, this); }
            try { OnApplicationQuitting(); }
            catch (Exception exception) { Debug.LogException(exception, this); }
        }

        protected async void OnDestroy()
        {
            try
            {
                await ShutdownApplicationAsync();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        private Task ShutdownApplicationAsync()
        {
            if (shutdownTask == null)
                shutdownTask = ShutdownCoreAsync();
            return shutdownTask;
        }

        private async Task ShutdownCoreAsync()
        {
            bool wasOwner = ownsApplication;
            ownsApplication = false;
            if (ReferenceEquals(current, this))
                current = null;

            ApplicationFlowCoordinator flow = applicationFlow;
            applicationFlow = null;
            try
            {
                try { startupCancellation.Cancel(); }
                catch (Exception exception) { Debug.LogException(exception, this); }

                if (wasOwner)
                {
                    try { await BeforeApplicationShutdownAsync(); }
                    catch (Exception exception) { Debug.LogException(exception, this); }
                }

                if (flow != null)
                    await flow.ShutdownAsync();
            }
            finally
            {
                try
                {
                    if (wasOwner)
                        OnApplicationShutdown();
                }
                finally
                {
                    startupCancellation.Dispose();
                }
            }
        }
    }
}
