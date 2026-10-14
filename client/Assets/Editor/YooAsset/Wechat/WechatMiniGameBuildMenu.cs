using System;
using UnityEditor;
using UnityEngine;

namespace MiniGameKit.Editor.Wechat
{
    public static class WechatMiniGameBuildMenu
    {
        [MenuItem("MiniGameKit/Wechat/Build Mini Game Package")]
        public static void BuildFromMenu()
        {
            WechatMiniGameBuildResult result = WechatMiniGameBuildService.Build(
                new WechatMiniGameBuildRequest());
            Debug.Log(
                "WeChat mini-game package built. version=" + result.RemoteVersion +
                " output=" + result.OutputDirectory);
        }

        public static void BuildFromCommandLine()
        {
            var request = new WechatMiniGameBuildRequest
            {
                OutputDirectory = ReadArgument("-wechatOutput") ?? "Builds/WechatMiniGame",
                ExpectedRemoteVersion = ReadArgument("-remoteVersion") ?? string.Empty
            };
            BuildFromRequest(request);
        }

        public static WechatMiniGameBuildResult BuildFromRequest(
            WechatMiniGameBuildRequest request)
        {
            WechatMiniGameBuildResult result = WechatMiniGameBuildService.Build(request);
            Debug.Log(
                "WeChat mini-game command completed. version=" + result.RemoteVersion +
                " output=" + result.OutputDirectory);
            return result;
        }

        private static string ReadArgument(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.Ordinal))
                    return args[i + 1];
            }
            return null;
        }
    }
}
