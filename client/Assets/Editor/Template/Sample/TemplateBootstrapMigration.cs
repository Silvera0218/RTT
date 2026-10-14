using System;
using System.IO;
using System.Text.RegularExpressions;
using MiniGameKit.Editor.Bootstrap;
using MiniGameKit.Sample;
using MiniGameKit.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using AssetSettings = MiniGameKit.Assets.YooAsset.MiniGameKitSettings;
using Object = UnityEngine.Object;

namespace MiniGameKit.Template.Editor
{
    /// <summary>User-invoked template entry migration; generated assets have Unity-owned GUIDs.</summary>
    public static class TemplateBootstrapMigration
    {
        private const string Menu = "Tools/MiniGameKit/Bootstrap/";
        private const string SettingsPath = "Assets/Resources/Config/MiniGameKitSettings.asset";
        private const string BackendSettingsPath = "Assets/Resources/MiniGameKitSettings.asset";
        private const string UiConfigPath = "Assets/Resources/Config/UIConfig.asset";
        private const string SampleScenePath = "Assets/YooAssets/DefaultPackage/Scenes/SampleScene.unity";
        private const string LoadingPath = "Assets/YooAssets/DefaultPackage/UIPrefab/LoadingView.prefab";

        [MenuItem(Menu + "Preview Migration")]
        public static void Preview() => Debug.Log(BootstrapPrefabMigration.Preview(CreateRequest()));

        [MenuItem(Menu + "Apply Migration")]
        public static void Apply() => BootstrapPrefabMigration.Apply(CreateRequest());

        [MenuItem(Menu + "Rollback Last Migration")]
        public static void Rollback() => BootstrapPrefabMigration.RollbackLast(CreateRequest());

        [MenuItem(Menu + "Apply Migration", true)]
        [MenuItem(Menu + "Rollback Last Migration", true)]
        private static bool CanApply() => !EditorApplication.isPlayingOrWillChangePlaymode
            && !EditorApplication.isCompiling && !EditorApplication.isUpdating;

        private static BootstrapMigrationRequest CreateRequest() => new BootstrapMigrationRequest
        {
            ProjectId = "MiniGameKitTemplate",
            EntryType = typeof(SampleApplicationRoot),
            RequireSharedAssets = true,
            AdditionalAssetPaths = new[] { SettingsPath, UiConfigPath, SampleScenePath, LoadingPath, "Assets/AssetBundleCollectorSetting.asset" },
            PrepareAssets = PrepareAssets,
            ConfigureRoot = root =>
            {
                Component entry = root.GetComponent<SampleApplicationRoot>();
                BootstrapPrefabMigration.SetReference(entry, "settings", RequireAsset<AssetSettings>(SettingsPath));
                BootstrapPrefabMigration.SetReference(entry, "backendSettings", RequireAsset<MiniGameKit.MiniGameKitSettings>(BackendSettingsPath));
                BootstrapPrefabMigration.SetReference(entry, "uiConfig", RequireAsset<UIConfig>(UiConfigPath));
            }
        };

        private static void PrepareAssets()
        {
            RequireAsset<MiniGameKit.MiniGameKitSettings>(BackendSettingsPath);
            CreateResourceSettings();
            CreateUiConfig();
            CreateLoadingView();
            CreateSampleScene();
            TemplateYooAssetBuild.ConfigureCollectors();
        }

        private static void CreateResourceSettings()
        {
            if (AssetDatabase.LoadAssetAtPath<AssetSettings>(SettingsPath) != null) return;
            // Read the old serialized source before its obsolete fields can be discarded on an editor save.
            string legacy = File.ReadAllText(BackendSettingsPath);
            string package = ReadLegacyValue(legacy, "yooPackageName");
            string cdn = ReadLegacyValue(legacy, "cdnBaseUrl");
            string timeout = ReadLegacyValue(legacy, "requestTimeoutSeconds");
            if (!int.TryParse(timeout, out int seconds) || seconds < 1)
                throw new InvalidOperationException("Legacy requestTimeoutSeconds is invalid; restore its serialized value before migration.");
            var settings = ScriptableObject.CreateInstance<AssetSettings>();
            var serialized = new SerializedObject(settings);
            serialized.FindProperty("packageName").stringValue = package;
            serialized.FindProperty("mainSceneAddress").stringValue = "Scenes/SampleScene";
            serialized.FindProperty("remotePrimaryUrl").stringValue = cdn;
            serialized.FindProperty("requestTimeoutSeconds").intValue = seconds;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            settings.ValidateForStartup();
            AssetDatabase.CreateAsset(settings, SettingsPath);
        }

