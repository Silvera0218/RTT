using MiniGameKit.Editor.Wechat;
using MiniGameKit.Editor.YooAsset.Publish;
using UnityEditor;

namespace MiniGameKit.Template.Editor
{
    public sealed class TemplateReleaseCenterWindow : YooAssetReleaseCenterWindow
    {
        private readonly IYooAssetReleaseProjectAdapter adapter = new TemplateReleaseProjectAdapter();
        protected override IYooAssetReleaseProjectAdapter ProjectAdapter => adapter;

        [MenuItem("MiniGameKit/Template/Release Center")]
        public static void Open() => GetWindow<TemplateReleaseCenterWindow>("MiniGameKit Release");
    }

}
