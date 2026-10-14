using System;
using System.IO;

namespace MiniGameKit.Editor.Wechat
{
    internal static class WechatMiniGameBuildPathPolicy
    {
        public static string ResolveOutputDirectory(string projectRoot, string relativePath)
        {
            if (string.IsNullOrWhiteSpace(projectRoot))
                throw new ArgumentException("Project root is required.", nameof(projectRoot));
            if (string.IsNullOrWhiteSpace(relativePath))
                throw new ArgumentException("WeChat output directory is required.", nameof(relativePath));
            if (Path.IsPathRooted(relativePath))
                throw new ArgumentException(
                    "WeChat output directory must be project-relative.",
                    nameof(relativePath));

            string normalizedProjectRoot = Path.GetFullPath(projectRoot);
            string buildsRoot = Path.GetFullPath(Path.Combine(normalizedProjectRoot, "Builds"));
            string output = Path.GetFullPath(Path.Combine(normalizedProjectRoot, relativePath));
            string containedPrefix = buildsRoot.TrimEnd(Path.DirectorySeparatorChar) +
                                     Path.DirectorySeparatorChar;
            if (!output.StartsWith(containedPrefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "WeChat output must stay under the project Builds directory.");
            }

            return output;
        }
    }
}
