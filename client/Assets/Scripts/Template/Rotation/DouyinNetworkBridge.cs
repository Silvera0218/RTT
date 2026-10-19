using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace MiniGameKit.Douyin
{
    public sealed class DouyinNetworkBridge
    {
        private readonly Dictionary<int, DouyinHttpResponse> httpResponses = new Dictionary<int, DouyinHttpResponse>();
        private readonly Dictionary<int, DouyinLoginResponse> loginResponses = new Dictionary<int, DouyinLoginResponse>();

        private readonly HashSet<int> activeLoginRequests = new HashSet<int>();
        private readonly HashSet<int> activeHttpRequests = new HashSet<int>();

        public async Task<string> LoginAsync(int timeoutMs, CancellationToken cancellationToken = default)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            cancellationToken.ThrowIfCancellationRequested();
            int requestId = MiniGameKitDouyinLogin();
            if (requestId <= 0)
            {
                throw new InvalidOperationException("douyin_login_unavailable");
            }

            activeLoginRequests.Add(requestId);
            try
            {
                DateTime deadline = DateTime.UtcNow.AddMilliseconds(Math.Max(1, timeoutMs));
                while (DateTime.UtcNow < deadline)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Poll();
                    if (loginResponses.TryGetValue(requestId, out DouyinLoginResponse response))
                    {
                        loginResponses.Remove(requestId);
                        if (response.ok == 0 || string.IsNullOrEmpty(response.code))
                        {
                            throw new InvalidOperationException(string.IsNullOrEmpty(response.err) ? "douyin_login_failed" : response.err);
                        }

                        return response.code;
                    }

                    await Task.Yield();
                }

                throw new TimeoutException("douyin_login_timeout");
            }
            finally
            {
                activeLoginRequests.Remove(requestId);
                loginResponses.Remove(requestId);
            }
#else
            throw new PlatformNotSupportedException("Douyin login bridge is only available in WebGL mini game builds.");
#endif
        }

        public async Task<string> PostJsonAsync(string url, string json, int timeoutMs, CancellationToken cancellationToken = default)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            cancellationToken.ThrowIfCancellationRequested();
            int requestId = MiniGameKitDouyinHttpPost(url ?? string.Empty, json ?? string.Empty);
            if (requestId <= 0)
            {
                throw new InvalidOperationException("douyin_http_unavailable");
            }

            activeHttpRequests.Add(requestId);
            try
            {
                DateTime deadline = DateTime.UtcNow.AddMilliseconds(Math.Max(1, timeoutMs));
                while (DateTime.UtcNow < deadline)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Poll();
                    if (httpResponses.TryGetValue(requestId, out DouyinHttpResponse response))
                    {
                        httpResponses.Remove(requestId);
                        if (response.ok == 0)
                        {
                            throw new InvalidOperationException(string.IsNullOrEmpty(response.err) ? "douyin_http_failed" : response.err);
                        }

                        if (response.statusCode < 200 || response.statusCode >= 300)
                        {
                            throw new InvalidOperationException("http_" + response.statusCode);
                        }

                        return response.body ?? string.Empty;
                    }

                    await Task.Yield();
                }

                throw new TimeoutException("douyin_http_timeout");
            }
            finally
            {
                activeHttpRequests.Remove(requestId);
                httpResponses.Remove(requestId);
            }
#else
            throw new PlatformNotSupportedException("Douyin network bridge is only available in WebGL mini game builds.");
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
                string json = MiniGameKitDouyinLoginPollResult();
                if (string.IsNullOrEmpty(json))
                {
                    break;
                }

                try
                {
                    DouyinLoginResponse response = JsonUtility.FromJson<DouyinLoginResponse>(json);
                    if (response != null && activeLoginRequests.Contains(response.requestId)) loginResponses[response.requestId] = response;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[DouyinNetworkBridge] wx.login result decode failed: " + ex.Message);
                }
            }
        }

        private void PollHttpResults()
        {
            while (true)
            {
                string json = MiniGameKitDouyinHttpPollResult();
                if (string.IsNullOrEmpty(json))
                {
                    break;
                }

                try
                {
                    DouyinHttpResponse response = JsonUtility.FromJson<DouyinHttpResponse>(json);
                    if (response != null && activeHttpRequests.Contains(response.requestId)) httpResponses[response.requestId] = response;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[DouyinNetworkBridge] http result decode failed: " + ex.Message);
                }
            }
        }

        [DllImport("__Internal")]
        private static extern int MiniGameKitDouyinLogin();

        [DllImport("__Internal")]
        private static extern string MiniGameKitDouyinLoginPollResult();

        [DllImport("__Internal")]
        private static extern int MiniGameKitDouyinHttpPost(string url, string json);

        [DllImport("__Internal")]
        private static extern string MiniGameKitDouyinHttpPollResult();
#endif

        [Serializable]
        private sealed class DouyinLoginResponse
        {
            public int requestId;
            public int ok;
            public string code;
            public string err;
        }

        [Serializable]
        private sealed class DouyinHttpResponse
        {
            public int requestId;
            public int ok;
            public int statusCode;
            public string body;
            public string err;
        }
    }
}
