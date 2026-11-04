using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using Rotation;

namespace MiniGameKit.Template.Editor
{
    /// <summary>
    /// Generates the small built-in font used before the first remote page and the
    /// subset font used by remote game UI. The startup font is static and has no
    /// source dependency; the remote game font stays dynamic and carries the TTF
    /// dependency so glyphs are generated only after the battle UI is loaded.
    /// </summary>
    public static class RotationFontOptimization
    {
        public const string SourceFontPath = "Assets/YooAssets/Fonts/MiniGameKitUIFont.ttf";
        public const string StartupFontPath = "Assets/Resources/Fonts/RotationStartupUIFont SDF.asset";
        public const string GameFontPath = "Assets/YooAssets/Fonts/RotationGameUIFont SDF.asset";

        private const string StartupMaterialRoot = "Assets/Resources/Fonts/";
        private const string GameMaterialRoot = "Assets/YooAssets/Fonts/";
        private const int StartupSamplingPointSize = 64;
        private const int StartupPadding = 4;
        private const int GameSamplingPointSize = 90;
        private const int GamePadding = 9;
        private const int StartupAtlasSize = 1024;
        private const int GameAtlasSize = 1024;
        // Loading failures can include this message from the level JSON reader.
        private const string StartupErrorCharacters = "关卡文件为空";

        private static readonly string[] StartupPrefabPaths =
        {
            "Assets/Resources/Prefabs/LoadingView.prefab",
            "Assets/YooAssets/DefaultPackage/UIPrefab/LoginView.prefab",
            "Assets/YooAssets/DefaultPackage/UIPrefab/MainView.prefab",
        };

        private static readonly string[] GamePrefabPaths =
        {
            "Assets/YooAssets/DefaultPackage/UIPrefab/BattleView.prefab",
            "Assets/YooAssets/DefaultPackage/UIPrefab/PauseView.prefab",
            "Assets/YooAssets/DefaultPackage/UIPrefab/PopupView.prefab",
            "Assets/YooAssets/DefaultPackage/UIPrefab/SettingView.prefab",
            "Assets/YooAssets/DefaultPackage/UIPrefab/SettleView.prefab",
            "Assets/YooAssets/DefaultPackage/UIPrefab/SupplyView.prefab",
        };

        [MenuItem("MiniGameKit/Rotation/Generate Optimized Fonts")]
        public static void GenerateOptimizedFonts()
        {
            GenerateAndConfigureForBatchMode();
            Debug.Log("Rotation optimized fonts generated, UI references rebound, and collectors configured.");
        }

        [MenuItem("MiniGameKit/Rotation/Validate Optimized Fonts")]
        public static void ValidateOptimizedFonts()
        {
            ValidateFontAsset(StartupFontPath, StartupAtlasSize, expectStatic: true, expectSourceFont: false);
            TMP_FontAsset startupFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(StartupFontPath);
            if (!startupFont.HasCharacters(StartupErrorCharacters, out List<char> missingCharacters))
                throw new InvalidOperationException("Startup error text is missing glyphs: " + new string(missingCharacters.ToArray()));
            ValidateFontAsset(GameFontPath, GameAtlasSize, expectStatic: false, expectSourceFont: true);

            foreach (string path in StartupPrefabPaths)
                ValidatePrefabFont(path, StartupFontPath);
            foreach (string path in GamePrefabPaths)
                ValidatePrefabFont(path, GameFontPath);

            Debug.Log("Rotation optimized font validation completed.");
        }

        public static void GenerateForBatchMode()
        {
            GenerateInternal();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ValidateOptimizedFonts();
        }

        public static void GenerateAndConfigureForBatchMode()
        {
            GenerateInternal();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            TemplateYooAssetBuild.ConfigureCollectors();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ValidateOptimizedFonts();
        }

        private static void GenerateInternal()
        {
            Font source = AssetDatabase.LoadAssetAtPath<Font>(SourceFontPath);
            if (source == null)
                throw new InvalidOperationException("Rotation font source is missing: " + SourceFontPath);

            string startupCharacters = CollectCharacters(StartupPrefabPaths, new[]
            {
                "Assets/Scripts/Template/Rotation/RotationApplicationRoot.cs",
                "Assets/Scripts/Template/Rotation/LoginFlowController.cs",
                "Assets/Scripts/Template/Rotation/MainView.cs",
            }) + StartupErrorCharacters;
            TMP_FontAsset startupFont = CreateFontAsset(
                source,
                StartupFontPath,
                "RotationStartupUIFont SDF",
                startupCharacters,
                StartupAtlasSize,
                StartupSamplingPointSize,
                StartupPadding,
                staticAtlas: true,
                keepSourceFont: false);
            TMP_FontAsset gameFont = CreateFontAsset(
                source,
                GameFontPath,
                "RotationGameUIFont SDF",
                // The battle font follows the beetle release pattern: keep the
                // font asset empty and generate glyphs after the battle bundle loads.
                string.Empty,
                GameAtlasSize,
                GameSamplingPointSize,
                GamePadding,
                staticAtlas: false,
                keepSourceFont: true);

            var startupMaterials = new Dictionary<int, Material>();
            var gameMaterials = new Dictionary<int, Material>();
            RebindPrefabs(StartupPrefabPaths, startupFont, startupMaterials, StartupMaterialRoot, "RotationStartupUIFont");
            RebindPrefabs(GamePrefabPaths, gameFont, gameMaterials, GameMaterialRoot, "RotationGameUIFont");
            RebindScoreStyle(gameFont, gameMaterials, GameMaterialRoot, "RotationGameUIFont");
        }

