using System;

namespace MiniGameKit.Editor.Wechat
{
    public sealed class WechatMiniGameBuildRequest
    {
        public string OutputDirectory = "Builds/WechatMiniGame";
        public string ExpectedRemoteVersion = string.Empty;
        public bool BuildWebGL = true;
    }

    public sealed class WechatMiniGameBuildResult
    {
        public string OutputDirectory;
        public string RemoteVersion;
        public DateTime CompletedUtc;
    }

    public sealed class WechatMiniGameBuildContext
    {
        internal WechatMiniGameBuildContext(
            WechatMiniGameBuildRequest request,
            string absoluteOutputDirectory,
            string remoteVersion,
            string remoteManifestJson)
        {
            Request = request;
            AbsoluteOutputDirectory = absoluteOutputDirectory;
            RemoteVersion = remoteVersion;
            RemoteManifestJson = remoteManifestJson;
        }

        public WechatMiniGameBuildRequest Request { get; }
        public string AbsoluteOutputDirectory { get; }
        public string RemoteVersion { get; }
        public string RemoteManifestJson { get; }
    }

    public interface IWechatMiniGameBuildExtension
    {
        int Order { get; }
        void Validate(WechatMiniGameBuildContext context);
        void BeforeBuild(WechatMiniGameBuildContext context);
        void AfterBuild(
            WechatMiniGameBuildContext context,
            WechatMiniGameBuildResult result);
    }
}
