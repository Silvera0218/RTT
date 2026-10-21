#if UNITY_WEBGL && ROTATION_WECHAT
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using YooAsset;

namespace MiniGameKit.Assets.YooAsset.Wechat
{
    internal sealed class UnityWechatWebCacheRequestOperation : UnityWebRequestOperation
    {
        private enum ESteps
        {
            None,
            CreateRequest,
            Download,
            Done,
        }

        private readonly Dictionary<string, string> headers = new Dictionary<string, string>();
        private readonly float timeoutSeconds;
        private UnityWebRequestAsyncOperation requestOperation;
        private float requestStartTime;
        private ESteps steps;

        internal UnityWechatWebCacheRequestOperation(string url, float timeoutSeconds)
            : base(url)
        {
            this.timeoutSeconds = Mathf.Max(0.1f, timeoutSeconds);
        }

        public bool TimedOut { get; private set; }

        public void SetRequestHeader(string name, string value)
        {
            headers[name] = value;
        }

        internal override void InternalStart()
        {
            steps = ESteps.CreateRequest;
        }

        internal override void InternalUpdate()
        {
            if (steps == ESteps.None || steps == ESteps.Done)
            {
                return;
            }

            if (steps == ESteps.CreateRequest)
            {
                CreateWebRequest();
                steps = ESteps.Download;
            }

            if (steps != ESteps.Download)
            {
                return;
            }

            DownloadProgress = _webRequest.downloadProgress;
            DownloadedBytes = (long)_webRequest.downloadedBytes;
            Progress = requestOperation.progress;
            if (!requestOperation.isDone)
            {
                if (Time.realtimeSinceStartup - requestStartTime >= timeoutSeconds)
                {
                    TimedOut = true;
                    _webRequest.Abort();
                    steps = ESteps.Done;
                    Status = EOperationStatus.Failed;
                    Error = "URL : " + _requestURL
                        + " cache request timed out after " + timeoutSeconds.ToString("0.0")
                        + " seconds.";
                    DisposeRequest();
                }

                return;
            }

            steps = ESteps.Done;
            Status = CheckRequestResult()
                ? EOperationStatus.Succeed
                : EOperationStatus.Failed;
            DisposeRequest();
        }

        private void CreateWebRequest()
        {
            _webRequest = DownloadSystemHelper.NewUnityWebRequestGet(_requestURL);
            _webRequest.disposeDownloadHandlerOnDispose = true;
            foreach (KeyValuePair<string, string> header in headers)
            {
                _webRequest.SetRequestHeader(header.Key, header.Value);
            }

            requestStartTime = Time.realtimeSinceStartup;
            requestOperation = _webRequest.SendWebRequest();
        }
    }
}
#endif
