using MiniGameKit.Editor.Wechat;
using MiniGameKit.Editor.YooAsset.Publish;
using UnityEditor;
using UnityEditor.Build;

namespace MiniGameKit.Template.Editor
{
    public sealed class TemplateReleaseProjectAdapter : IYooAssetReleaseProjectAdapter
    {
        public string DisplayName => "Rotation Release";
        public string ClientVersion => TemplateYooAssetBuild.Settings.ClientVersion;
        public YooAssetBuildCandidate BuildCandidate(YooAssetRemoteBuildRequest request)
        {
            if (RotationBuildPolicy.Selected != RotationBuildPlatform.Wechat || EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
                throw new BuildFailedException("Select the WeChat profile and switch Unity to WebGL before using Rotation OBS Publish Center.");
            RotationWechatBuild.ValidateConfiguration();
            return TemplateYooAssetBuild.BuildCandidate(request);
        }
        public string BuildWechatPackage(string promotedVersion)
        {
            return WechatMiniGameBuildService.Build(new WechatMiniGameBuildRequest
            {
                OutputDirectory = RotationWechatBuild.OutputDirectory,
                ExpectedRemoteVersion = promotedVersion
            }).OutputDirectory;
        }
    }
}
