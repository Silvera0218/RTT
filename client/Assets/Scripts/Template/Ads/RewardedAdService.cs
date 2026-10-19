using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace MiniGameKit.Ads
{
    public enum RewardedAdResult
    {
        Completed,
        Skipped,
        Failed,
        Unavailable
    }

    public interface IRewardedAdService
    {
        bool IsRewardedAdAvailable(RewardedAdPlacement placement);
        void PreloadRewardedAd(RewardedAdPlacement placement);
        Task<RewardedAdResult> ShowRewardedAdAsync(RewardedAdPlacement placement, CancellationToken cancellationToken = default);
    }

    public static class RewardedAdServiceFactory
    {
        public static IRewardedAdService Create(RewardedAdSettings settings, bool allowImmediateTestCompletion = true)
        {
            return new RewardedAdService(settings, allowImmediateTestCompletion);
        }
    }

    internal sealed class RewardedAdService : IRewardedAdService
    {
        private const int RewardedAdTimeoutMs = 120000;
        private readonly RewardedAdSettings settings;
        private readonly bool allowImmediateTestCompletion;
        private readonly Dictionary<int, WechatRewardedAdResponse> responses = new Dictionary<int, WechatRewardedAdResponse>();
        private bool requestInFlight;
        private int activeRequestId;

        public RewardedAdService(RewardedAdSettings settings, bool allowImmediateTestCompletion)
        {
            this.settings = settings;
            this.allowImmediateTestCompletion = allowImmediateTestCompletion;
        }

        public bool IsRewardedAdAvailable(RewardedAdPlacement placement)
        {
            if (requestInFlight)
            {
                return false;
            }

            if (CanUseWechatRewardedAd())
            {
                return !string.IsNullOrWhiteSpace(GetAdUnitId(placement));
            }

            return UseTestModeOutsideWechat();
        }

        public void PreloadRewardedAd(RewardedAdPlacement placement)
        {
            string adUnitId = GetAdUnitId(placement);
            if (string.IsNullOrWhiteSpace(adUnitId))
            {
                return;
            }

            if (CanUseWechatRewardedAd())
            {
                PreloadWechatRewardedAd(placement, adUnitId);
                return;
            }

        }

        public async Task<RewardedAdResult> ShowRewardedAdAsync(RewardedAdPlacement placement, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (requestInFlight)
            {
                Debug.LogWarning("[RewardedAd] Another rewarded ad request is already in flight.");
                return RewardedAdResult.Failed;
            }

            requestInFlight = true;
            try
            {
                if (CanUseWechatRewardedAd())
                {
                    string adUnitId = GetAdUnitId(placement);
                    if (string.IsNullOrWhiteSpace(adUnitId))
                    {
                        Debug.LogWarning("[RewardedAd] Missing adUnitId for placement " + placement + ".");
                        return RewardedAdResult.Unavailable;
                    }

                    return await ShowWechatRewardedAdAsync(placement, adUnitId, cancellationToken);
                }

                if (UseTestModeOutsideWechat())
                {
                    await Task.Yield();
                    cancellationToken.ThrowIfCancellationRequested();
                    return RewardedAdResult.Completed;
                }

                Debug.LogWarning("[RewardedAd] Rewarded ad unavailable for placement " + placement + ".");
                return RewardedAdResult.Unavailable;
            }
            finally
            {
                requestInFlight = false;
            }
        }

        private async Task<RewardedAdResult> ShowWechatRewardedAdAsync(RewardedAdPlacement placement, string adUnitId, CancellationToken cancellationToken)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            int requestId = MiniGameKitRewardedAdShow(placement.ToString(), adUnitId);
            if (requestId <= 0)
            {
                Debug.LogWarning("[RewardedAd] WeChat rewarded ad show request failed for placement " + placement + ".");
                return RewardedAdResult.Failed;
            }

            activeRequestId = requestId;
            try
            {
                DateTime deadline = DateTime.UtcNow.AddMilliseconds(RewardedAdTimeoutMs);
                while (DateTime.UtcNow < deadline)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    PollWechatResults();
                    if (responses.TryGetValue(requestId, out WechatRewardedAdResponse response))
                    {
                        responses.Remove(requestId);
                        RewardedAdResult result = ParseResult(response.status);
                        if (result != RewardedAdResult.Completed)
                        {
                            Debug.LogWarning("[RewardedAd] WeChat rewarded ad result " + result
                                + " placement=" + placement
                                + " err=" + (response.err ?? string.Empty));
                        }

                        return result;
                    }

                    await Task.Yield();
                }

                Debug.LogWarning("[RewardedAd] WeChat rewarded ad timed out for placement " + placement + ".");
                return RewardedAdResult.Failed;
            }
            finally
            {
                MiniGameKitRewardedAdCancel(requestId);
                responses.Remove(requestId);
                activeRequestId = 0;
            }
#else
            await Task.Yield();
            return RewardedAdResult.Unavailable;
#endif
        }

        private string GetAdUnitId(RewardedAdPlacement placement)
        {
            return settings != null ? settings.GetAdUnitId(placement) : string.Empty;
        }

        private bool UseTestModeOutsideWechat()
        {
            return allowImmediateTestCompletion && (settings == null || settings.UseTestModeOutsideWechat);
        }

        private static RewardedAdResult ParseResult(string status)
        {
            if (string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase))
            {
                return RewardedAdResult.Completed;
            }

            if (string.Equals(status, "Skipped", StringComparison.OrdinalIgnoreCase))
            {
                return RewardedAdResult.Skipped;
            }

            if (string.Equals(status, "Unavailable", StringComparison.OrdinalIgnoreCase))
            {
                return RewardedAdResult.Unavailable;
            }

            return RewardedAdResult.Failed;
        }

        private void PreloadWechatRewardedAd(RewardedAdPlacement placement, string adUnitId)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            MiniGameKitRewardedAdPreload(placement.ToString(), adUnitId);
#else
            _ = placement;
            _ = adUnitId;
#endif
        }

        private static bool CanUseWechatRewardedAd()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return MiniGameKitRewardedAdCanUseWechat() != 0;
#else
            return false;
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private void PollWechatResults()
        {
            while (true)
            {
                string json = MiniGameKitRewardedAdPollResult();
                if (string.IsNullOrEmpty(json))
                {
                    break;
                }

                try
                {
                    WechatRewardedAdResponse response = JsonUtility.FromJson<WechatRewardedAdResponse>(json);
                    if (response != null && response.requestId == activeRequestId) responses[response.requestId] = response;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[RewardedAd] WeChat rewarded ad result decode failed: " + ex.Message);
                }
            }
        }

        [DllImport("__Internal")]
        private static extern int MiniGameKitRewardedAdCanUseWechat();

        [DllImport("__Internal")]
        private static extern void MiniGameKitRewardedAdPreload(string placement, string adUnitId);

        [DllImport("__Internal")]
        private static extern int MiniGameKitRewardedAdShow(string placement, string adUnitId);

        [DllImport("__Internal")]
        private static extern void MiniGameKitRewardedAdCancel(int requestId);

        [DllImport("__Internal")]
        private static extern string MiniGameKitRewardedAdPollResult();
#endif

        [Serializable]
        private sealed class WechatRewardedAdResponse
        {
            public int requestId;
            public string status;
            public string err;
        }
    }
}
