using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;

namespace MiniGameKit.EditorTools
{
    public sealed class WechatMiniGameAssetOptimizer : IPreprocessBuildWithReport
    {
        private const string ResourcesRoot = "Assets/Resources";
        private const string YooAssetsRoot = "Assets/YooAssets";
        private static readonly string[] UiFontAssetPaths =
        {
            "Assets/Resources/Fonts/RotationStartupUIFont SDF.asset",
            "Assets/YooAssets/Fonts/RotationGameUIFont SDF.asset",
        };
        private const int WebGLMaxTextureSize = 1024;
        private const int WebGLUiTextureSize = 2048;
        private const string UiRoot = "Assets/YooAssets/DefaultPackage/UI/";
        private const string LoadingRoot = "Assets/Resources/UI/Loading/";
        private const string SpineEffectRoot = "Assets/YooAssets/DefaultPackage/UIEffect/";

        public int callbackOrder => -10000;

        [MenuItem("微信小游戏/压缩首包资源(WebGL)")]
        public static void OptimizeMenu()
        {
            OptimizationResult result = OptimizeAssetsForWebGL(true);
            Debug.Log("WeChat minigame WebGL resource optimization complete. " + result);
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report == null || report.summary.platform != BuildTarget.WebGL)
            {
                return;
            }

            OptimizationResult result = OptimizeAssetsForWebGL(false);
            if (result.TotalChanged > 0)
            {
                Debug.Log("WeChat minigame WebGL resource optimization changed assets before build: " + result);
            }
        }

        public static OptimizationResult OptimizeAssetsForWebGL(bool forceReimport)
        {
            int changedTextures = OptimizeResourcesForWebGL(forceReimport);
            int changedAtlases = OptimizeAtlasesForWebGL();
            int changedAudio = OptimizeAudioForWebGL();
            int changedFonts = OptimizeFontsForWebGL();
            return new OptimizationResult(changedTextures, changedFonts, changedAudio, changedAtlases);
        }

        private static bool IsManagedPath(string path) => path.StartsWith(ResourcesRoot + "/", StringComparison.Ordinal)
            || path.StartsWith(YooAssetsRoot + "/", StringComparison.Ordinal);

        private static bool IsAtlasSource(string path) => (path.StartsWith(UiRoot, StringComparison.Ordinal)
            && !path.Contains("/_DuplicateImages/")) || path.StartsWith(LoadingRoot, StringComparison.Ordinal);

        // Only platform/CPU-copy settings are owned here. Sprite geometry, borders, PPU and Spine alpha remain authored.
        internal static bool ConfigureTexture(TextureImporter importer)
        {
            string path = importer.assetPath;
            if (!IsManagedPath(path) || importer.textureShape != TextureImporterShape.Texture2D
                || importer.textureType != TextureImporterType.Sprite && importer.textureType != TextureImporterType.Default) return false;
            bool source = IsAtlasSource(path), spine = path.StartsWith(SpineEffectRoot, StringComparison.Ordinal);
            var format = source ? TextureImporterFormat.RGBA32 : spine ? TextureImporterFormat.ASTC_4x4 : TextureImporterFormat.ASTC_6x6;
            var compression = source ? TextureImporterCompression.Uncompressed : TextureImporterCompression.Compressed;
            int maximum = source || spine ? WebGLUiTextureSize : WebGLMaxTextureSize;
            var settings = importer.GetPlatformTextureSettings("WebGL");
            bool changed = !settings.overridden || settings.format != format || settings.maxTextureSize != maximum
                || settings.textureCompression != compression || settings.compressionQuality != 50 || settings.crunchedCompression
                || importer.isReadable || importer.mipmapEnabled || importer.npotScale != TextureImporterNPOTScale.None
                || source && (importer.textureCompression != TextureImporterCompression.Uncompressed || importer.crunchedCompression);
            if (!changed) return false;
            settings.name = "WebGL"; settings.overridden = true; settings.maxTextureSize = maximum;
            settings.format = format; settings.textureCompression = compression; settings.compressionQuality = 50;
            settings.crunchedCompression = false;
            importer.SetPlatformTextureSettings(settings);
            importer.isReadable = false; importer.mipmapEnabled = false; importer.npotScale = TextureImporterNPOTScale.None;
            if (source)
            {
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.crunchedCompression = false;
            }
            return true;
        }

        public static int OptimizeResourcesForWebGL(bool forceReimport)
        {
            string[] textureRoots = GetExistingResourceRoots();
            if (textureRoots.Length == 0)
            {
                return 0;
            }

            string[] textureGuids = AssetDatabase.FindAssets("t:Texture2D", textureRoots);
            int changed = 0;
            foreach (string guid in textureGuids)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(assetPath))
                {
                    continue;
                }

                TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer == null || !ConfigureTexture(importer))
                {
                    continue;
                }

                changed++;

                if (forceReimport)
                {
                    importer.SaveAndReimport();
                }
                else
                {
                    EditorUtility.SetDirty(importer);
                    importer.SaveAndReimport();
                }
            }

            if (changed > 0)
            {
                AssetDatabase.SaveAssets();
            }

            return changed;
        }

        private static int OptimizeAtlasesForWebGL()
        {
            string[] roots = GetExistingResourceRoots();
            if (roots.Length == 0) return 0;
            int changed = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:SpriteAtlas", roots))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
                bool exactPixels = path == UiRoot + "Sprites/Block.spriteatlas";
                var format = exactPixels ? TextureImporterFormat.RGBA32 : TextureImporterFormat.ASTC_4x4;
                var compression = exactPixels ? TextureImporterCompression.Uncompressed : TextureImporterCompression.Compressed;
                var platform = atlas.GetPlatformSettings("WebGL");
                var texture = atlas.GetTextureSettings();
                if (platform.overridden && platform.format == format && platform.textureCompression == compression
                    && platform.maxTextureSize == WebGLUiTextureSize && platform.compressionQuality == 50 && !platform.crunchedCompression
                    && !texture.readable && !texture.generateMipMaps && texture.filterMode == FilterMode.Bilinear && texture.anisoLevel == 1) continue;
                platform.name = "WebGL"; platform.overridden = true; platform.maxTextureSize = WebGLUiTextureSize;
                platform.format = format; platform.textureCompression = compression; platform.compressionQuality = 50; platform.crunchedCompression = false;
                atlas.SetPlatformSettings(platform);
                texture.readable = false; texture.generateMipMaps = false; texture.filterMode = FilterMode.Bilinear; texture.anisoLevel = 1;
                atlas.SetTextureSettings(texture);
                EditorUtility.SetDirty(atlas); AssetDatabase.SaveAssetIfDirty(atlas);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate); changed++;
            }
            return changed;
        }

        private static int OptimizeAudioForWebGL()
        {
            string[] roots = GetExistingResourceRoots();
            if (roots.Length == 0) return 0;
            int changed = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", roots))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (importer == null || clip == null) continue;
                // Rotation's sub-two-second effects stay predecoded for frequent low-latency playback.
                bool shortSound = clip.length <= 2f, streaming = clip.length > 10f;
                var loadType = shortSound ? AudioClipLoadType.DecompressOnLoad
                    : streaming ? AudioClipLoadType.Streaming : AudioClipLoadType.CompressedInMemory;
                float quality = streaming ? .45f : .7f;
                var settings = importer.GetOverrideSampleSettings("WebGL");
                if (importer.ContainsSampleSettingsOverride("WebGL") && settings.loadType == loadType
                    && settings.compressionFormat == AudioCompressionFormat.AAC && Math.Abs(settings.quality - quality) < .001f
                    && settings.sampleRateSetting == AudioSampleRateSetting.PreserveSampleRate && settings.preloadAudioData == shortSound) continue;
                settings.loadType = loadType; settings.compressionFormat = AudioCompressionFormat.AAC;
                settings.quality = quality; settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                settings.preloadAudioData = shortSound;
                importer.SetOverrideSampleSettings("WebGL", settings); importer.SaveAndReimport(); changed++;
            }
            return changed;
        }

        private static string[] GetExistingResourceRoots()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, ".."));
            string[] candidates = { ResourcesRoot, YooAssetsRoot };
            List<string> existingRoots = new List<string>(candidates.Length);

            foreach (string candidate in candidates)
            {
                string absoluteRoot = Path.GetFullPath(Path.Combine(projectRoot, candidate));
                if (Directory.Exists(absoluteRoot))
                {
                    existingRoots.Add(candidate);
                }
                else
                {
                    Debug.LogWarning("WeChat minigame resource directory not found: " + absoluteRoot);
                }
            }

            return existingRoots.ToArray();
        }

        private static int OptimizeFontsForWebGL()
        {
            int changed = 0;
            foreach (string fontAssetPath in UiFontAssetPaths)
            {
                UnityEngine.Object fontAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(fontAssetPath);
                if (fontAsset == null)
                    continue;

                SerializedObject serializedFont = new SerializedObject(fontAsset);
                SerializedProperty clearDynamicData = serializedFont.FindProperty("m_ClearDynamicDataOnBuild");
                if (clearDynamicData == null)
                    continue;
                if (clearDynamicData.boolValue)
                    continue;

                clearDynamicData.boolValue = true;
                serializedFont.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(fontAsset);
                changed++;
            }

            if (changed > 0)
                AssetDatabase.SaveAssets();
            return changed;
        }

        public readonly struct OptimizationResult
        {
            public OptimizationResult(int changedTextureImporters, int changedFontAssets, int changedAudioImporters = 0, int changedSpriteAtlases = 0)
            {
                ChangedTextureImporters = changedTextureImporters;
                ChangedFontAssets = changedFontAssets;
                ChangedAudioImporters = changedAudioImporters;
                ChangedSpriteAtlases = changedSpriteAtlases;
            }

            public int ChangedTextureImporters { get; }

            public int ChangedFontAssets { get; }

            public int ChangedAudioImporters { get; }
            public int ChangedSpriteAtlases { get; }
            public int TotalChanged => ChangedTextureImporters + ChangedFontAssets + ChangedAudioImporters + ChangedSpriteAtlases;

            public override string ToString()
            {
                return "Changed texture importers: " + ChangedTextureImporters +
                    ", changed font assets: " + ChangedFontAssets + ", changed audio importers: " + ChangedAudioImporters
                    + ", changed sprite atlases: " + ChangedSpriteAtlases;
            }
        }
    }

    internal sealed class WechatResourceTexturePostprocessor : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            WechatMiniGameAssetOptimizer.ConfigureTexture((TextureImporter)assetImporter);
        }
    }
}
