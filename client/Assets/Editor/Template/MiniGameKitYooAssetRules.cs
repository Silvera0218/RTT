using YooAsset.Editor;
namespace MiniGameKit.EditorTools
{
    /// <summary>Retains serialized legacy rule names; uses the current template address contract.</summary>
    public sealed class MiniGameKitYooAddressRule : IAddressRule
    {
        public string GetAssetAddress(AddressRuleData data) => new global::MiniGameKit.Template.Editor.TemplateAddressRule().GetAssetAddress(data);
    }
    public sealed class MiniGameKitYooPackRule : IPackRule
    {
        public PackRuleResult GetPackRuleResult(PackRuleData data) => ((IPackRule)new PackSeparately()).GetPackRuleResult(data);
    }
}
