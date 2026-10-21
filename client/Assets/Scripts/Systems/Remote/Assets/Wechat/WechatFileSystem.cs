#if UNITY_WEBGL && ROTATION_WECHAT
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Scripting;
using YooAsset;
using WeChatWASM;

namespace MiniGameKit.Assets.YooAsset.Wechat
{
    /// <summary>
    /// Creates YooAsset file-system parameters backed by the WeChat mini-game cache.
    /// </summary>
    [Preserve]
    public static class WechatFileSystemCreator
    {
        private const string DefaultCacheDirectory = "__GAME_FILE_CACHE";

        /// <summary>
        /// Creates parameters rooted at <c>WX.env.USER_DATA_PATH/__GAME_FILE_CACHE</c>.
        /// </summary>
        /// <param name="remoteServices">Resolves primary and fallback remote object URLs.</param>
        /// <returns>Parameters accepted by YooAsset <see cref="WebPlayModeParameters"/>.</returns>
        public static FileSystemParameters CreateDefaultFileSystemParameters(
            IRemoteServices remoteServices)
        {
            string packageRoot = WX.env.USER_DATA_PATH + "/" + DefaultCacheDirectory;
            return CreateFileSystemParameters(packageRoot, remoteServices);
        }

        /// <summary>
        /// Creates parameters for an explicit writable WeChat cache root.
        /// </summary>
        /// <param name="packageRoot">Absolute cache root inside the WeChat user-data directory.</param>
        /// <param name="remoteServices">Resolves primary and fallback remote object URLs.</param>
        /// <returns>Configured YooAsset file-system parameters.</returns>
        public static FileSystemParameters CreateFileSystemParameters(
            string packageRoot,
            IRemoteServices remoteServices)
        {
            if (string.IsNullOrWhiteSpace(packageRoot))
                throw new ArgumentException("WeChat cache root is required.", nameof(packageRoot));
            if (remoteServices == null)
                throw new ArgumentNullException(nameof(remoteServices));

            string fileSystemClass =
                $"{typeof(WechatFileSystem).FullName},{typeof(WechatFileSystem).Assembly.GetName().Name}";
            var parameters = new FileSystemParameters(fileSystemClass, packageRoot);
            parameters.AddParameter(FileSystemParametersDefine.REMOTE_SERVICES, remoteServices);
            return parameters;
        }

        /// <summary>
        /// Creates parameters with optional YooAsset bundle decryption support.
        /// </summary>
        /// <param name="packageRoot">Absolute cache root inside the WeChat user-data directory.</param>
        /// <param name="remoteServices">Resolves primary and fallback remote object URLs.</param>
        /// <param name="decryptionServices">Decrypts encrypted YooAsset bundles.</param>
        /// <returns>Configured YooAsset file-system parameters.</returns>
        public static FileSystemParameters CreateFileSystemParameters(
            string packageRoot,
            IRemoteServices remoteServices,
            IWebDecryptionServices decryptionServices)
        {
            FileSystemParameters parameters =
                CreateFileSystemParameters(packageRoot, remoteServices);
            parameters.AddParameter(
                FileSystemParametersDefine.DECRYPTION_SERVICES,
                decryptionServices);
            return parameters;
        }
    }

    /// <summary>
    /// 微信小游戏文件系统
    /// 参考：https://wechat-miniprogram.github.io/minigame-unity-webgl-transform/Design/UsingAssetBundle.html
    /// </summary>
    internal class WechatFileSystem : IFileSystem
    {
        private class WebRemoteServices : IRemoteServices
        {
            private readonly string _webPackageRoot;
            protected readonly Dictionary<string, string> _mapping = new Dictionary<string, string>(10000);

            public WebRemoteServices(string buildinPackRoot)
            {
                _webPackageRoot = buildinPackRoot;
            }
            string IRemoteServices.GetRemoteMainURL(string fileName)
            {
                return GetFileLoadURL(fileName);
            }
            string IRemoteServices.GetRemoteFallbackURL(string fileName)
            {
                return GetFileLoadURL(fileName);
            }

