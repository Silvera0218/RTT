using System;
using YooAssetEditor = global::YooAsset.Editor;

namespace MiniGameKit.Editor.YooAsset
{
    [YooAssetEditor.DisplayName("MiniGameKit: optimized font dependencies")]
    public sealed class MiniGameKitFontDependencyFilterRule : YooAssetEditor.IFilterRule
    {
        public string FindAssetType => YooAssetEditor.EAssetSearchType.All.ToString();

        public bool IsCollectAsset(YooAssetEditor.FilterRuleData data)
        {
            string normalized = data.AssetPath.Replace('\\', '/');
            if (normalized.EndsWith("/MiniGameKitUIFont SDF.asset", StringComparison.OrdinalIgnoreCase)
                || normalized.Contains("/MiniGameKitUIFont_", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return true;
        }
    }
}
