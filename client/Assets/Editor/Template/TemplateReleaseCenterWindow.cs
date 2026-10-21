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
        public static void Open() => GetWindow<TemplateReleaseCenterWindow>("OBS 发布中心");

        [MenuItem("MiniGameKit/Rotation/OBS Publish Center")]
        private static void OpenRotation() => Open();
    }

}
