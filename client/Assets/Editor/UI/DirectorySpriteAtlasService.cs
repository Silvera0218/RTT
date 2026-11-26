#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;

namespace MiniGameKit.Editor.UI
{
    /// <summary>
    /// Builds explicit sprite packables without project roots or collection policies.
    /// Call from an editor operation that owns user confirmation and snapshots of every output path.
    /// </summary>
    public static class DirectorySpriteAtlasService
    {
        /// <summary>Rebuilds and saves the supplied atlas assets, then validates settings and sprite ownership.</summary>
        public static void Rebuild(IReadOnlyList<DirectorySpriteAtlasRequest> requests)
        {
            ValidateRequests(requests);
            foreach (DirectorySpriteAtlasRequest request in requests)
                RebuildAtlas(request);
            ValidateGeneratedAtlases(requests);
        }

        /// <summary>Checks expected packables, unique ownership and all explicitly managed settings.</summary>
        public static void ValidateGeneratedAtlases(IReadOnlyList<DirectorySpriteAtlasRequest> requests)
        {
            ValidateRequests(requests);
            var ownership = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (DirectorySpriteAtlasRequest request in requests)
            {
                string atlasPath = request.AtlasPath;
                SpriteAtlas atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(atlasPath);
                if (atlas == null)
                    throw new InvalidOperationException("Generated UI sprite atlas is missing: " + atlasPath);

                List<Sprite> expected = LoadSourceSprites(request);
                UnityEngine.Object[] packables = atlas.GetPackables();
                if (packables.Length != expected.Count)
                {
                    throw new InvalidOperationException(
                        $"UI atlas '{atlasPath}' packs {packables.Length} sprites, expected {expected.Count}.");
                }

                var packedIds = new HashSet<string>(
                    packables.Select(GlobalObjectId.GetGlobalObjectIdSlow).Select(id => id.ToString()),
                    StringComparer.Ordinal);
                foreach (Sprite sprite in expected)
                {
                    string id = GlobalObjectId.GetGlobalObjectIdSlow(sprite).ToString();
                    if (!packedIds.Contains(id))
                    {
                        throw new InvalidOperationException(
                            $"UI atlas '{atlasPath}' is missing sprite '{AssetDatabase.GetAssetPath(sprite)}::{sprite.name}'.");
                    }

                    if (ownership.TryGetValue(id, out string owner))
                    {
                        throw new InvalidOperationException(
                            $"UI sprite belongs to multiple atlases: {owner} and {atlasPath}.");
                    }

                    ownership.Add(id, atlasPath);
                }

                ValidateSettings(atlas, request);
            }
        }

        private static void RebuildAtlas(DirectorySpriteAtlasRequest request)
        {
            List<Sprite> sprites = LoadSourceSprites(request);
            if (sprites.Count == 0)
                throw new InvalidOperationException("UI source directory has no sprites: " + request.SourceDirectory);

            string atlasPath = request.AtlasPath;
            EnsureFolder(Path.GetDirectoryName(atlasPath).Replace('\\', '/'));
            SpriteAtlas atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(atlasPath);
            if (atlas == null)
            {
                atlas = new SpriteAtlas();
                AssetDatabase.CreateAsset(atlas, atlasPath);
            }

            UnityEngine.Object[] existing = atlas.GetPackables();
            UnityEngine.Object[] expected = sprites.Cast<UnityEngine.Object>().ToArray();
            bool packablesChanged = !existing.SequenceEqual(expected);
            bool settingsChanged = !HasExpectedSettings(atlas, request);
            if (!packablesChanged && !settingsChanged)
                return;
            if (packablesChanged)
            {
                if (existing.Length > 0)
                    atlas.Remove(existing);
                atlas.Add(expected);
            }
            if (settingsChanged)
                ApplySettings(atlas, request);
            EditorUtility.SetDirty(atlas);
            AssetDatabase.SaveAssetIfDirty(atlas);
        }

