using System;
using System.IO;

namespace MiniGameKit.Editor.Wechat
{
    internal static class WechatMiniGameBuildPathPolicy
    {
        public static void ValidateGeneratedEntryPoint(string outputDirectory, DateTime exportStartedUtc)
        {
            string entryPath = Path.Combine(outputDirectory, "minigame", "game.js");
            var entry = new FileInfo(entryPath);
            if (!entry.Exists || entry.Length == 0)
                throw new InvalidOperationException(
                    "WeChat export reported success but the generated entry point is missing or empty: " + entryPath);

            // The SDK rewrites this file even for conversion-only exports. Allow for
            // filesystem timestamp rounding; never use post-processing timestamps here.
            if (entry.LastWriteTimeUtc < exportStartedUtc.AddSeconds(-2))
                throw new InvalidOperationException(
                    "WeChat export did not regenerate game.js in the requested directory. " +
                    "Existing output must not be treated as a successful build: " + entryPath);
        }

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
