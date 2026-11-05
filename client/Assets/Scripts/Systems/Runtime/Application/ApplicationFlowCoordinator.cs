using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Core;
using MiniGameKit.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MiniGameKit.Application
{
    /// <summary>
    /// Runs framework and product startup steps in one reversible sequence.
    /// Product behaviour enters only through application modules, keeping the framework assembly reusable.
    /// </summary>
    public sealed class ApplicationFlowCoordinator : IDisposable
    {
        private readonly object lifecycleSync = new object();
        private readonly AppServiceContext context;
        private readonly IServiceFactory<AppServiceContext> serviceFactory;
        private readonly Func<Scene, IGameSceneInstaller> installerResolver;
        private readonly List<IApplicationModule> modules;
        private readonly CancellationTokenSource lifetimeCancellation = new CancellationTokenSource();
        private readonly List<IStartupStep> completedSteps = new List<IStartupStep>();
        private IServiceScope applicationScope;
        private ISceneHandle sceneHandle;
        private IGameSceneInstaller sceneInstaller;
        private ILoadingOverlayService loadingOverlay;
        private IStartupStep currentStep;
        private Task initializationTask;
        private Task cleanupTask;
        private Task shutdownTask;
        private bool isInitialized;
        private bool shutdownRequested;
        private bool isDisposed;

        public ApplicationFlowCoordinator(
            AppServiceContext context,
            IEnumerable<IApplicationModule> modules,
            IServiceFactory<AppServiceContext> serviceFactory = null)
            : this(context, serviceFactory, FindSingleInstaller, modules)
        {
        }

        public ApplicationFlowCoordinator(
            AppServiceContext context,
            IServiceFactory<AppServiceContext> serviceFactory = null)
            : this(context, serviceFactory, FindSingleInstaller, null)
        {
        }

        internal ApplicationFlowCoordinator(
            AppServiceContext context,
            IServiceFactory<AppServiceContext> serviceFactory,
            Func<Scene, IGameSceneInstaller> installerResolver,
            IEnumerable<IApplicationModule> modules = null)
        {
            this.context = context ?? throw new ArgumentNullException(nameof(context));
            this.serviceFactory = serviceFactory ?? new AppServiceFactory();
            this.installerResolver = installerResolver ?? throw new ArgumentNullException(nameof(installerResolver));
            this.modules = CopyModules(modules);
        }

        public Task InitializeAsync(CancellationToken cancellationToken)
        {
            lock (lifecycleSync)
            {
                ThrowIfDisposed();
                if (shutdownRequested)
                {
                    throw new InvalidOperationException("Application startup cannot run after shutdown was requested.");
                }

                if (isInitialized)
                {
                    return Task.CompletedTask;
                }

                if (initializationTask == null)
                {
                    initializationTask = InitializeCoreAsync(cancellationToken);
                }

                return initializationTask;
            }
        }

        /// <summary>
        /// Requests cancellation and completes exactly one ordered rollback without blocking the Unity main thread.
        /// Callers that own a Unity lifecycle callback should await this task and log any failure at that boundary.
        /// </summary>
        public Task ShutdownAsync()
        {
            lock (lifecycleSync)
            {
                if (shutdownTask != null)
                {
                    return shutdownTask;
                }

                shutdownRequested = true;
                lifetimeCancellation.Cancel();
                Task activeInitialization = initializationTask;
                shutdownTask = ShutdownCoreAsync(activeInitialization);
                return shutdownTask;
            }
        }

        public void OnApplicationPause(bool paused)
        {
            if (IsUnavailable())
            {
                return;
            }

            for (int index = 0; index < modules.Count; index++)
            {
                modules[index].OnApplicationPause(paused);
            }
        }

        public void OnApplicationQuit()
        {
            if (IsUnavailable())
            {
                return;
            }

            for (int index = 0; index < modules.Count; index++)
            {
                modules[index].OnApplicationQuit();
            }
        }

        public void Dispose()
        {
            _ = ShutdownAsync();
        }

        private async Task InitializeCoreAsync(CancellationToken cancellationToken)
        {
            using (CancellationTokenSource linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                lifetimeCancellation.Token,
                cancellationToken))
            {
                try
                {
                    CancellationToken token = linkedCancellation.Token;
                    applicationScope = serviceFactory.CreateScope(context);
                    RegisterModuleServices();
                    List<StartupStepEntry> startupSteps = BuildStartupSteps();
                    ValidateStartupSteps(startupSteps);
                    float totalWeight = GetTotalWeight(startupSteps);
                    float completedWeight = 0f;
                    bool overlayShown = false;

                    for (int index = 0; index < startupSteps.Count; index++)
                    {
                        token.ThrowIfCancellationRequested();
                        StartupStepEntry entry = startupSteps[index];
                        if (!overlayShown && entry.RequiresLoadingOverlay)
                        {
                            loadingOverlay = applicationScope.Resolve<ILoadingOverlayService>();
                            await loadingOverlay.ShowAsync(token);
                            overlayShown = true;
                        }

                        currentStep = entry.Step;
                        if (overlayShown)
                        {
                            loadingOverlay.SetProgress(completedWeight / totalWeight, currentStep.DisplayName);
                        }

                        await LoadingOperation.RunAsync("Startup/" + currentStep.GetType().Name,
                            () => currentStep.ExecuteAsync(applicationScope, token));
                        token.ThrowIfCancellationRequested();
                        completedSteps.Add(currentStep);
                        completedWeight += currentStep.ProgressWeight;
                        currentStep = null;
                    }

                    if (overlayShown)
                    {
                        await loadingOverlay.HideAfterPresentationAsync(token);
                        loadingOverlay = null;
                    }

                    lock (lifecycleSync)
                    {
                        if (shutdownRequested)
                        {
                            throw new OperationCanceledException(token);
                        }

                        isInitialized = true;
                    }
                }
                catch
                {
                    // Keep the authored cover visible while rollback unloads the failed destination.
                    if (context.StartupLoadingView != null) context.StartupLoadingView.Show();
                    await BeginCleanupAsync();
                    throw;
                }
            }
        }

        private async Task ShutdownCoreAsync(Task activeInitialization)
        {
            if (activeInitialization != null)
            {
                try
                {
                    await activeInitialization;
                }
                catch (Exception)
                {
                    // The initialization caller receives its own failure; shutdown still owns final cleanup.
                }
            }

            await BeginCleanupAsync();
            lock (lifecycleSync)
            {
                isDisposed = true;
            }

            lifetimeCancellation.Dispose();
        }

        private Task BeginCleanupAsync()
        {
            lock (lifecycleSync)
            {
                if (cleanupTask == null)
                {
                    cleanupTask = CleanupCoreAsync();
                }

                return cleanupTask;
            }
        }

        private async Task CleanupCoreAsync()
        {
            IServiceScope scope = applicationScope;
            IStartupStep activeStep = currentStep;
            ILoadingOverlayService activeOverlay = loadingOverlay;
            var rollbackSteps = new List<IStartupStep>(completedSteps);
            currentStep = null;
            completedSteps.Clear();
            loadingOverlay = null;

            Exception firstFailure = null;
            if (activeStep != null)
            {
                firstFailure = await TryRollbackStepAsync(activeStep, scope, firstFailure);
            }

            for (int index = rollbackSteps.Count - 1; index >= 0; index--)
            {
                firstFailure = await TryRollbackStepAsync(rollbackSteps[index], scope, firstFailure);
            }

            firstFailure = TryCloseModules(firstFailure);
            firstFailure = TryHideLoadingOverlay(activeOverlay, firstFailure);
            firstFailure = TryDisposeScope(scope, firstFailure);
            applicationScope = null;
            isInitialized = false;
            if (firstFailure != null)
            {
                Debug.LogException(firstFailure);
            }
        }

        private async Task<Exception> TryRollbackStepAsync(
            IStartupStep step,
            IServiceScope scope,
            Exception firstFailure)
        {
            try
            {
                await step.RollbackAsync(scope, CancellationToken.None);
                return firstFailure;
            }
            catch (Exception exception)
            {
                return firstFailure ?? exception;
            }
        }

        private Exception TryCloseModules(Exception firstFailure)
        {
            for (int index = modules.Count - 1; index >= 0; index--)
            {
                try
                {
                    modules[index].Shutdown();
                }
                catch (Exception exception)
                {
                    firstFailure = firstFailure ?? exception;
                }
            }

            return firstFailure;
        }

        private static Exception TryDisposeScope(IServiceScope scope, Exception firstFailure)
        {
            try
            {
                scope?.Dispose();
            }
            catch (Exception exception)
            {
                firstFailure = firstFailure ?? exception;
            }

            return firstFailure;
        }

        private static Exception TryHideLoadingOverlay(ILoadingOverlayService overlay, Exception firstFailure)
        {
            try
            {
                overlay?.Hide();
            }
            catch (Exception exception)
            {
                firstFailure = firstFailure ?? exception;
            }

            return firstFailure;
        }

        private void RegisterModuleServices()
        {
            for (int index = 0; index < modules.Count; index++)
            {
                modules[index].RegisterServices(applicationScope);
            }
        }

        private List<StartupStepEntry> BuildStartupSteps()
        {
            var steps = new List<StartupStepEntry>
            {
                new StartupStepEntry(new FrameRateStartupStep(), context.StartupLoadingView != null),
                new StartupStepEntry(new AssetInitializationStartupStep(), context.StartupLoadingView != null)
            };
            for (int moduleIndex = 0; moduleIndex < modules.Count; moduleIndex++)
            {
                IEnumerable<IStartupStep> moduleSteps = modules[moduleIndex].CreateStartupSteps();
                if (moduleSteps == null)
                {
                    throw new InvalidOperationException("Application module returned a null startup-step sequence: "
                        + modules[moduleIndex].Id);
                }

                foreach (IStartupStep step in moduleSteps)
                {
                    bool requiresLoadingOverlay = !(step is IStartupStepLoadingPolicy policy)
                        || policy.RequiresLoadingOverlay;
                    steps.Add(new StartupStepEntry(step, requiresLoadingOverlay));
                }
            }

            steps.Add(new StartupStepEntry(new MainSceneStartupStep(this), true));
            return steps;
        }

        private static void ValidateStartupSteps(List<StartupStepEntry> startupSteps)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 0; index < startupSteps.Count; index++)
            {
                IStartupStep step = startupSteps[index].Step;
                if (step == null)
                {
                    throw new InvalidOperationException("Application startup-step sequence contains a null step.");
                }

                if (string.IsNullOrWhiteSpace(step.Id))
                {
                    throw new InvalidOperationException("Application startup-step ID is required.");
                }

                if (!ids.Add(step.Id))
                {
                    throw new InvalidOperationException("Application startup-step ID is duplicated: " + step.Id);
                }

                if (string.IsNullOrWhiteSpace(step.DisplayName))
                {
                    throw new InvalidOperationException("Application startup-step display text is required: " + step.Id);
                }

                if (step.ProgressWeight <= 0f || float.IsNaN(step.ProgressWeight)
                    || float.IsInfinity(step.ProgressWeight))
                {
                    throw new InvalidOperationException("Application startup-step weight must be positive: " + step.Id);
                }
            }
        }

        private static float GetTotalWeight(List<StartupStepEntry> startupSteps)
        {
            float total = 0f;
            for (int index = 0; index < startupSteps.Count; index++)
            {
                total += startupSteps[index].Step.ProgressWeight;
            }

            return total;
        }

        private async Task LoadAndInstallSceneAsync(CancellationToken cancellationToken)
        {
            IAssetService assetService = applicationScope.Resolve<IAssetService>();
            ISceneHandle loadedHandle = await assetService.LoadSceneAsync(
                context.MainSceneAddress,
                // Keep the empty bootstrap scene as a rollback destination. A late Single load
                // would otherwise replace a retried scene, and the only loaded scene cannot unload.
                LoadSceneMode.Additive,
                cancellationToken);
            IGameSceneInstaller loadedInstaller = null;
            try
            {
                if (!SceneManager.SetActiveScene(loadedHandle.Scene))
                    throw new InvalidOperationException("Loaded main scene could not be activated.");
                loadedInstaller = installerResolver(loadedHandle.Scene);
                await loadedInstaller.InstallAsync(
                    applicationScope,
                    new GameSceneContext(context.MainCamera, context.ServicesRoot, () => { }),
                    cancellationToken);

                sceneHandle = loadedHandle;
                sceneInstaller = loadedInstaller;
            }
            catch
            {
                loadedInstaller?.Uninstall();
                loadedHandle.Dispose();
                throw;
            }
        }

        private void UnloadInstalledScene()
        {
            sceneInstaller?.Uninstall();
            sceneInstaller = null;
            sceneHandle?.Dispose();
            sceneHandle = null;
        }

        private bool IsUnavailable()
        {
            lock (lifecycleSync)
            {
                return isDisposed || shutdownRequested || applicationScope == null;
            }
        }

        private void ThrowIfDisposed()
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException(nameof(ApplicationFlowCoordinator));
            }
        }

        private static List<IApplicationModule> CopyModules(IEnumerable<IApplicationModule> source)
        {
            var result = new List<IApplicationModule>();
            if (source == null)
            {
                return result;
            }

            foreach (IApplicationModule module in source)
            {
                // 启动模块顺序是回滚顺序的依据，构造时快照并尽早拒绝空项。
                if (module == null)
                {
                    throw new ArgumentException("Application modules cannot contain null entries.", nameof(source));
                }

                result.Add(module);
            }

            return result;
        }

        private readonly struct StartupStepEntry
        {
            internal StartupStepEntry(IStartupStep step, bool requiresLoadingOverlay)
            {
                Step = step;
                RequiresLoadingOverlay = requiresLoadingOverlay;
            }

            internal IStartupStep Step { get; }
            internal bool RequiresLoadingOverlay { get; }
        }

        private sealed class FrameRateStartupStep : IStartupStep
        {
            public string Id => "framework.device-frame-rate";
            public string DisplayName => "PREPARING DEVICE";
            public float ProgressWeight => 1f;

            public Task ExecuteAsync(IServiceScope serviceScope, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                serviceScope.Resolve<IDeviceService>().ApplyFrameRatePolicy();
                return Task.CompletedTask;
            }

            public Task RollbackAsync(IServiceScope serviceScope, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }
        }

        private sealed class AssetInitializationStartupStep : IStartupStep
        {
            public string Id => "framework.asset-initialization";
            public string DisplayName => "LOADING ASSETS";
            public float ProgressWeight => 2f;

            public Task ExecuteAsync(IServiceScope serviceScope, CancellationToken cancellationToken)
            {
                return serviceScope.Resolve<IAssetService>().InitializeAsync(cancellationToken);
            }

            public Task RollbackAsync(IServiceScope serviceScope, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }
        }

        private sealed class MainSceneStartupStep : IStartupStep
        {
            private readonly ApplicationFlowCoordinator owner;

            public MainSceneStartupStep(ApplicationFlowCoordinator owner)
            {
                this.owner = owner;
            }

            public string Id => "framework.main-scene";
            public string DisplayName => "LOADING MAIN SCENE";
            public float ProgressWeight => 4f;

            public Task ExecuteAsync(IServiceScope serviceScope, CancellationToken cancellationToken)
            {
                return owner.LoadAndInstallSceneAsync(cancellationToken);
            }

            public Task RollbackAsync(IServiceScope serviceScope, CancellationToken cancellationToken)
            {
                owner.UnloadInstalledScene();
                return Task.CompletedTask;
            }
        }

        private static IGameSceneInstaller FindSingleInstaller(Scene scene)
        {
            IGameSceneInstaller result = null;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int rootIndex = 0; rootIndex < roots.Length; rootIndex++)
            {
                MonoBehaviour[] behaviours = roots[rootIndex].GetComponentsInChildren<MonoBehaviour>(true);
                for (int componentIndex = 0; componentIndex < behaviours.Length; componentIndex++)
                {
                    if (!(behaviours[componentIndex] is IGameSceneInstaller candidate))
                    {
                        continue;
                    }

                    if (result != null && !ReferenceEquals(result, candidate))
                    {
                        throw new InvalidOperationException(
                            "Scene contains more than one IGameSceneInstaller: " + scene.path);
                    }

                    result = candidate;
                }
            }

            if (result == null)
            {
                throw new InvalidOperationException("Scene does not contain an IGameSceneInstaller: " + scene.path);
            }

            return result;
        }
    }
}
