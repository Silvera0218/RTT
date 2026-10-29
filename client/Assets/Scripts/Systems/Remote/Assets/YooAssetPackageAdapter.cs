using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.SceneManagement;
using YooAsset;

namespace MiniGameKit.Assets.YooAsset
{
    internal sealed class YooAssetPackageAdapter : IAssetPackageAdapter
    {
        // YooAssets owns packages for the process lifetime. Service-scope rollback must not
        // reinitialize or force-destroy a package that may still have live scene/asset leases.
        // Weak keys also allow a package removed by the host to be collected normally.
        private static readonly ConditionalWeakTable<ResourcePackage, PackageStartup> StartupStates =
            new ConditionalWeakTable<ResourcePackage, PackageStartup>();
        private ResourcePackage package;
        private PackageStartup packageState;
        private bool isDisposed;

        public async Task InitializeAsync(
            MiniGameKitSettings settings,
            CancellationToken cancellationToken)
        {
            CheckAvailable(cancellationToken);
            if (!YooAssets.Initialized)
                YooAssets.Initialize();

            ResourcePackage target = YooAssets.TryGetPackage(settings.PackageName)
                ?? YooAssets.CreatePackage(settings.PackageName);
            PackageStartup startup = StartupStates.GetValue(target, _ => new PackageStartup());
            await startup.Gate.WaitAsync(cancellationToken);
            try
            {
                CheckAvailable(cancellationToken);
                string configuration = settings.RemotePrimaryUrl + "\n" + settings.RemoteFallbackUrl
                    + "\n" + settings.VersionPointerFileName;
                if (startup.Configuration != null && startup.Configuration != configuration)
                    throw new InvalidOperationException("YooAsset package settings changed during this application session. Restart the application to change resource routing.");
                if (startup.Configuration == null && target.InitializeStatus != EOperationStatus.None)
                    throw new InvalidOperationException("YooAsset package was initialized outside this asset service: " + settings.PackageName);

                package = target;
                packageState = startup;
                YooAssets.SetDefaultPackage(target);
                await PreparePackageAsync(target, startup, configuration, settings, cancellationToken);
            }
            finally
            {
                startup.Gate.Release();
            }
        }

        private async Task PreparePackageAsync(ResourcePackage target, PackageStartup startup, string configuration,
            MiniGameKitSettings settings, CancellationToken cancellationToken)
        {
            if (target.InitializeStatus == EOperationStatus.Succeed && target.PackageValid)
            {
                // Retry the same manifest snapshot. Updating it while old scenes still hold
                // bundles can mix resource versions. Remove unreferenced failed providers so
                // configuration/scene preparation gets a real retry, preserving live leases.
                var cleanup = target.UnloadUnusedAssetsAsync();
                await cleanup.Task;
                CheckAvailable(cancellationToken);
                if (cleanup.Status != EOperationStatus.Succeed)
                    throw new YooAssetOperationException(settings.PackageName, "prepare startup retry",
                        settings.PackageName, cleanup.Error);
                return;
            }

            if (target.InitializeStatus != EOperationStatus.Succeed)
            {
                InitializeParameters parameters;
#if UNITY_EDITOR
                PackageInvokeBuildResult simulateResult =
                    EditorSimulateModeHelper.SimulateBuild(settings.PackageName);
                if (simulateResult == null || string.IsNullOrWhiteSpace(simulateResult.PackageRootDirectory))
                {
                    throw new YooAssetOperationException(
                        settings.PackageName,
                        "editor simulate build",
                        settings.PackageName,
                        "simulate build did not return a package root directory");
                }

                parameters = new EditorSimulateModeParameters
                {
                    EditorFileSystemParameters =
                        FileSystemParameters.CreateDefaultEditorFileSystemParameters(
                            simulateResult.PackageRootDirectory)
                };
#elif UNITY_WEBGL && ROTATION_WECHAT
                settings.ValidateForRemoteStartup();
                var remoteServices = new ConfiguredRemoteServices(
                    settings.RemotePrimaryUrl,
                    settings.RemoteFallbackUrl, settings.PackageName + ".version", settings.VersionPointerFileName);
                parameters = new WebPlayModeParameters
                {
                    WebServerFileSystemParameters =
                        CreateWechatFileSystemParameters(remoteServices),
                    WebGLForceSyncLoadAsset = false
                };
#elif UNITY_WEBGL
                settings.ValidateForRemoteStartup();
                var remoteServices = new ConfiguredRemoteServices(
                    settings.RemotePrimaryUrl,
                    settings.RemoteFallbackUrl, settings.PackageName + ".version", settings.VersionPointerFileName);
                parameters = new WebPlayModeParameters
                {
                    WebRemoteFileSystemParameters =
                        FileSystemParameters.CreateDefaultWebRemoteFileSystemParameters(
                            remoteServices,
                            null,
                            true),
                    WebGLForceSyncLoadAsset = false
                };
#else
                parameters = new OfflinePlayModeParameters
                {
                    BuildinFileSystemParameters =
                        FileSystemParameters.CreateDefaultBuildinFileSystemParameters()
                };
#endif

                startup.Configuration = configuration;
                InitializationOperation operation = target.InitializeAsync(parameters);
                await operation.Task;
                CheckAvailable(cancellationToken);
                if (operation.Status != EOperationStatus.Succeed)
                {
                    throw new YooAssetOperationException(
                        settings.PackageName,
                        "initialize",
                        settings.PackageName,
                        operation.Error);
                }
            }

            RequestPackageVersionOperation versionOperation = target.RequestPackageVersionAsync(
                true,
                settings.RequestTimeoutSeconds);
            await versionOperation.Task;
            CheckAvailable(cancellationToken);
            if (versionOperation.Status != EOperationStatus.Succeed)
            {
                throw new YooAssetOperationException(
                    settings.PackageName,
                    "request package version",
                    settings.PackageName,
                    versionOperation.Error);
            }

            UpdatePackageManifestOperation manifestOperation =
                target.UpdatePackageManifestAsync(versionOperation.PackageVersion);
            await manifestOperation.Task;
            CheckAvailable(cancellationToken);
            if (manifestOperation.Status != EOperationStatus.Succeed)
            {
                throw new YooAssetOperationException(
                    settings.PackageName,
                    "update package manifest",
                    settings.PackageName,
                    manifestOperation.Error);
            }
        }

