using System;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Ads;

namespace Rotation.Battle
{
    public sealed class RotationReviveAdAdapter
    {
        private readonly IRewardedAdService service;
        private readonly bool supportsRealAds;
        private readonly RewardedAdPlacement placement;
        public RotationReviveAdAdapter(IRewardedAdService service, bool supportsRealAds, RewardedAdPlacement placement = RewardedAdPlacement.Revive)
        { this.service = service ?? throw new ArgumentNullException(nameof(service)); this.supportsRealAds = supportsRealAds; this.placement = placement; }

        public void Preload()
        {
            if (!supportsRealAds || RotationPlatform.IsWechatDirectPlay()) return;
            // Best effort only: a platform/load failure must not interrupt page entry.
            try { service.PreloadRewardedAd(placement); }
            catch (Exception error) { UnityEngine.Debug.LogWarning("[Rotation.Ad.Preload] " + placement + ": " + error.Message); }
        }

        public async Task<RewardedAdResult> ShowAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            // A real WeChat ad must complete before gameplay grants a reward.
            if (supportsRealAds)
            {
                if (RotationPlatform.IsWechatDirectPlay()) return RewardedAdResult.Unavailable;
                return await service.ShowRewardedAdAsync(placement, token);
            }

            // Preserve the two-second preview while gameplay is paused. Unity owns the
            // clock and continuations; WebGL must not depend on managed thread timers.
            double deadline = UnityEngine.Time.realtimeSinceStartupAsDouble + 2;
            while (UnityEngine.Time.realtimeSinceStartupAsDouble < deadline)
            {
                token.ThrowIfCancellationRequested();
                await Task.Yield();
            }
            token.ThrowIfCancellationRequested();
            return RewardedAdResult.Completed;
        }
    }
}