        private static TMP_FontAsset CreateFontAsset(
            Font source,
            string assetPath,
            string assetName,
            string characters,
            int atlasSize,
            int samplingPointSize,
            int padding,
            bool staticAtlas,
            bool keepSourceFont)
        {
            DeleteAssetIfExists(assetPath);
            EnsureFolder(Path.GetDirectoryName(assetPath));

            TMP_FontAsset font = TMP_FontAsset.CreateFontAsset(
                source,
                samplingPointSize,
                padding,
                GlyphRenderMode.SDFAA,
                atlasSize,
                atlasSize,
                AtlasPopulationMode.Dynamic,
                !staticAtlas);
            if (font == null)
                throw new InvalidOperationException("Failed to create TMP font asset: " + assetName);

            font.name = assetName;
            if (staticAtlas)
            {
                if (!font.TryAddCharacters(characters, out string missingCharacters)
                    || !string.IsNullOrEmpty(missingCharacters))
                {
                    UnityEngine.Object.DestroyImmediate(font);
                    throw new InvalidOperationException(
                        assetName + " is missing source characters: " + missingCharacters);
                }
            }

            font.atlasPopulationMode = staticAtlas ? AtlasPopulationMode.Static : AtlasPopulationMode.Dynamic;
            if (font.fallbackFontAssetTable != null)
                font.fallbackFontAssetTable.Clear();

            Texture2D atlas = font.atlasTexture;
            Material material = font.material;
            atlas.name = assetName + " Atlas";
            material.name = assetName + " Material";
            AssetDatabase.CreateAsset(font, assetPath);
            AssetDatabase.AddObjectToAsset(atlas, font);
            AssetDatabase.AddObjectToAsset(material, font);

            SerializedObject serialized = new SerializedObject(font);
            if (!keepSourceFont)
            {
                SetObjectReference(serialized, "m_SourceFontFile_EditorRef", null);
                SetObjectReference(serialized, "m_SourceFontFile", null);
                SerializedProperty sourceGuid = serialized.FindProperty("m_SourceFontFileGUID");
                if (sourceGuid != null)
                    sourceGuid.stringValue = string.Empty;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
        }

        private static void RebindPrefabs(
            IEnumerable<string> prefabPaths,
            TMP_FontAsset font,
            Dictionary<int, Material> materials,
            string materialRoot,
            string materialPrefix)
        {
            foreach (string prefabPath in prefabPaths)
            {
                if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null)
                    throw new InvalidOperationException("Font optimization prefab is missing: " + prefabPath);

                GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
                try
                {
                    foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(true))
                    {
                        Material sourceMaterial = text.fontSharedMaterial;
                        if (sourceMaterial == null && text.font != null)
                            sourceMaterial = text.font.material;
                        Material targetMaterial = GetOrCreateMaterial(
                            sourceMaterial,
                            font,
                            materials,
                            materialRoot,
                            materialPrefix);
                        text.font = font;
                        text.fontSharedMaterial = targetMaterial;
                    }

                    PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
        }

        private static void RebindScoreStyle(
            TMP_FontAsset font,
            Dictionary<int, Material> materials,
            string materialRoot,
            string materialPrefix)
        {
            const string scoreStylePath = "Assets/YooAssets/DefaultPackage/Input/RotationScoreStyle.asset";
            RotationScoreStyle style = AssetDatabase.LoadAssetAtPath<RotationScoreStyle>(scoreStylePath);
            if (style == null)
                throw new InvalidOperationException("Rotation score style is missing: " + scoreStylePath);

            SerializedObject serialized = new SerializedObject(style);
            SerializedProperty materialProperty = serialized.FindProperty("material");
            Material sourceMaterial = materialProperty != null
                ? materialProperty.objectReferenceValue as Material
                : null;
            Material targetMaterial = GetOrCreateMaterial(
                sourceMaterial,
                font,
                materials,
                materialRoot,
                materialPrefix);
            if (materialProperty != null)
            {
                materialProperty.objectReferenceValue = targetMaterial;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(style);
            }
        }

        private static Material GetOrCreateMaterial(
            Material source,
            TMP_FontAsset font,
            Dictionary<int, Material> materials,
            string materialRoot,
            string materialPrefix)
        {
            if (source == null)
                return font.material;

            int key = source.GetInstanceID();
            if (materials.TryGetValue(key, out Material existing))
                return existing;

            string safeName = Sanitize(source.name);
            string path = materialRoot + materialPrefix + "_" + safeName + ".mat";
            DeleteAssetIfExists(path);

            Material clone = new Material(source)
            {
                name = materialPrefix + "_" + safeName,
            };
            clone.SetTexture("_MainTex", font.atlasTexture);
            if (clone.HasProperty("_TextureWidth")) clone.SetFloat("_TextureWidth", font.atlasWidth);
            if (clone.HasProperty("_TextureHeight")) clone.SetFloat("_TextureHeight", font.atlasHeight);
            if (clone.HasProperty("_GradientScale") && font.material.HasProperty("_GradientScale"))
                clone.SetFloat("_GradientScale", font.material.GetFloat("_GradientScale"));
            AssetDatabase.CreateAsset(clone, path);
            materials.Add(key, clone);
            return clone;
        }

        private static string CollectCharacters(IEnumerable<string> prefabPaths, IEnumerable<string> sourceRoots)
        {
            var characters = new HashSet<char>();
            for (char value = (char)32; value <= (char)126; value++)
                characters.Add(value);

            foreach (string path in prefabPaths)
                AddPrefabTextCharacters(characters, path);
            foreach (string root in sourceRoots)
            {
                if (File.Exists(root))
                {
                    AddQuotedLiteralCharacters(characters, root);
                    continue;
                }

                if (!Directory.Exists(root))
                    continue;
                foreach (string path in Directory.GetFiles(root, "*.*", SearchOption.AllDirectories))
                {
                    string extension = Path.GetExtension(path);
                    if (extension.Equals(".cs", StringComparison.OrdinalIgnoreCase)
                        || extension.Equals(".json", StringComparison.OrdinalIgnoreCase)
                        || extension.Equals(".txt", StringComparison.OrdinalIgnoreCase)
                        || extension.Equals(".csv", StringComparison.OrdinalIgnoreCase))
                    {
                        AddQuotedLiteralCharacters(characters, path);
                    }
                }
            }

            return new string(characters.OrderBy(value => value).ToArray());
        }

        private static void AddPrefabTextCharacters(ISet<char> characters, string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
                throw new InvalidOperationException("Font optimization prefab is missing: " + path);

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(true))
                    AddCharacters(characters, text.text);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void AddQuotedLiteralCharacters(ISet<char> characters, string path)
        {
            if (!File.Exists(path))
                throw new InvalidOperationException("Font source text is missing: " + path);

            string source = File.ReadAllText(path, Encoding.UTF8);
            foreach (Match match in Regex.Matches(source, "\\\"(?:\\\\.|[^\\\"\\\\])*\\\""))
            {
                string value = match.Value.Substring(1, match.Value.Length - 2);
                try
                {
                    AddCharacters(characters, Regex.Unescape(value));
                }
                catch (ArgumentException)
                {
                    AddCharacters(characters, value);
                }
            }
        }

        private static void AddCharacters(ISet<char> characters, string text)
        {
            if (string.IsNullOrEmpty(text))
                return;

            foreach (char value in text)
            {
                if (!char.IsWhiteSpace(value) && !char.IsSurrogate(value))
                    characters.Add(value);
            }
        }

        private static void ValidateFontAsset(string path, int expectedAtlasSize, bool expectStatic, bool expectSourceFont)
        {
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (font == null)
                throw new InvalidOperationException("Optimized font is missing: " + path);
            if ((font.atlasPopulationMode == AtlasPopulationMode.Static) != expectStatic)
                throw new InvalidOperationException("Unexpected atlas population mode: " + path);
            if (font.atlasWidth != expectedAtlasSize || font.atlasHeight != expectedAtlasSize)
                throw new InvalidOperationException("Unexpected optimized font atlas size: " + path);
            bool hasSourceFont = AssetDatabase.GetDependencies(path, true)
                .Any(item => item.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase));
            if (hasSourceFont != expectSourceFont)
                throw new InvalidOperationException("Unexpected source TTF dependency: " + path);
        }

        private static void ValidatePrefabFont(string path, string expectedFontPath)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
                throw new InvalidOperationException("Font optimization prefab is missing: " + path);
            foreach (TMP_Text text in prefab.GetComponentsInChildren<TMP_Text>(true))
            {
                if (text.font == null || !string.Equals(AssetDatabase.GetAssetPath(text.font), expectedFontPath, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Unexpected font on " + path + "/" + text.name);
            }
        }

        private static void SetObjectReference(SerializedObject serialized, string propertyName, UnityEngine.Object value)
        {
            SerializedProperty property = serialized.FindProperty(propertyName);
            if (property != null)
                property.objectReferenceValue = value;
        }

        private static void DeleteAssetIfExists(string path)
        {
            if (!string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path)))
                AssetDatabase.DeleteAsset(path);
        }

        private static void EnsureFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || AssetDatabase.IsValidFolder(folder))
                return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            string name = Path.GetFileName(folder);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }

        private static string Sanitize(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "Default";
            var builder = new StringBuilder(value.Length);
            foreach (char character in value)
                builder.Append(char.IsLetterOrDigit(character) || character == '_' ? character : '_');
            return builder.ToString();
        }
    }
}
