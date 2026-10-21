#if UNITY_WEBGL && ROTATION_WECHAT
using UnityEngine.Networking;
using UnityEngine;
using WeChatWASM;
using YooAsset;

namespace MiniGameKit.Assets.YooAsset.Wechat
{
    internal class UnityWechatAssetBundleRequestOperation : UnityWebRequestOperation
    {
        private const float DefaultRequestTimeoutSeconds = 15f;

        protected enum ESteps
        {
            None,
            CreateRequest,
            Download,
            Done,
        }

        private readonly PackageBundle _packageBundle;
        private readonly float _requestTimeoutSeconds;
        private UnityWebRequestAsyncOperation _requestOperation;
        private float _requestStartTime;
        private ESteps _steps = ESteps.None;

        /// <summary>
        /// 请求结果
        /// </summary>
        public AssetBundle Result { private set; get; }
        public bool TimedOut { private set; get; }

        internal UnityWechatAssetBundleRequestOperation(
            PackageBundle bundle,
            string url,
            float requestTimeoutSeconds = DefaultRequestTimeoutSeconds) : base(url)
        {
            _packageBundle = bundle;
            _requestTimeoutSeconds = Mathf.Max(0.1f, requestTimeoutSeconds);
        }
        internal override void InternalStart()
        {
            _steps = ESteps.CreateRequest;
        }
        internal override void InternalUpdate()
        {
            if (_steps == ESteps.None || _steps == ESteps.Done)
                return;

            if (_steps == ESteps.CreateRequest)
            {
                CreateWebRequest();
                _steps = ESteps.Download;
            }

            if (_steps == ESteps.Download)
            {
                DownloadProgress = _webRequest.downloadProgress;
                DownloadedBytes = (long)_webRequest.downloadedBytes;
                Progress = _requestOperation.progress;
                if (_requestOperation.isDone == false)
                {
                    if (Time.realtimeSinceStartup - _requestStartTime >= _requestTimeoutSeconds)
                    {
                        _webRequest.Abort();
                        _steps = ESteps.Done;
                        Status = EOperationStatus.Failed;
                        TimedOut = true;
                        Error = $"URL : {_requestURL} AssetBundle request timed out after {_requestTimeoutSeconds:0.0} seconds.";
                        DisposeRequest();
                    }
                    return;
                }

                if (CheckRequestResult())
                {
                    var downloadHanlder = (DownloadHandlerWXAssetBundle)_webRequest.downloadHandler;
                    AssetBundle assetBundle = downloadHanlder.assetBundle;
                    if (assetBundle == null)
                    {
                        _steps = ESteps.Done;
                        Status = EOperationStatus.Failed;
                        Error = $"URL : {_requestURL} Download handler asset bundle object is null !";
                    }
                    else
                    {
                        _steps = ESteps.Done;
                        Result = assetBundle;
                        Status = EOperationStatus.Succeed;

                        //TODO 解决微信小游戏插件问题
                        // Issue : https://github.com/wechat-miniprogram/minigame-unity-webgl-transform/issues/108#
                        DownloadProgress = 1f;
                        DownloadedBytes = _packageBundle.FileSize;
                        Progress = 1f;
                    }
                }
                else
                {
                    _steps = ESteps.Done;
                    Status = EOperationStatus.Failed;
                }

                // 注意：最终释放请求器
                DisposeRequest();
            }
        }

        private void CreateWebRequest()
        {
            _webRequest = WXAssetBundle.GetAssetBundle(_requestURL);
            _webRequest.disposeDownloadHandlerOnDispose = true;
            _requestStartTime = Time.realtimeSinceStartup;
            _requestOperation = _webRequest.SendWebRequest();
        }
    }
}
#endif
