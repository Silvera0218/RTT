using System;
using System.IO;
using YooAssetEditor = global::YooAsset.Editor;

namespace MiniGameKit.Editor.YooAsset
{
    [YooAssetEditor.DisplayName("MiniGameKit: non-TTF font dependencies")]
    public sealed class MiniGameKitFontDependencyFilterRule : YooAssetEditor.IFilterRule
    {
        public string FindAssetType => YooAssetEditor.EAssetSearchType.All.ToString();

        public bool IsCollectAsset(YooAssetEditor.FilterRuleData data)
        {
            return !string.Equals(Path.GetExtension(data.AssetPath), ".ttf", StringComparison.OrdinalIgnoreCase);
        }
    }
}
