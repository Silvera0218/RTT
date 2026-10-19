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
        public RotationReviveAdAdapter(IRewardedAdService service, bool supportsRealAds)
        { this.service = service ?? throw new ArgumentNullException(nameof(service)); this.supportsRealAds = supportsRealAds; }

        public async Task<RewardedAdResult> ShowAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var result = supportsRealAds ? await service.ShowRewardedAdAsync(RewardedAdPlacement.Revive, token) : RewardedAdResult.Unavailable;
            if (result != RewardedAdResult.Unavailable) return result;
            await Task.Delay(2000, token);
            return RewardedAdResult.Completed;
        }
    }
}
