using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace MiniGameKit.Editor.YooAsset.Publish
{
    /// <summary>Expected package layout and build output; all project-specific values are caller supplied.</summary>
    public sealed class YooAssetCandidateRequest
    {
        public string PackageName;
        public string PackageVersion;
        public string BaselineVersion;
        public string BuildTarget;
        public string AllowedOutputRoot;
        public string OutputDirectory;
        public BuildStageTiming[] Timings = Array.Empty<BuildStageTiming>();
    }

    /// <summary>Reads release candidate metadata without invoking a build or uploading any files.</summary>
    public static class YooAssetCandidateService
    {
        /// <summary>Validates the requested release layout and reads manifest and bundle metadata.</summary>
        public static YooAssetBuildCandidate Collect(YooAssetCandidateRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            string outputDirectory = Path.GetFullPath(request.OutputDirectory);
            RequireContainedPath(outputDirectory, request.AllowedOutputRoot, "YooAsset output");
            string expectedOutputDirectory = Path.GetFullPath(Path.Combine(
                request.AllowedOutputRoot,
                request.BuildTarget,
                request.PackageName,
                request.PackageVersion));
            if (!string.Equals(
                    outputDirectory.TrimEnd(Path.DirectorySeparatorChar),
                    expectedOutputDirectory.TrimEnd(Path.DirectorySeparatorChar),
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "YooAsset output directory does not match the release layout. expected=" +
                    expectedOutputDirectory + " actual=" + outputDirectory);
            }
            string manifestPath = Path.Combine(
                outputDirectory,
                request.PackageName + "_" + request.PackageVersion + ".json");
            if (!File.Exists(manifestPath))
                throw new FileNotFoundException("YooAsset manifest is missing after build.", manifestPath);

            string[] bundles = Directory.GetFiles(
                outputDirectory,
                "*.bundle",
                SearchOption.TopDirectoryOnly);
            if (bundles.Length == 0)
                throw new InvalidOperationException("YooAsset remote candidate contains no bundles.");

            return new YooAssetBuildCandidate
            {
                PackageVersion = request.PackageVersion,
                BaselineVersion = (request.BaselineVersion ?? string.Empty).Trim(),
                OutputDirectory = outputDirectory,
                ManifestPath = manifestPath,
                ManifestMd5 = ComputeMd5Hex(manifestPath),
                BundleCount = bundles.Length,
                BundleBytes = bundles.Sum(path => new FileInfo(path).Length),
                Timings = request.Timings
            };
        }

        /// <summary>Rejects a normalized path outside the caller's allowed directory.</summary>
        public static void RequireContainedPath(string path, string root, string label)
        {
            path = Path.GetFullPath(path);
            root = Path.GetFullPath(root);
            string normalizedRoot = root.TrimEnd(Path.DirectorySeparatorChar) +
                                    Path.DirectorySeparatorChar;
            if (!path.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(path, root, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(label + " escaped its allowed directory: " + path);
            }
        }

        private static string ComputeMd5Hex(string path)
        {
            using (MD5 md5 = MD5.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                return BitConverter.ToString(md5.ComputeHash(stream))
                    .Replace("-", string.Empty)
                    .ToLowerInvariant();
            }
        }

    }
}
