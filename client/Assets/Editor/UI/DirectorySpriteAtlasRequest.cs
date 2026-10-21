#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MiniGameKit.Editor.UI
{
    /// <summary>
    /// Explicit, non-persistent input for one directory atlas. Paths are project-relative Assets paths;
    /// the caller owns project-specific filtering, confirmation and rollback.
    /// </summary>
    public sealed class DirectorySpriteAtlasRequest
    {
        public string SourceDirectory { get; }
        public string AtlasPath { get; }
        public bool EnableRotation { get; }
        public bool EnableTightPacking { get; }
        public int Padding { get; }
        public bool Readable { get; }
        public bool GenerateMipMaps { get; }
        public bool SRgb { get; }
        public FilterMode FilterMode { get; }
        public string PlatformName { get; }
        public bool PlatformOverridden { get; }
        public int MaxTextureSize { get; }
        public bool IncludeInBuild { get; }
        public TextureImporterFormat? Format { get; }
        public TextureImporterCompression? Compression { get; }
        public Func<string, bool> IncludeTexture { get; }

        public DirectorySpriteAtlasRequest(
            string sourceDirectory, string atlasPath,
            bool enableRotation, bool enableTightPacking, int padding,
            bool readable, bool generateMipMaps, bool sRgb, FilterMode filterMode,
            string platformName, bool platformOverridden, int maxTextureSize,
            bool includeInBuild, Func<string, bool> includeTexture,
            TextureImporterFormat? format = null, TextureImporterCompression? compression = null)
        {
            SourceDirectory = ValidateAssetPath(sourceDirectory, nameof(sourceDirectory));
            AtlasPath = ValidateAssetPath(atlasPath, nameof(atlasPath));
            if (!AtlasPath.EndsWith(".spriteatlas", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Atlas output must end with .spriteatlas: " + atlasPath, nameof(atlasPath));
            if (padding < 0)
                throw new ArgumentOutOfRangeException(nameof(padding));
            if (maxTextureSize <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxTextureSize));
            if (string.IsNullOrWhiteSpace(platformName))
                throw new ArgumentException("A texture platform name is required.", nameof(platformName));

            EnableRotation = enableRotation;
            EnableTightPacking = enableTightPacking;
            Padding = padding;
            Readable = readable;
            GenerateMipMaps = generateMipMaps;
            SRgb = sRgb;
            FilterMode = filterMode;
            PlatformName = platformName;
            PlatformOverridden = platformOverridden;
            MaxTextureSize = maxTextureSize;
            IncludeInBuild = includeInBuild;
            Format = format;
            Compression = compression;
            IncludeTexture = includeTexture ?? throw new ArgumentNullException(nameof(includeTexture));
        }

        private static string ValidateAssetPath(string value, string parameterName)
        {
            string normalized = (value ?? string.Empty).Replace('\\', '/').TrimEnd('/');
            if (!normalized.StartsWith("Assets/", StringComparison.Ordinal)
                || normalized.Split('/').Any(part => string.IsNullOrEmpty(part) || part == "." || part == "..")
                || normalized.IndexOf(':') >= 0)
            {
                throw new ArgumentException("An Assets-relative path without traversal is required: " + value, parameterName);
            }

            return normalized;
        }
    }
}
#endif
