using System;
using UnityEngine;

namespace MiniGameKit.Ads
{
    /// <summary>
    /// 激励视频广告位。模板给了几个通用位，按自己的游戏改名/增删即可
    /// （改动后记得同步更新 Resources/Config/RewardedAdSettings.asset 里的 adUnitId）。
    /// </summary>
    public enum RewardedAdPlacement
    {
        Revive,        // 复活
        DoubleReward,  // 翻倍领奖
        ExtraChance,   // 额外机会/免费抽奖
        Generic        // 通用/兜底
    }

    [CreateAssetMenu(menuName = "MiniGameKit/Rewarded Ad Settings", fileName = "RewardedAdSettings")]
    public sealed class RewardedAdSettings : ScriptableObject
    {
        [SerializeField] private bool useTestModeOutsideWechat = true;
        [SerializeField] private RewardedAdSlot[] rewardedAds =
        {
            new RewardedAdSlot(RewardedAdPlacement.Revive, string.Empty),
            new RewardedAdSlot(RewardedAdPlacement.DoubleReward, string.Empty),
            new RewardedAdSlot(RewardedAdPlacement.ExtraChance, string.Empty),
            new RewardedAdSlot(RewardedAdPlacement.Generic, string.Empty),
        };

        public bool UseTestModeOutsideWechat => useTestModeOutsideWechat;

        public string GetAdUnitId(RewardedAdPlacement placement)
        {
            if (rewardedAds == null)
            {
                return string.Empty;
            }

            for (int i = 0; i < rewardedAds.Length; i++)
            {
                if (rewardedAds[i].Placement == placement)
                {
                    return rewardedAds[i].AdUnitId ?? string.Empty;
                }
            }

            return string.Empty;
        }
    }

    [Serializable]
    public struct RewardedAdSlot
    {
        [SerializeField] private RewardedAdPlacement placement;
        [SerializeField] private string adUnitId;

        public RewardedAdSlot(RewardedAdPlacement placement, string adUnitId)
        {
            this.placement = placement;
            this.adUnitId = adUnitId;
        }

        public RewardedAdPlacement Placement => placement;
        public string AdUnitId => adUnitId;
    }
}
