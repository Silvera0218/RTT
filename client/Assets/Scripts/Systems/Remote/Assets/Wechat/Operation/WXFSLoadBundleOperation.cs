#if UNITY_WEBGL && ROTATION_WECHAT
using YooAsset;

namespace MiniGameKit.Assets.YooAsset.Wechat
{
    internal sealed class WXFSLoadBundleOperation : FSLoadBundleOperation
    {
        private const int BundleLoadFailedTryAgain = 3;
        private const float SlowBundleLoadSeconds = 0.1f;

        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private static void LogDevelopment(object message)
        {
            UnityEngine.Debug.LogFormat("{0}", message);
        }

        private enum ESteps
        {
            None,
            LoadAssetBundle,
            Done,
        }

        private readonly WechatFileSystem _fileSystem;
        private readonly PackageBundle _bundle;
        private LoadWebAssetBundleOperation _loadWebAssetBundleOp;
        private ESteps _steps = ESteps.None;
        private float _loadStartTime;

        internal WXFSLoadBundleOperation(WechatFileSystem fileSystem, PackageBundle bundle)
        {
            _fileSystem = fileSystem;
            _bundle = bundle;
        }
        internal override void InternalStart()
        {
            _loadStartTime = UnityEngine.Time.realtimeSinceStartup;
            _steps = ESteps.LoadAssetBundle;
        }
        internal override void InternalUpdate()
        {
            if (_steps == ESteps.None || _steps == ESteps.Done)
                return;

            if (AbortDownloadFile)
            {
                if (_loadWebAssetBundleOp != null && !_loadWebAssetBundleOp.IsDone)
                    _loadWebAssetBundleOp.AbortOperation();
                _steps = ESteps.Done;
                Status = EOperationStatus.Failed;
                Error = "WeChat bundle load was cancelled before completion.";
                return;
            }

            if (_steps == ESteps.LoadAssetBundle)
            {
                if (_loadWebAssetBundleOp == null)
                {
                    string mainURL = _fileSystem.RemoteServices.GetRemoteMainURL(_bundle.FileName);
                    string fallbackURL = _fileSystem.RemoteServices.GetRemoteFallbackURL(_bundle.FileName);
                    DownloadFileOptions options = new DownloadFileOptions(BundleLoadFailedTryAgain);
                    options.SetURL(mainURL, fallbackURL);

                    if (_bundle.Encrypted)
                    {
                        _loadWebAssetBundleOp = new LoadWebEncryptAssetBundleOperation(_bundle, options, _fileSystem.DecryptionServices);
                        _loadWebAssetBundleOp.StartOperation();
                        AddChildOperation(_loadWebAssetBundleOp);
                    }
                    else
                    {
                        _loadWebAssetBundleOp = new LoadWechatAssetBundleOperation(_bundle, options);
                        _loadWebAssetBundleOp.StartOperation();
                        AddChildOperation(_loadWebAssetBundleOp);
                    }
                }

                _loadWebAssetBundleOp.UpdateOperation();
                Progress = _loadWebAssetBundleOp.Progress;
                DownloadProgress = _loadWebAssetBundleOp.DownloadProgress;
                DownloadedBytes = _loadWebAssetBundleOp.DownloadedBytes;
                if (_loadWebAssetBundleOp.IsDone == false)
                    return;

                float elapsedSeconds = UnityEngine.Time.realtimeSinceStartup - _loadStartTime;
                if (elapsedSeconds >= SlowBundleLoadSeconds)
                {
                    LogDevelopment(
                        "[小游戏流程慢Bundle] Bundle加载较慢 名称=" + _bundle.BundleName
                        + " 文件=" + _bundle.FileName
                        + " 耗时=" + (long)(elapsedSeconds * 1000f)
                        + "毫秒 状态="
                        + (_loadWebAssetBundleOp.Status == EOperationStatus.Succeed ? "成功" : "失败"));
                }

                if (_loadWebAssetBundleOp.Status == EOperationStatus.Succeed)
                {
                    var assetBundle = _loadWebAssetBundleOp.Result;
                    _steps = ESteps.Done;
                    Result = new WXAssetBundleResult(_fileSystem, _bundle, assetBundle);
                    Status = EOperationStatus.Succeed;
                }
                else
                {
                    _steps = ESteps.Done;
                    Status = EOperationStatus.Failed;
                    Error = _loadWebAssetBundleOp.Error;
                }
            }
        }
        internal override void InternalWaitForAsyncComplete()
        {
            if (_steps != ESteps.Done)
            {
                _steps = ESteps.Done;
                Status = EOperationStatus.Failed;
                Error = "WebGL platform not support sync load method !";
                UnityEngine.Debug.LogError(Error);
            }
        }
    }
}
#endif
