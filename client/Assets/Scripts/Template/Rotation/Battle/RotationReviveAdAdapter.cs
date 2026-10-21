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

        public async Task<RewardedAdResult> ShowAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            // A real WeChat ad must complete before gameplay grants a reward.
            if (supportsRealAds)
                return await service.ShowRewardedAdAsync(placement, token);

            // Preserve the existing preview simulation outside the WeChat host.
            await Task.Delay(2000, token);
            return RewardedAdResult.Completed;
        }
    }
}
