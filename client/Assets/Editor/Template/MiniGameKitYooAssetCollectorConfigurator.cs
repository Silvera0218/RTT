using UnityEditor;
namespace MiniGameKit.EditorTools
{
    /// <summary>Compatibility entrypoint for the template's explicit collector preset.</summary>
    public static class MiniGameKitYooAssetCollectorConfigurator
    {
        [MenuItem("MiniGameKit/YooAsset/Configure DefaultPackage Collectors")]
        public static void EnsureDefaultPackage() => global::MiniGameKit.Template.Editor.TemplateYooAssetBuild.ConfigureCollectors();
    }
}
