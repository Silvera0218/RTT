using System;

namespace MiniGameKit.Editor.UI
{
    internal static class UiEditorPathPolicy
    {
        internal const string UiImageRoot = "Assets/YooAssets/DefaultPackage/UI";
        internal const string UiPrefabRoot = "Assets/YooAssets/DefaultPackage/UIPrefab";
        internal const string DuplicateFolderName = "_DuplicateImages";
        private const string ManifestFileName = "ui-image-deduplication-manifest.json";

        internal static bool IsAllowedUiImagePath(string assetPath)
        {
            string normalized = NormalizeAssetPath(assetPath).TrimEnd('/');
            return !HasTraversalSegment(normalized)
                   && IsWithinRoot(normalized, UiImageRoot)
                   && !IsQuarantinePath(normalized);
        }

        internal static bool IsWithinUiImageRoot(string assetPath)
        {
            string normalized = NormalizeAssetPath(assetPath).TrimEnd('/');
            return !HasTraversalSegment(normalized) && IsWithinRoot(normalized, UiImageRoot);
        }

        internal static bool IsQuarantinePath(string assetPath)
        {
            string normalized = NormalizeAssetPath(assetPath).Trim('/');
            if (string.IsNullOrEmpty(normalized))
            {
                return false;
            }

            string[] segments = normalized.Split('/');
            for (int i = 0; i < segments.Length; i++)
            {
                if (string.Equals(segments[i], DuplicateFolderName, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        internal static bool TryBuildDuplicateRoot(string selectedFolder, out string duplicateRoot)
        {
            string normalized = NormalizeAssetPath(selectedFolder).TrimEnd('/');
            if (!IsAllowedUiImagePath(normalized))
            {
                duplicateRoot = null;
                return false;
            }

            duplicateRoot = normalized + "/" + DuplicateFolderName;
            return true;
        }

        internal static string BuildManifestPath(string duplicateRoot)
        {
            return NormalizeAssetPath(duplicateRoot).TrimEnd('/') + "/" + ManifestFileName;
        }

        internal static string NormalizeAssetPath(string path)
        {
            return (path ?? string.Empty).Replace('\\', '/').Trim();
        }

        private static bool IsWithinRoot(string normalizedPath, string root)
        {
            return string.Equals(normalizedPath, root, StringComparison.Ordinal)
                   || normalizedPath.StartsWith(root + "/", StringComparison.Ordinal);
        }

        private static bool HasTraversalSegment(string normalizedPath)
        {
            string[] segments = normalizedPath.Split('/');
            for (int i = 0; i < segments.Length; i++)
            {
                if (string.Equals(segments[i], ".", StringComparison.Ordinal)
                    || string.Equals(segments[i], "..", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
