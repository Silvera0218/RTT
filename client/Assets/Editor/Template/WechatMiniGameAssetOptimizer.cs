using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MiniGameKit.EditorTools
{
    public sealed class WechatMiniGameAssetOptimizer : IPreprocessBuildWithReport
    {
        private const string ResourcesRoot = "Assets/Resources";
        private const string YooAssetDefaultPackageRoot = "Assets/YooAssets/DefaultPackage";
        private const string UiFontAssetPath = "Assets/YooAssets/Fonts/MiniGameKitUIFont SDF.asset";
        private const int WebGLMaxTextureSize = 1024;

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
            int changedFonts = OptimizeFontsForWebGL();
            return new OptimizationResult(changedTextures, changedFonts);
        }

        public static int OptimizeResourcesForWebGL(bool forceReimport)
        {
            string[] textureRoots = GetExistingTextureRoots();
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
                if (importer == null || importer.textureType != TextureImporterType.Sprite)
                {
                    continue;
                }

                TextureImporterPlatformSettings settings = importer.GetPlatformTextureSettings("WebGL");
                bool needsChange = !settings.overridden ||
                    settings.maxTextureSize > WebGLMaxTextureSize ||
                    settings.textureCompression != TextureImporterCompression.Compressed;

                if (!needsChange)
                {
                    continue;
                }

                settings.overridden = true;
                settings.maxTextureSize = Math.Min(
                    settings.maxTextureSize > 0 ? settings.maxTextureSize : WebGLMaxTextureSize,
                    WebGLMaxTextureSize);
                settings.textureCompression = TextureImporterCompression.Compressed;
                settings.compressionQuality = 50;
                settings.crunchedCompression = false;
                importer.SetPlatformTextureSettings(settings);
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

        private static string[] GetExistingTextureRoots()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, ".."));
            string[] candidates = { ResourcesRoot, YooAssetDefaultPackageRoot };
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
                    Debug.LogWarning("WeChat minigame texture directory not found: " + absoluteRoot);
                }
            }

            return existingRoots.ToArray();
        }

        private static int OptimizeFontsForWebGL()
        {
            UnityEngine.Object fontAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(UiFontAssetPath);
            if (fontAsset == null)
            {
                Debug.LogWarning("WeChat minigame UI font asset not found: " + UiFontAssetPath);
                return 0;
            }

            SerializedObject serializedFont = new SerializedObject(fontAsset);
            SerializedProperty clearDynamicData = serializedFont.FindProperty("m_ClearDynamicDataOnBuild");
            if (clearDynamicData == null)
            {
                Debug.LogWarning("WeChat minigame UI font asset does not expose m_ClearDynamicDataOnBuild: " + UiFontAssetPath);
                return 0;
            }

            if (clearDynamicData.boolValue)
            {
                return 0;
            }

            clearDynamicData.boolValue = true;
            serializedFont.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssets();
            return 1;
        }

        public readonly struct OptimizationResult
        {
            public OptimizationResult(int changedTextureImporters, int changedFontAssets)
            {
                ChangedTextureImporters = changedTextureImporters;
                ChangedFontAssets = changedFontAssets;
            }

            public int ChangedTextureImporters { get; }

            public int ChangedFontAssets { get; }

            public int TotalChanged => ChangedTextureImporters + ChangedFontAssets;

            public override string ToString()
            {
                return "Changed texture importers: " + ChangedTextureImporters +
                    ", changed font assets: " + ChangedFontAssets;
            }
        }
    }
}
