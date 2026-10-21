#if UNITY_WEBGL && ROTATION_WECHAT
using System;
using UnityEngine;
using YooAsset;

namespace MiniGameKit.Assets.YooAsset.Wechat
{
    internal class LoadWechatAssetBundleOperation : LoadWebAssetBundleOperation
    {
        private const float RequestTimeoutSeconds = 15f;
        private const float TotalTimeoutSeconds = 45f;

        protected enum ESteps
        {
            None,
            CreateRequest,
            CheckRequest,
            TryAgain,
            Done,
        }

        private readonly PackageBundle _bundle;
        private readonly DownloadFileOptions _options;
        private UnityWechatAssetBundleRequestOperation _unityAssetBundleRequestOp;

        private int _requestCount = 0;
        private float _tryAgainTimer = 0;
        private int _failedTryAgain;
        private ESteps _steps = ESteps.None;
        private float _operationStartTime;


        internal LoadWechatAssetBundleOperation(PackageBundle bundle, DownloadFileOptions options)
        {
            _bundle = bundle;
            _options = options;
            _failedTryAgain = options.FailedTryAgain;
        }
        internal override void InternalStart()
        {
            _operationStartTime = Time.realtimeSinceStartup;
            _steps = ESteps.CreateRequest;
        }
        internal override void InternalUpdate()
        {
            if (_steps == ESteps.None || _steps == ESteps.Done)
                return;

            // 创建下载器
            if (_steps == ESteps.CreateRequest)
            {
                float remainingSeconds = TotalTimeoutSeconds - ElapsedSeconds;
                if (remainingSeconds <= 0f)
                {
                    CompleteFailed("AssetBundle load deadline exceeded before a new request could start.");
                    return;
                }

                string url = GetRequestURL();
                _unityAssetBundleRequestOp = new UnityWechatAssetBundleRequestOperation(
                    _bundle,
                    url,
                    Mathf.Min(RequestTimeoutSeconds, remainingSeconds));
                _unityAssetBundleRequestOp.StartOperation();
                AddChildOperation(_unityAssetBundleRequestOp);
                _steps = ESteps.CheckRequest;
            }

            // 检测下载结果
            if (_steps == ESteps.CheckRequest)
            {
                _unityAssetBundleRequestOp.UpdateOperation();
                Progress = _unityAssetBundleRequestOp.Progress;
                DownloadProgress = _unityAssetBundleRequestOp.DownloadProgress;
                DownloadedBytes = _unityAssetBundleRequestOp.DownloadedBytes;
                if (_unityAssetBundleRequestOp.IsDone == false)
                    return;

                if (_unityAssetBundleRequestOp.Status == EOperationStatus.Succeed)
                {
                    _steps = ESteps.Done;
                    Status = EOperationStatus.Succeed;
                    Result = _unityAssetBundleRequestOp.Result;
                }
                else
                {
                    if (_failedTryAgain > 0 && ElapsedSeconds < TotalTimeoutSeconds)
                    {
                        _steps = ESteps.TryAgain;
                        YooLogger.Warning(
                            $"Failed AssetBundle load : {_unityAssetBundleRequestOp.URL}"
                            + $" attempt={_requestCount} elapsed={ElapsedSeconds:0.0}s"
                            + $" timedOut={_unityAssetBundleRequestOp.TimedOut}. Try again !");
                    }
                    else
                    {
                        CompleteFailed(_unityAssetBundleRequestOp.Error);
                    }
                }
            }

            // 重新尝试下载
            if (_steps == ESteps.TryAgain)
            {
                _tryAgainTimer += Time.unscaledDeltaTime;
                if (_tryAgainTimer > 1f)
                {
                    _tryAgainTimer = 0f;
                    _failedTryAgain--;
                    Progress = 0f;
                    DownloadProgress = 0f;
                    DownloadedBytes = 0;
                    _steps = ESteps.CreateRequest;
                }
            }
        }

        /// <summary>
        /// 获取网络请求地址
        /// </summary>
        protected string GetRequestURL()
        {
            _requestCount++;
            string mainURL = (_options.MainURL ?? string.Empty).Trim();
            string fallbackURL = (_options.FallbackURL ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(fallbackURL)
                || string.Equals(mainURL, fallbackURL, StringComparison.OrdinalIgnoreCase))
            {
                return mainURL;
            }

            if (_requestCount % 2 == 0)
                return fallbackURL;
            return mainURL;
        }

        private float ElapsedSeconds => Time.realtimeSinceStartup - _operationStartTime;

        private void CompleteFailed(string reason)
        {
            _steps = ESteps.Done;
            Status = EOperationStatus.Failed;
            Error = "URL : " + (_unityAssetBundleRequestOp != null
                    ? _unityAssetBundleRequestOp.URL
                    : (_options.MainURL ?? string.Empty))
                + " AssetBundle load failed after " + _requestCount + " attempt(s)"
                + " and " + ElapsedSeconds.ToString("0.0") + " seconds"
                + " (deadline " + TotalTimeoutSeconds.ToString("0") + " seconds). "
                + (string.IsNullOrWhiteSpace(reason) ? "Unknown request error." : reason);
            YooLogger.Error(Error);
        }
    }
}
#endif
