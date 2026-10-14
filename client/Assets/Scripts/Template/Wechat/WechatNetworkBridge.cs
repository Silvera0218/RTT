using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace MiniGameKit.Wechat
{
    public sealed class WechatNetworkBridge
    {
        private readonly Dictionary<int, WechatHttpResponse> httpResponses = new Dictionary<int, WechatHttpResponse>();
        private readonly Dictionary<int, WechatLoginResponse> loginResponses = new Dictionary<int, WechatLoginResponse>();

        private readonly HashSet<int> activeLoginRequests = new HashSet<int>();
        private readonly HashSet<int> activeHttpRequests = new HashSet<int>();

        public async Task<string> LoginAsync(int timeoutMs, CancellationToken cancellationToken = default)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            cancellationToken.ThrowIfCancellationRequested();
            int requestId = MiniGameKitWechatLogin();
            if (requestId <= 0)
            {
                throw new InvalidOperationException("wechat_login_unavailable");
            }

            activeLoginRequests.Add(requestId);
            try
            {
                DateTime deadline = DateTime.UtcNow.AddMilliseconds(Math.Max(1, timeoutMs));
                while (DateTime.UtcNow < deadline)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Poll();
                    if (loginResponses.TryGetValue(requestId, out WechatLoginResponse response))
                    {
                        loginResponses.Remove(requestId);
                        if (response.ok == 0 || string.IsNullOrEmpty(response.code))
                        {
                            throw new InvalidOperationException(string.IsNullOrEmpty(response.err) ? "wechat_login_failed" : response.err);
                        }

                        return response.code;
                    }

                    await Task.Yield();
                }

                throw new TimeoutException("wechat_login_timeout");
            }
            finally
            {
                activeLoginRequests.Remove(requestId);
                loginResponses.Remove(requestId);
            }
#else
            throw new PlatformNotSupportedException("Wechat login bridge is only available in WebGL mini game builds.");
#endif
        }

        public async Task<string> PostJsonAsync(string url, string json, int timeoutMs, CancellationToken cancellationToken = default)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            cancellationToken.ThrowIfCancellationRequested();
            int requestId = MiniGameKitWechatHttpPost(url ?? string.Empty, json ?? string.Empty);
            if (requestId <= 0)
            {
                throw new InvalidOperationException("wechat_http_unavailable");
            }

            activeHttpRequests.Add(requestId);
            try
            {
                DateTime deadline = DateTime.UtcNow.AddMilliseconds(Math.Max(1, timeoutMs));
                while (DateTime.UtcNow < deadline)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Poll();
                    if (httpResponses.TryGetValue(requestId, out WechatHttpResponse response))
                    {
                        httpResponses.Remove(requestId);
                        if (response.ok == 0)
                        {
                            throw new InvalidOperationException(string.IsNullOrEmpty(response.err) ? "wechat_http_failed" : response.err);
                        }

                        if (response.statusCode < 200 || response.statusCode >= 300)
                        {
                            throw new InvalidOperationException("http_" + response.statusCode);
                        }

                        return response.body ?? string.Empty;
                    }

                    await Task.Yield();
                }

                throw new TimeoutException("wechat_http_timeout");
            }
            finally
            {
                activeHttpRequests.Remove(requestId);
                httpResponses.Remove(requestId);
            }
#else
            throw new PlatformNotSupportedException("Wechat network bridge is only available in WebGL mini game builds.");
#endif
        }

        public void Poll()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            PollLoginResults();
            PollHttpResults();
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private void PollLoginResults()
        {
            while (true)
            {
                string json = MiniGameKitWechatLoginPollResult();
                if (string.IsNullOrEmpty(json))
                {
                    break;
                }

                try
                {
                    WechatLoginResponse response = JsonUtility.FromJson<WechatLoginResponse>(json);
                    if (response != null && activeLoginRequests.Contains(response.requestId)) loginResponses[response.requestId] = response;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[WechatNetworkBridge] wx.login result decode failed: " + ex.Message);
                }
            }
        }

        private void PollHttpResults()
        {
            while (true)
            {
                string json = MiniGameKitWechatHttpPollResult();
                if (string.IsNullOrEmpty(json))
                {
                    break;
                }

                try
                {
                    WechatHttpResponse response = JsonUtility.FromJson<WechatHttpResponse>(json);
                    if (response != null && activeHttpRequests.Contains(response.requestId)) httpResponses[response.requestId] = response;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[WechatNetworkBridge] http result decode failed: " + ex.Message);
                }
            }
        }

        [DllImport("__Internal")]
        private static extern int MiniGameKitWechatLogin();

        [DllImport("__Internal")]
        private static extern string MiniGameKitWechatLoginPollResult();

        [DllImport("__Internal")]
        private static extern int MiniGameKitWechatHttpPost(string url, string json);

        [DllImport("__Internal")]
        private static extern string MiniGameKitWechatHttpPollResult();
#endif

        [Serializable]
        private sealed class WechatLoginResponse
        {
            public int requestId;
            public int ok;
            public string code;
            public string err;
        }

        [Serializable]
        private sealed class WechatHttpResponse
        {
            public int requestId;
            public int ok;
            public int statusCode;
            public string body;
            public string err;
        }
    }
}
