using AiPsd.PrefabTool.Runtime;
using UnityEditor;
using UnityEngine;

namespace AiPsd.PrefabTool.Editor
{
    internal sealed class PsdPrefabGenerationWindow : EditorWindow
    {
        private const string MenuPath = "MiniGameKit/UI/PSD/Generate Prefab From JSON";
        private TextAsset jsonAsset;
        private TextAsset previousJsonAsset;
        private readonly PsdPrefabGenerationOptions options = new PsdPrefabGenerationOptions();
        private string lastGeneratedPrefabPath;
        private string lastUpdatedSpriteMessage;
        private Vector2 scroll;

        [MenuItem(MenuPath)]
        private static void Open()
        {
            GetWindow<PsdPrefabGenerationWindow>("PSD Prefab");
        }

        private void OnEnable()
        {
            PsdPrefabGenerationPreferences.Load(options);
        }

        private void OnDisable()
        {
            PsdPrefabGenerationPreferences.Save(options);
        }

        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("PSD JSON To UGUI Prefab", EditorStyles.boldLabel);
            EditorGUILayout.Space(6);

            EditorGUI.BeginChangeCheck();
            TextAsset selectedJsonAsset = (TextAsset)EditorGUILayout.ObjectField("PSD JSON", jsonAsset, typeof(TextAsset), false);
            if (EditorGUI.EndChangeCheck())
            {
                jsonAsset = selectedJsonAsset;
                if (jsonAsset != previousJsonAsset)
                {
                    options.prefabName = string.Empty;
                    previousJsonAsset = jsonAsset;
                }
            }

            if (DrawFolderField("Sprite Root", ref options.spriteRootFolder, PsdPrefabGenerationOptions.DefaultSpriteRootFolder))
            {
                PsdPrefabGenerationPreferences.SaveSpriteRootFolder(options.spriteRootFolder);
            }

            if (DrawFolderField("Prefab Output", ref options.outputFolder, PsdPrefabGenerationOptions.DefaultOutputFolder))
            {
                PsdPrefabGenerationPreferences.SaveOutputFolder(options.outputFolder);
            }

            options.prefabName = EditorGUILayout.TextField("Prefab Name", options.prefabName);

            EditorGUI.BeginChangeCheck();
            options.generateUnknownAsContainer = EditorGUILayout.Toggle("Unknown As Container", options.generateUnknownAsContainer);
            if (EditorGUI.EndChangeCheck())
            {
                PsdPrefabGenerationPreferences.SaveGenerateUnknownAsContainer(options.generateUnknownAsContainer);
            }

            EditorGUILayout.Space(10);
            using (new EditorGUI.DisabledScope(jsonAsset == null))
            {
                if (GUILayout.Button("Apply Sprite Import Settings", GUILayout.Height(28)))
                {
                    ApplySpriteImportSettings();
                }

                if (GUILayout.Button("Update/Create Prefab", GUILayout.Height(32)))
                {
                    Generate();
                }
            }

            if (!string.IsNullOrEmpty(lastUpdatedSpriteMessage))
            {
                EditorGUILayout.Space(8);
                EditorGUILayout.HelpBox(lastUpdatedSpriteMessage, MessageType.Info);
            }

            if (!string.IsNullOrEmpty(lastGeneratedPrefabPath))
            {
                EditorGUILayout.Space(8);
                EditorGUILayout.HelpBox($"Updated/Created: {lastGeneratedPrefabPath}", MessageType.Info);
                if (GUILayout.Button("Ping Generated Prefab"))
                {
                    PsdJsonImporter.PingAsset(lastGeneratedPrefabPath);
                }
            }

            EditorGUILayout.Space(12);
            EditorGUILayout.HelpBox("The generator expects PNG sprites to be inside the Unity Assets folder. If JSON exportPath already starts with Assets/, Sprite Root is ignored for that asset.", MessageType.None);
            EditorGUILayout.HelpBox("New prefabs are generated as runtime UI panels without Canvas, CanvasScaler, or GraphicRaycaster on the root. Existing prefab root components and layout are preserved during incremental updates.", MessageType.Info);
            EditorGUILayout.EndScrollView();
        }