        private static string ReadLegacyValue(string yaml, string name)
        {
            Match match = Regex.Match(yaml, "^  " + Regex.Escape(name) + ":(.*)$", RegexOptions.Multiline);
            if (!match.Success) throw new InvalidOperationException("Legacy resource setting missing: " + name + ". Restore the pre-migration asset or create " + SettingsPath + " explicitly.");
            string value = match.Groups[1].Value.Trim();
            if (value.StartsWith("\"", StringComparison.Ordinal) || value.StartsWith("'", StringComparison.Ordinal))
                throw new InvalidOperationException("Quoted YAML resource setting requires explicit migration: " + name);
            return value;
        }

        private static void CreateUiConfig()
        {
            UIConfig config = AssetDatabase.LoadAssetAtPath<UIConfig>(UiConfigPath);
            if (config != null)
            {
                config.ValidateForStartup();
                config.Get(new UIViewKey("sample.loading"));
                return;
            }
            config = ScriptableObject.CreateInstance<UIConfig>();
            var serialized = new SerializedObject(config);
            SerializedProperty items = serialized.FindProperty("items");
            items.arraySize = 1;
            SerializedProperty loading = items.GetArrayElementAtIndex(0);
            loading.FindPropertyRelative("viewKey").FindPropertyRelative("value").stringValue = "sample.loading";
            loading.FindPropertyRelative("address").stringValue = "UIPrefab/LoadingView";
            loading.FindPropertyRelative("layer").enumValueIndex = (int)UILayer.Top;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            config.ValidateForStartup();
            AssetDatabase.CreateAsset(config, UiConfigPath);
        }

        private static void CreateSampleScene()
        {
            bool exists = File.Exists(SampleScenePath);
            Scene scene = exists ? EditorSceneManager.OpenScene(SampleScenePath, OpenSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (exists)
            {
                int installers = 0;
                foreach (GameObject root in scene.GetRootGameObjects())
                    installers += root.GetComponentsInChildren<SampleSceneInstaller>(true).Length;
                if (installers != 1) throw new InvalidOperationException("Existing SampleScene requires exactly one SampleSceneInstaller. Its authored content was not replaced.");
                return;
            }
            new GameObject("SampleSceneInstaller").AddComponent<SampleSceneInstaller>();
            if (!EditorSceneManager.SaveScene(scene, SampleScenePath)) throw new IOException("Could not save " + SampleScenePath);
        }

        private static void CreateLoadingView()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(LoadingPath) != null) return;
            TMP_FontAsset font = TMP_Settings.defaultFontAsset;
            if (font == null) throw new InvalidOperationException("Import TMP Essential Resources and set a default TMP font before generating the loading view.");
            var root = new GameObject("LoadingView", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LoadingView));
            try
            {
                var rootRect = (RectTransform)root.transform;
                rootRect.anchorMin = Vector2.zero;
                rootRect.anchorMax = Vector2.one;
                rootRect.offsetMin = rootRect.offsetMax = Vector2.zero;
                root.GetComponent<Image>().color = new Color(0.08f, 0.1f, 0.15f, 1);
                RectTransform status = CreateRect("Status", root.transform, new Vector2(0, 90), new Vector2(800, 100));
                TextMeshProUGUI label = status.gameObject.AddComponent<TextMeshProUGUI>();
                label.font = font;
                label.text = "Loading";
                label.fontSize = 40;
                label.alignment = TextAlignmentOptions.Center;
                label.raycastTarget = false;
                RectTransform track = CreateRect("Progress", root.transform, Vector2.zero, new Vector2(720, 24));
                Image background = track.gameObject.AddComponent<Image>();
                background.color = new Color(0.2f, 0.23f, 0.3f, 1);
                Slider slider = track.gameObject.AddComponent<Slider>();
                slider.interactable = false;
                slider.transition = Selectable.Transition.None;
                RectTransform fill = CreateRect("Fill", track, Vector2.zero, Vector2.zero);
                fill.anchorMin = Vector2.zero;
                fill.anchorMax = Vector2.one;
                fill.offsetMin = fill.offsetMax = Vector2.zero;
                Image fillImage = fill.gameObject.AddComponent<Image>();
                fillImage.color = new Color(0.3f, 0.7f, 1, 1);
                slider.fillRect = fill;
                BootstrapPrefabMigration.SetReference(root.GetComponent<LoadingView>(), "statusText", label);
                BootstrapPrefabMigration.SetReference(root.GetComponent<LoadingView>(), "progressSlider", slider);
                if (PrefabUtility.SaveAsPrefabAsset(root, LoadingPath) == null) throw new IOException("Could not save " + LoadingPath);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static RectTransform CreateRect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static T RequireAsset<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path)
            ?? throw new InvalidOperationException("Required asset missing: " + path);
    }
}