        public IAssetPackageOperation LoadAsset(
            string address,
            Type assetType,
            bool waitForCompletion)
        {
            RequirePackage();
#if UNITY_WEBGL && !UNITY_EDITOR
            // Reject before creating a handle: WebGL cannot block its event loop to finish an asset request.
            if (waitForCompletion)
                throw new NotSupportedException("Synchronous YooAsset loading is unavailable on WebGL. Use IAssetService.LoadAsync.");
#endif
            packageState.PrepareLoad(package, address);
            AssetHandle handle = package.LoadAssetAsync(address, assetType);
#if !UNITY_WEBGL || UNITY_EDITOR
            if (waitForCompletion)
                handle.WaitForAsyncComplete();
#endif
            return new YooAssetPackageOperation(handle, package, packageState, address);
        }

        public IScenePackageOperation LoadScene(
            string address,
            LoadSceneMode mode,
            bool waitForCompletion)
        {
            RequirePackage();
            if (waitForCompletion)
                throw new NotSupportedException("YooAsset scene loading is asynchronous only.");
            packageState.PrepareLoad(package, address);
            SceneHandle handle = package.LoadSceneAsync(address, mode);
            return new YooScenePackageOperation(handle, package, packageState, address);
        }

        public void Dispose()
        {
            isDisposed = true;
            package = null;
        }

        private void CheckAvailable(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (isDisposed)
                throw new ObjectDisposedException(nameof(YooAssetPackageAdapter));
        }

        private sealed class PackageStartup
        {
            public readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
            public string Configuration;
            private Dictionary<string, AssetInfo> failedAssets;
            private bool cleanupPending;

            public void ReleaseHandle(ResourcePackage owner, HandleBase handle, string address)
            {
                // Capture status before Release invalidates the native handle. Cancellation
                // or a type mismatch alone must not evict successfully loaded resources.
                AssetInfo failedAsset = handle.IsValid && handle.Status == EOperationStatus.Failed
                    ? handle.GetAssetInfo() : null;
                handle.Release();
                if (failedAsset == null || failedAsset.IsInvalid)
                    return;

                if (failedAssets == null)
                    failedAssets = new Dictionary<string, AssetInfo>();
                failedAssets[address] = failedAsset;
                cleanupPending = true;
                TryCleanup(owner, failedAsset);
                // Keep the entry until the next load: a dependency may still be in flight,
                // or another failed caller may still hold a reference at this point.
            }

            public void PrepareLoad(ResourcePackage owner, string address)
            {
                if (failedAssets == null || failedAssets.Count == 0)
                    return;

                // YooAsset calls stay on Unity's thread. Revisit only failed resources,
                // including shared dependencies, before creating any new native handles.
                if (cleanupPending)
                {
                    cleanupPending = false;
                    foreach (KeyValuePair<string, AssetInfo> failed in failedAssets)
                    {
                        if (failed.Key != address && !TryCleanup(owner, failed.Value))
                            cleanupPending = true;
                    }
                }

                // An unrelated load must not consume this resource's retry marker while
                // its dependency is still running. Remove it only as its own retry begins;
                // a new failure will register it again when that handle is released.
                if (failedAssets.TryGetValue(address, out AssetInfo retryAsset))
                {
                    if (TryCleanup(owner, retryAsset))
                        failedAssets.Remove(address);
                    else
                        cleanupPending = true;
                }
            }

