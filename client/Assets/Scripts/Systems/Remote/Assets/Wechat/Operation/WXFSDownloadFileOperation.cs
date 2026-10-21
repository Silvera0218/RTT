#if UNITY_WEBGL && ROTATION_WECHAT
using System;
using UnityEngine;
using YooAsset;

namespace MiniGameKit.Assets.YooAsset.Wechat
{
    internal class WXFSDownloadFileOperation : FSDownloadFileOperation
    {
        private const float RequestTimeoutSeconds = 20f;
        private const float TotalTimeoutSeconds = 45f;

        protected enum ESteps
        {
            None,
            CreateRequest,
            CheckRequest,
            TryAgain,
            Done,
        }

        private readonly WechatFileSystem _fileSystem;
        private readonly DownloadFileOptions _options;
        private UnityWechatWebCacheRequestOperation _webCacheRequestOp;

        private int _requestCount = 0;
        private float _tryAgainTimer = 0;
        private int _failedTryAgain;
        private ESteps _steps = ESteps.None;
        private float _operationStartTime;

        internal WXFSDownloadFileOperation(WechatFileSystem fileSystem, PackageBundle bundle, DownloadFileOptions options) : base(bundle)
        {
            _fileSystem = fileSystem;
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
            // 创建下载器
            if (_steps == ESteps.CreateRequest)
            {
                float remainingSeconds = TotalTimeoutSeconds - ElapsedSeconds;
                if (remainingSeconds <= 0f)
                {
                    CompleteFailed("download deadline exceeded before a new request could start");
                    return;
                }

                string url = GetRequestURL();
                _webCacheRequestOp = new UnityWechatWebCacheRequestOperation(
                    url,
                    Mathf.Min(RequestTimeoutSeconds, remainingSeconds));
                _webCacheRequestOp.SetRequestHeader("wechatminigame-preload", "1");
                _webCacheRequestOp.StartOperation();
                AddChildOperation(_webCacheRequestOp);
                _steps = ESteps.CheckRequest;
            }

            // 检测下载结果
            if (_steps == ESteps.CheckRequest)
            {
                _webCacheRequestOp.UpdateOperation();
                Progress = _webCacheRequestOp.Progress;
                DownloadProgress = _webCacheRequestOp.DownloadProgress;
                DownloadedBytes = _webCacheRequestOp.DownloadedBytes;
                if (_webCacheRequestOp.IsDone == false)
                    return;

                if (_webCacheRequestOp.Status == EOperationStatus.Succeed)
                {
                    _steps = ESteps.Done;
                    Status = EOperationStatus.Succeed;

                    //TODO 解决微信小游戏插件问题
                    // Issue : https://github.com/wechat-miniprogram/minigame-unity-webgl-transform/issues/108#
                    DownloadProgress = 1f;
                    DownloadedBytes = Bundle.FileSize;
                    Progress = 1f;
                }
                else
                {
                    if (_failedTryAgain > 0 && ElapsedSeconds < TotalTimeoutSeconds)
                    {
                        _steps = ESteps.TryAgain;
                        YooLogger.Warning(
                            $"Failed download : {_webCacheRequestOp.URL} attempt={_requestCount}"
                            + $" elapsed={ElapsedSeconds:0.0}s. Try again !");
                    }
                    else
                    {
                        CompleteFailed(_webCacheRequestOp.Error);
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
        private string GetRequestURL()
        {
            _requestCount++;
            string mainURL = (_options.MainURL ?? string.Empty).Trim();
            string fallbackURL = (_options.FallbackURL ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(fallbackURL)
                || string.Equals(mainURL, fallbackURL, StringComparison.OrdinalIgnoreCase))
            {
                return mainURL;
            }

            // 只有独立备用地址才轮换。
            if (_requestCount % 2 == 0)
                return fallbackURL;
            return mainURL;
        }

        private float ElapsedSeconds => Time.realtimeSinceStartup - _operationStartTime;

        private void CompleteFailed(string reason)
        {
            _steps = ESteps.Done;
            Status = EOperationStatus.Failed;
            Error = "URL : " + GetLastRequestURL()
                + " download failed after " + _requestCount + " attempt(s)"
                + " and " + ElapsedSeconds.ToString("0.0") + " seconds"
                + " (deadline " + TotalTimeoutSeconds.ToString("0") + " seconds). "
                + (string.IsNullOrWhiteSpace(reason) ? "Unknown request error." : reason);
            YooLogger.Error(Error);
        }

        private string GetLastRequestURL()
        {
            return _webCacheRequestOp != null
                ? _webCacheRequestOp.URL
                : (_options.MainURL ?? string.Empty);
        }
    }
}
#endif