            private string GetFileLoadURL(string fileName)
            {
                if (_mapping.TryGetValue(fileName, out string url) == false)
                {
                    string filePath = PathUtility.Combine(_webPackageRoot, fileName);
                    url = DownloadSystemHelper.ConvertToWWWPath(filePath);
                    _mapping.Add(fileName, url);
                }
                return url;
            }
        }

        private readonly Dictionary<string, string> _cacheFilePathMapping = new Dictionary<string, string>(10000);
        private WXFileSystemManager _fileSystemMgr;
        private string _wxCacheRoot = string.Empty;

        /// <summary>
        /// 包裹名称
        /// </summary>
        public string PackageName { private set; get; }

        /// <summary>
        /// 文件根目录
        /// </summary>
        public string FileRoot
        {
            get
            {
                return _wxCacheRoot;
            }
        }

        /// <summary>
        /// 文件数量
        /// </summary>
        public int FileCount
        {
            get
            {
                return 0;
            }
        }

        #region 自定义参数
        /// <summary>
        /// 自定义参数：远程服务接口
        /// </summary>
        public IRemoteServices RemoteServices { private set; get; } = null;

        /// <summary>
        ///  自定义参数：解密方法类
        /// </summary>
        public IWebDecryptionServices DecryptionServices { private set; get; }

        /// <summary>
        /// 自定义参数：资源清单服务类
        /// </summary>
        public IManifestRestoreServices ManifestServices { private set; get; }
        #endregion


        public WechatFileSystem()
        {
        }
        public virtual FSInitializeFileSystemOperation InitializeFileSystemAsync()
        {
            var operation = new WXFSInitializeOperation(this);
            return operation;
        }
        public virtual FSLoadPackageManifestOperation LoadPackageManifestAsync(string packageVersion, int timeout)
        {
            var operation = new WXFSLoadPackageManifestOperation(this, packageVersion, timeout);
            return operation;
        }
        public virtual FSRequestPackageVersionOperation RequestPackageVersionAsync(bool appendTimeTicks, int timeout)
        {
            var operation = new WXFSRequestPackageVersionOperation(this, appendTimeTicks, timeout);
            return operation;
        }
        public virtual FSClearCacheFilesOperation ClearCacheFilesAsync(PackageManifest manifest, ClearCacheFilesOptions options)
        {
            if (options.ClearMode == EFileClearMode.ClearAllBundleFiles.ToString())
            {
                var operation = new WXFSClearAllBundleFilesOperation(this);
                return operation;
            }
            else if (options.ClearMode == EFileClearMode.ClearUnusedBundleFiles.ToString())
            {
                var operation = new WXFSClearUnusedBundleFilesAsync(this, manifest);
                return operation;
            }
            else
            {
                string error = $"Invalid clear mode : {options.ClearMode}";
                var operation = new FSClearCacheFilesCompleteOperation(error);
                return operation;
            }
        }
        public virtual FSDownloadFileOperation DownloadFileAsync(PackageBundle bundle, DownloadFileOptions options)
        {
            string mainURL = RemoteServices.GetRemoteMainURL(bundle.FileName);
            string fallbackURL = RemoteServices.GetRemoteFallbackURL(bundle.FileName);
            options.SetURL(mainURL, fallbackURL);
            var operation = new WXFSDownloadFileOperation(this, bundle, options);
            return operation;
        }
        public virtual FSLoadBundleOperation LoadBundleFile(PackageBundle bundle)
        {
            if (bundle.BundleType == (int)EBuildBundleType.AssetBundle)
            {
                var operation = new WXFSLoadBundleOperation(this, bundle);
                return operation;
            }
            else
            {
                string error = $"{nameof(WechatFileSystem)} not support load bundle type : {bundle.BundleType}";
                var operation = new FSLoadBundleCompleteOperation(error);
                return operation;
            }
        }