        private static void ApplySettings(SpriteAtlas atlas, DirectorySpriteAtlasRequest request)
        {
            var packing = atlas.GetPackingSettings();
            packing.enableRotation = request.EnableRotation;
            packing.enableTightPacking = request.EnableTightPacking;
            packing.padding = request.Padding;
            atlas.SetPackingSettings(packing);

            var texture = atlas.GetTextureSettings();
            texture.readable = request.Readable;
            texture.generateMipMaps = request.GenerateMipMaps;
            texture.sRGB = request.SRgb;
            texture.filterMode = request.FilterMode;
            atlas.SetTextureSettings(texture);

            TextureImporterPlatformSettings platform =
                atlas.GetPlatformSettings(request.PlatformName);
            platform.name = request.PlatformName;
            platform.overridden = request.PlatformOverridden;
            platform.maxTextureSize = request.MaxTextureSize;
            if (request.Format.HasValue) platform.format = request.Format.Value;
            if (request.Compression.HasValue)
            {
                platform.textureCompression = request.Compression.Value;
                platform.compressionQuality = 50;
                platform.crunchedCompression = false;
            }
            atlas.SetPlatformSettings(platform);
            SpriteAtlasExtensions.SetIncludeInBuild(atlas, request.IncludeInBuild);
        }

        private static List<Sprite> LoadSourceSprites(DirectorySpriteAtlasRequest request)
        {
            var sprites = new List<Sprite>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { request.SourceDirectory }))
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid).Replace('\\', '/');
                if (!request.IncludeTexture(assetPath))
                {
                    continue;
                }

                foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(assetPath))
                {
                    if (!(asset is Sprite sprite))
                        continue;

                    string id = GlobalObjectId.GetGlobalObjectIdSlow(sprite).ToString();
                    if (seen.Add(id))
                        sprites.Add(sprite);
                }
            }

            return sprites
                .OrderBy(AssetDatabase.GetAssetPath, StringComparer.Ordinal)
                .ThenBy(sprite => sprite.name, StringComparer.Ordinal)
                .ToList();
        }

        private static void ValidateSettings(SpriteAtlas atlas, DirectorySpriteAtlasRequest request)
        {
            if (!HasExpectedSettings(atlas, request))
                throw new InvalidOperationException("UI atlas settings are invalid: " + request.AtlasPath);
        }

        private static bool HasExpectedSettings(SpriteAtlas atlas, DirectorySpriteAtlasRequest request)
        {
            var packing = atlas.GetPackingSettings();
            var texture = atlas.GetTextureSettings();
            TextureImporterPlatformSettings platform = atlas.GetPlatformSettings(request.PlatformName);
            return !(packing.enableRotation != request.EnableRotation
                || packing.enableTightPacking != request.EnableTightPacking || packing.padding != request.Padding
                || texture.generateMipMaps != request.GenerateMipMaps || texture.readable != request.Readable
                || texture.sRGB != request.SRgb || texture.filterMode != request.FilterMode
                || platform.overridden != request.PlatformOverridden || platform.maxTextureSize != request.MaxTextureSize
                || request.Format.HasValue && platform.format != request.Format.Value
                || request.Compression.HasValue && (platform.textureCompression != request.Compression.Value
                    || platform.compressionQuality != 50 || platform.crunchedCompression)
                || SpriteAtlasExtensions.IsIncludeInBuild(atlas) != request.IncludeInBuild);
        }

        private static void ValidateRequests(IReadOnlyList<DirectorySpriteAtlasRequest> requests)
        {
            if (requests == null)
                throw new ArgumentNullException(nameof(requests));
            var outputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DirectorySpriteAtlasRequest request in requests)
            {
                if (request == null)
                    throw new ArgumentException("Atlas requests must not contain null entries.", nameof(requests));
                if (!AssetDatabase.IsValidFolder(request.SourceDirectory))
                    throw new InvalidOperationException("UI source directory is missing: " + request.SourceDirectory);
                if (!outputs.Add(request.AtlasPath))
                    throw new InvalidOperationException("Multiple directories target the same atlas: " + request.AtlasPath);
            }
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
                return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
    }
}
#endif
