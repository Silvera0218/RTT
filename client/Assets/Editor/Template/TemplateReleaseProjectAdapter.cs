using MiniGameKit.Editor.Wechat;
using MiniGameKit.Editor.YooAsset.Publish;
namespace MiniGameKit.Template.Editor
{
    public sealed class TemplateReleaseProjectAdapter : IYooAssetReleaseProjectAdapter
    {
        public string DisplayName => "MiniGameKit Template Release";
        public YooAssetBuildCandidate BuildCandidate(YooAssetRemoteBuildRequest request) => TemplateYooAssetBuild.BuildCandidate(request);
        public string BuildWechatPackage(string promotedVersion)
        {
            TemplateYooAssetBuild.ValidateAddresses();
            return WechatMiniGameBuildService.Build(new WechatMiniGameBuildRequest
            {
                OutputDirectory = "Builds/WechatMiniGame", ExpectedRemoteVersion = promotedVersion
            }).OutputDirectory;
        }
    }
}