        private bool DrawFolderField(string label, ref string folder, string fallback)
        {
            bool changed = false;
            EditorGUILayout.BeginHorizontal();
            EditorGUI.BeginChangeCheck();
            string typedFolder = EditorGUILayout.DelayedTextField(label, folder);
            if (EditorGUI.EndChangeCheck())
            {
                string normalized = PsdPrefabGenerationPreferences.NormalizeAssetFolderPath(typedFolder, fallback);
                if (PsdJsonImporter.IsAssetPathInsideProject(normalized))
                {
                    folder = normalized;
                    changed = true;
                }
                else
                {
                    EditorUtility.DisplayDialog("Invalid Folder", "Please enter a folder inside this Unity project's Assets directory.", "OK");
                }
            }

            if (GUILayout.Button("Select", GUILayout.Width(70)))
            {
                string selected = EditorUtility.OpenFolderPanel(label, Application.dataPath, string.Empty);
                string assetPath = PsdJsonImporter.AbsolutePathToAssetPath(selected);
                if (!string.IsNullOrEmpty(assetPath))
                {
                    folder = PsdPrefabGenerationPreferences.NormalizeAssetFolderPath(assetPath, fallback);
                    changed = true;
                }
                else if (!string.IsNullOrEmpty(selected))
                {
                    EditorUtility.DisplayDialog("Invalid Folder", "Please select a folder inside this Unity project's Assets directory.", "OK");
                }
            }

            EditorGUILayout.EndHorizontal();
            return changed;
        }

        private void Generate()
        {
            string jsonAssetPath = AssetDatabase.GetAssetPath(jsonAsset);
            if (string.IsNullOrEmpty(jsonAssetPath))
            {
                EditorUtility.DisplayDialog("Missing JSON", "Please select a PSD JSON TextAsset.", "OK");
                return;
            }

            try
            {
                NormalizeAndSaveOptions();

                PsdUiDocument document = PsdJsonImporter.LoadDocument(jsonAssetPath);
                lastGeneratedPrefabPath = PsdPrefabGenerator.GeneratePrefab(document, jsonAssetPath, options);
                PsdJsonImporter.PingAsset(lastGeneratedPrefabPath);
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Update/Create Prefab Failed", exception.Message, "OK");
            }
        }

        private void ApplySpriteImportSettings()
        {
            string jsonAssetPath = AssetDatabase.GetAssetPath(jsonAsset);
            if (string.IsNullOrEmpty(jsonAssetPath))
            {
                EditorUtility.DisplayDialog("Missing JSON", "Please select a PSD JSON TextAsset.", "OK");
                return;
            }

            try
            {
                NormalizeAndSaveOptions();

                PsdUiDocument document = PsdJsonImporter.LoadDocument(jsonAssetPath);
                PsdPrefabGenerator.SpriteImportSettingsResult result = PsdPrefabGenerator.ApplySpriteImportSettings(document, jsonAssetPath, options);
                lastUpdatedSpriteMessage = $"Applied sprite import settings: {result.SpriteCount} sprites checked, {result.ChangedCount} sprites reimported, {result.RenamedSpriteCount} export names renamed in JSON.";
                EditorUtility.DisplayDialog("Apply Sprite Import Settings", lastUpdatedSpriteMessage, "OK");
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Apply Sprite Import Settings Failed", exception.Message, "OK");
            }
        }

        private void NormalizeAndSaveOptions()
        {
            options.spriteRootFolder = PsdPrefabGenerationPreferences.NormalizeAssetFolderPath(options.spriteRootFolder, PsdPrefabGenerationOptions.DefaultSpriteRootFolder);
            options.outputFolder = PsdPrefabGenerationPreferences.NormalizeAssetFolderPath(options.outputFolder, PsdPrefabGenerationOptions.DefaultOutputFolder);
            options.prefabName = PsdPrefabGenerator.NormalizePrefabName(options.prefabName);
            PsdPrefabGenerationPreferences.Save(options);
        }
    }
}
