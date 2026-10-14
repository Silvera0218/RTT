using System;
using System.IO;
using Y = YooAsset.Editor;
namespace MiniGameKit.Template.Editor
{
    public sealed class TemplateConfigJsonFilterRule : Y.IFilterRule
    {
        public string FindAssetType => Y.EAssetSearchType.All.ToString();
        public bool IsCollectAsset(Y.FilterRuleData data) =>
            string.Equals(Path.GetDirectoryName(data.AssetPath)?.Replace('\\', '/'), "Assets/YooAssets/DefaultPackage/Config/Json", StringComparison.Ordinal)
            && string.Equals(Path.GetExtension(data.AssetPath), ".json", StringComparison.OrdinalIgnoreCase);
    }
}
