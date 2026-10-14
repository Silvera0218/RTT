using System;
using System.Collections.Generic;
using System.Linq;

namespace MiniGameKit.Editor.Wechat
{
    internal static class WechatMiniGameBuildExtensionRunner
    {
        public static void Validate(
            IEnumerable<IWechatMiniGameBuildExtension> extensions,
            WechatMiniGameBuildContext context)
        {
            Run(extensions, extension => extension.Validate(context), "Validate");
        }

        public static void BeforeBuild(
            IEnumerable<IWechatMiniGameBuildExtension> extensions,
            WechatMiniGameBuildContext context)
        {
            Run(extensions, extension => extension.BeforeBuild(context), "BeforeBuild");
        }

        public static void AfterBuild(
            IEnumerable<IWechatMiniGameBuildExtension> extensions,
            WechatMiniGameBuildContext context,
            WechatMiniGameBuildResult result)
        {
            Run(extensions, extension => extension.AfterBuild(context, result), "AfterBuild");
        }

        private static void Run(
            IEnumerable<IWechatMiniGameBuildExtension> extensions,
            Action<IWechatMiniGameBuildExtension> invoke,
            string stage)
        {
            foreach (IWechatMiniGameBuildExtension extension in
                     (extensions ?? Enumerable.Empty<IWechatMiniGameBuildExtension>())
                     .Where(item => item != null)
                     .OrderBy(item => item.Order)
                     .ThenBy(item => item.GetType().FullName, StringComparer.Ordinal))
            {
                try
                {
                    invoke(extension);
                }
                catch (Exception exception)
                {
                    throw new InvalidOperationException(
                        "WeChat build extension failed during " + stage + ": " +
                        extension.GetType().FullName,
                        exception);
                }
            }
        }
    }
}
