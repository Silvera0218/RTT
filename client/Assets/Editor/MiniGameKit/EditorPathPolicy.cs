using System;
using System.IO;

namespace MiniGameKit.Editor
{
    /// <summary>
    /// Resolves operation targets and rejects roots or paths outside the allowed directory.
    /// </summary>
    public static class EditorPathPolicy
    {
        /// <summary>
        /// Resolves a child target and rejects traversal, file-system roots, and existing reparse points.
        /// </summary>
        public static string ResolveWithinRoot(string allowedRoot, string candidate)
        {
            if (string.IsNullOrWhiteSpace(allowedRoot))
                throw new ArgumentException("An allowed root is required.", nameof(allowedRoot));
            if (string.IsNullOrWhiteSpace(candidate))
                throw new ArgumentException("A candidate path is required.", nameof(candidate));

            string root = Path.GetFullPath(allowedRoot)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            RejectFileSystemRoot(root, nameof(allowedRoot));
            string resolved = Path.GetFullPath(
                Path.IsPathRooted(candidate) ? candidate : Path.Combine(root, candidate));
            string prefix = root + Path.DirectorySeparatorChar;
            StringComparison comparison = Environment.OSVersion.Platform == PlatformID.Win32NT
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;

            if (!resolved.StartsWith(prefix, comparison))
                throw new ArgumentException("The target must be a child of the allowed root.", nameof(candidate));
            RejectReparsePoints(root, resolved);
            return resolved;
        }

        private static void RejectFileSystemRoot(string path, string parameterName)
        {
            string pathRoot = Path.GetPathRoot(path)
                ?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.IsNullOrEmpty(path) || string.Equals(path, pathRoot, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("A file-system or share root cannot be an allowed root.", parameterName);
        }

        private static void RejectReparsePoints(string root, string resolved)
        {
            RejectExistingReparsePoint(root);
            string relative = resolved.Substring(root.Length)
                .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string current = root;
            string[] segments = relative.Split(
                new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                StringSplitOptions.RemoveEmptyEntries);
            for (int index = 0; index < segments.Length; index++)
            {
                current = Path.Combine(current, segments[index]);
                RejectExistingReparsePoint(current);
            }
        }

        private static void RejectExistingReparsePoint(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path))
                return;
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new ArgumentException("Reparse points are not valid transaction targets.", nameof(path));
        }
    }
}