            private static bool TryCleanup(ResourcePackage owner, AssetInfo asset)
            {
                try
                {
                    // The SDK protects referenced/in-flight providers and bundle loaders.
                    // Do not force-unload bundles or change the package-wide cache policy.
                    owner.TryUnloadUnusedAsset(asset);
                    return true;
                }
                catch (Exception exception)
                {
                    // A cleanup error must not replace the original load/cancellation error.
                    UnityEngine.Debug.LogException(exception);
                    return false;
                }
            }
        }

        private void RequirePackage()
        {
            CheckAvailable(CancellationToken.None);
            if (package == null)
                throw new InvalidOperationException("YooAsset package adapter is not initialized.");
        }

#if UNITY_WEBGL && ROTATION_WECHAT
        private static FileSystemParameters CreateWechatFileSystemParameters(
            IRemoteServices remoteServices)
        {
            const string creatorTypeName =
                "MiniGameKit.Assets.YooAsset.Wechat.WechatFileSystemCreator, YooAsset.MiniGame";
            Type creatorType = Type.GetType(creatorTypeName, false);
            if (creatorType == null)
            {
                throw new InvalidOperationException(
                    "WeChat YooAsset file-system assembly is missing: YooAsset.MiniGame.");
            }

            System.Reflection.MethodInfo factory = creatorType.GetMethod(
                "CreateDefaultFileSystemParameters",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static,
                null,
                new[] { typeof(IRemoteServices) },
                null);
            if (factory == null)
                throw new MissingMethodException(creatorType.FullName, "CreateDefaultFileSystemParameters");

            try
            {
                return (FileSystemParameters)factory.Invoke(null, new object[] { remoteServices });
            }
            catch (System.Reflection.TargetInvocationException exception)
            {
                throw new InvalidOperationException(
                    "WeChat YooAsset file-system creation failed.",
                    exception.InnerException ?? exception);
            }
        }
#endif

        private sealed class ConfiguredRemoteServices : IRemoteServices
        {
            private readonly string primaryUrl;
            private readonly string fallbackUrl;
            private readonly string defaultPointer;
            private readonly string clientPointer;

            public ConfiguredRemoteServices(string primaryUrl, string fallbackUrl, string defaultPointer, string clientPointer)
            {
                this.primaryUrl = RequireBaseUrl(primaryUrl, nameof(primaryUrl));
                this.fallbackUrl = RequireBaseUrl(fallbackUrl, nameof(fallbackUrl));
                this.defaultPointer = defaultPointer;
                this.clientPointer = clientPointer;
            }

            public string GetRemoteMainURL(string fileName)
            {
                return Combine(primaryUrl, fileName == defaultPointer ? clientPointer : fileName);
            }

            public string GetRemoteFallbackURL(string fileName)
            {
                return Combine(fallbackUrl, fileName == defaultPointer ? clientPointer : fileName);
            }

            private static string RequireBaseUrl(string value, string parameterName)
            {
                if (string.IsNullOrWhiteSpace(value))
                    throw new ArgumentException("Remote base URL is required.", parameterName);
                return value.Trim().TrimEnd('/');
            }

            private static string Combine(string baseUrl, string fileName)
            {
                if (string.IsNullOrWhiteSpace(fileName))
                    throw new ArgumentException("Remote file name is required.", nameof(fileName));
                return baseUrl + "/" + fileName.TrimStart('/');
            }
        }

        private sealed class YooAssetPackageOperation : IAssetPackageOperation
        {
            private AssetHandle handle;
            private readonly ResourcePackage owner;
            private readonly PackageStartup state;
            private readonly string address;

            public YooAssetPackageOperation(AssetHandle handle, ResourcePackage owner, PackageStartup state, string address)
            {
                this.handle = handle ?? throw new ArgumentNullException(nameof(handle));
                this.owner = owner;
                this.state = state;
                this.address = address;
            }

            public Task Completion => handle.Task;
            public bool Succeeded => handle.Status == EOperationStatus.Succeed;
            public string Error => handle.LastError;
            public UnityEngine.Object Asset => handle.AssetObject;

            public void Dispose()
            {
                if (handle == null)
                    return;
                AssetHandle released = handle;
                handle = null;
                state.ReleaseHandle(owner, released, address);
            }
        }

        private sealed class YooScenePackageOperation : IScenePackageOperation
        {
            private SceneHandle handle;
            private readonly ResourcePackage owner;
            private readonly PackageStartup state;
            private readonly string address;

            public YooScenePackageOperation(SceneHandle handle, ResourcePackage owner, PackageStartup state, string address)
            {
                this.handle = handle ?? throw new ArgumentNullException(nameof(handle));
                this.owner = owner;
                this.state = state;
                this.address = address;
            }

            public Task Completion => handle.Task;
            public bool Succeeded => handle.Status == EOperationStatus.Succeed;
            public string Error => handle.LastError;
            public Scene Scene => handle.SceneObject;

            public void Dispose()
            {
                if (handle == null)
                    return;

                SceneHandle released = handle;
                handle = null;
                if (released.SceneObject.IsValid() && released.SceneObject.isLoaded)
                    released.UnloadAsync();
                else
                    state.ReleaseHandle(owner, released, address);
            }
        }
    }
}