        public virtual void SetParameter(string name, object value)
        {
            if (name == FileSystemParametersDefine.REMOTE_SERVICES)
            {
                RemoteServices = (IRemoteServices)value;
            }
            else if (name == FileSystemParametersDefine.DECRYPTION_SERVICES)
            {
                DecryptionServices = (IWebDecryptionServices)value;
            }
            else if (name == FileSystemParametersDefine.MANIFEST_SERVICES)
            {
                ManifestServices = (IManifestRestoreServices)value;
            }
            else
            {
                YooLogger.Warning($"Invalid parameter : {name}");
            }
        }
        public virtual void OnCreate(string packageName, string packageRoot)
        {
            PackageName = packageName;
            _wxCacheRoot = packageRoot;

            if (string.IsNullOrEmpty(_wxCacheRoot))
            {
                throw new System.Exception("请配置小游戏缓存根目录！");
            }

            // 注意：CDN服务未启用的情况下，使用WEB服务器
            if (RemoteServices == null)
            {
                string webRoot = PathUtility.Combine(Application.streamingAssetsPath, YooAssetSettingsData.Setting.DefaultYooFolderName, packageName);
                RemoteServices = new WebRemoteServices(webRoot);
            }

            // 检查URL双斜杠
            // 注意：双斜杠会导致微信插件加载文件失败，但网络请求又不返回失败！
            {
                var mainURL = RemoteServices.GetRemoteMainURL("test.bundle");
                var fallbackURL = RemoteServices.GetRemoteFallbackURL("test.bundle");
                if (PathUtility.HasDoubleSlashes(mainURL) || PathUtility.HasDoubleSlashes(fallbackURL))
                    throw new Exception($"{nameof(RemoteServices)} returned URL contains double slashes. !");
            }

            _fileSystemMgr = WX.GetFileSystemManager();
        }
        public virtual void OnDestroy()
        {
        }

        public virtual bool Belong(PackageBundle bundle)
        {
            return true;
        }
        public virtual bool Exists(PackageBundle bundle)
        {
            string filePath = GetCacheFileLoadPath(bundle);
            return CheckCacheFileExist(filePath);
        }
        public virtual bool NeedDownload(PackageBundle bundle)
        {
            if (Belong(bundle) == false)
                return false;

            return Exists(bundle) == false;
        }
        public virtual bool NeedUnpack(PackageBundle bundle)
        {
            return false;
        }
        public virtual bool NeedImport(PackageBundle bundle)
        {
            return false;
        }

        public virtual string GetBundleFilePath(PackageBundle bundle)
        {
            return GetCacheFileLoadPath(bundle);
        }
        public virtual byte[] ReadBundleFileData(PackageBundle bundle)
        {
            string filePath = GetCacheFileLoadPath(bundle);
            if (CheckCacheFileExist(filePath))
                return _fileSystemMgr.ReadFileSync(filePath);
            else
                return Array.Empty<byte>();
        }
        public virtual string ReadBundleFileText(PackageBundle bundle)
        {
            string filePath = GetCacheFileLoadPath(bundle);
            if (CheckCacheFileExist(filePath))
                return _fileSystemMgr.ReadFileSync(filePath, "utf8");
            else
                return string.Empty;
        }

        #region 内部方法
        public WXFileSystemManager GetFileSystemMgr()
        {
            return _fileSystemMgr;
        }
        public bool CheckCacheFileExist(string filePath)
        {
            string result = WX.GetCachePath(filePath);
            if (string.IsNullOrEmpty(result))
                return false;
            else
                return true;
        }
        public string GetCacheFileLoadPath(PackageBundle bundle)
        {
            if (_cacheFilePathMapping.TryGetValue(bundle.BundleGUID, out string filePath) == false)
            {
                filePath = PathUtility.Combine(_wxCacheRoot, bundle.FileName);
                _cacheFilePathMapping.Add(bundle.BundleGUID, filePath);
            }
            return filePath;
        }
        #endregion
    }
}
#endif
