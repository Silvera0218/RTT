using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.SceneManagement;
using YooAsset;

namespace MiniGameKit.Assets.YooAsset
{
    internal sealed class YooAssetPackageAdapter : IAssetPackageAdapter
    {
        private ResourcePackage package;

        public async Task InitializeAsync(
            MiniGameKitSettings settings,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!YooAssets.Initialized)
                YooAssets.Initialize();

            package = YooAssets.TryGetPackage(settings.PackageName)
                ?? YooAssets.CreatePackage(settings.PackageName);
            YooAssets.SetDefaultPackage(package);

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

            InitializationOperation operation = package.InitializeAsync(parameters);
            await operation.Task;
            cancellationToken.ThrowIfCancellationRequested();
            if (operation.Status != EOperationStatus.Succeed)
            {
                throw new YooAssetOperationException(
                    settings.PackageName,
                    "initialize",
                    settings.PackageName,
                    operation.Error);
            }

            RequestPackageVersionOperation versionOperation = package.RequestPackageVersionAsync(
                true,
                settings.RequestTimeoutSeconds);
            await versionOperation.Task;
            cancellationToken.ThrowIfCancellationRequested();
            if (versionOperation.Status != EOperationStatus.Succeed)
            {
                throw new YooAssetOperationException(
                    settings.PackageName,
                    "request package version",
                    settings.PackageName,
                    versionOperation.Error);
            }

            UpdatePackageManifestOperation manifestOperation =
                package.UpdatePackageManifestAsync(versionOperation.PackageVersion);
            await manifestOperation.Task;
            cancellationToken.ThrowIfCancellationRequested();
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
            AssetHandle handle = package.LoadAssetAsync(address, assetType);
#if !UNITY_WEBGL || UNITY_EDITOR
            if (waitForCompletion)
                handle.WaitForAsyncComplete();
#endif
            return new YooAssetPackageOperation(handle);
        }

        public IScenePackageOperation LoadScene(
            string address,
            LoadSceneMode mode,
            bool waitForCompletion)
        {
            RequirePackage();
            if (waitForCompletion)
                throw new NotSupportedException("YooAsset scene loading is asynchronous only.");
            SceneHandle handle = package.LoadSceneAsync(address, mode);
            return new YooScenePackageOperation(handle);
        }

        public void Dispose()
        {
            package = null;
        }

        private void RequirePackage()
        {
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

            public YooAssetPackageOperation(AssetHandle handle)
            {
                this.handle = handle ?? throw new ArgumentNullException(nameof(handle));
            }

            public Task Completion => handle.Task;
            public bool Succeeded => handle.Status == EOperationStatus.Succeed;
            public string Error => handle.LastError;
            public UnityEngine.Object Asset => handle.AssetObject;

            public void Dispose()
            {
                handle?.Release();
                handle = null;
            }
        }

        private sealed class YooScenePackageOperation : IScenePackageOperation
        {
            private SceneHandle handle;

            public YooScenePackageOperation(SceneHandle handle)
            {
                this.handle = handle ?? throw new ArgumentNullException(nameof(handle));
            }

            public Task Completion => handle.Task;
            public bool Succeeded => handle.Status == EOperationStatus.Succeed;
            public string Error => handle.LastError;
            public Scene Scene => handle.SceneObject;

            public void Dispose()
            {
                if (handle == null)
                    return;

                if (handle.SceneObject.IsValid() && handle.SceneObject.isLoaded)
                    handle.UnloadAsync();
                else
                    handle.Release();
                handle = null;
            }
        }
    }
}
