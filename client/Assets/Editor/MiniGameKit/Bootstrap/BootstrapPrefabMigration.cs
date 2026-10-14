using System;
using System.Collections.Generic;
using System.IO;
using MiniGameKit.Application;
using MiniGameKit.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MiniGameKit.Editor.Bootstrap
{
    /// <summary>Explicit, transaction-backed bootstrap generation. Never runs on import or startup.</summary>
    public static class BootstrapPrefabMigration
    {
        public const string SharedRootPath = "Assets/Resources/Prefabs/MiniGameKit/ApplicationRoot.prefab";
        public const string SharedUiPath = "Assets/Resources/Prefabs/MiniGameKit/UIRoot.prefab";

        /// <summary>Lists every write target and verifies prerequisites without saving any assets.</summary>
        public static string Preview(BootstrapMigrationRequest request)
        {
            Preflight(request);
            return "Bootstrap migration: " + request.ProjectId + "\n" + string.Join("\n", Paths(request))
                + "\nPreserves authored product components and asset GUIDs; creates a variant and six-layer UI."
                + "\nDirty scenes/assets are refused. Failure restores assets, metadata and build scenes."
                + "\nA completed migration is a no-op on repeat. Rollback refuses later edited assets.";
        }

        /// <summary>Must be called from a user-invoked project menu.</summary>
        public static void Apply(BootstrapMigrationRequest request)
        {
            string preview = Preview(request);
            string backup = BackupDirectory(request);
            string completed = Path.Combine(backup, "complete");
            if (File.Exists(completed))
            {
                ValidateGenerated(request);
                Debug.Log("Bootstrap migration already applied; existing authored assets retained.");
                return;
            }
            if (File.Exists(Path.Combine(backup, "snapshot.json")))
                throw new InvalidOperationException("Incomplete migration backup exists. Run Rollback Last Migration before retrying: " + backup);
            if (!EditorUtility.DisplayDialog("Bootstrap Migration", preview, "Apply", "Cancel")) return;

            SceneSetup[] setup = EditorSceneManager.GetSceneManagerSetup();
            BootstrapAssetSnapshot snapshot = BootstrapAssetSnapshot.Capture(backup, Paths(request));
            try
            {
                foreach (string path in Paths(request)) EnsureAssetFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));
                BootstrapSceneOverrides sceneOverrides = CaptureSceneOverrides(request);
                request.PrepareAssets?.Invoke();
                GenerateSharedAssets();
                GenerateProductRoot(request);
                MigrateBootstrapScene(request, sceneOverrides);
                ValidateGenerated(request);
                RestoreExistingSceneSetup(setup);
                snapshot.Complete();
                File.WriteAllText(completed, "1");
                Debug.Log("Bootstrap migration completed. Backup: " + backup + ". Play Mode remains a separate manual validation.");
            }
            catch (Exception failure)
            {
                try
                {
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    snapshot.Restore(false);
                    RestoreExistingSceneSetup(setup);
                    File.Move(Path.Combine(backup, "snapshot.json"), Path.Combine(backup, "failed-restored-" + DateTime.UtcNow.Ticks + ".json"));
                }
                catch (Exception recovery)
                {
                    throw new AggregateException("Bootstrap migration and recovery failed; retain backup at " + backup, failure, recovery);
                }
                throw new InvalidOperationException("Bootstrap migration failed; files restored. Inspect the cause before retrying.", failure);
            }
        }

        /// <summary>Restores the last snapshot, refusing to discard any subsequent user edits.</summary>
        public static void RollbackLast(BootstrapMigrationRequest request)
        {
            Preflight(request);
            string backup = BackupDirectory(request);
            bool completed = File.Exists(Path.Combine(backup, "complete"));
            if (!EditorUtility.DisplayDialog("Rollback Bootstrap Migration", "Restore assets, metadata and build scenes from " + backup + "?", "Restore", "Cancel")) return;
            SceneSetup[] setup = EditorSceneManager.GetSceneManagerSetup();
            BootstrapAssetSnapshot.Load(backup).Restore(completed);
            // Importing restored scenes does not replace their loaded hierarchy.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RestoreExistingSceneSetup(setup);
            File.Move(Path.Combine(backup, "snapshot.json"), Path.Combine(backup, "restored-" + DateTime.UtcNow.Ticks + ".json"));
            if (File.Exists(Path.Combine(backup, "complete"))) File.Delete(Path.Combine(backup, "complete"));
            Debug.Log("Bootstrap migration rolled back. Original assets and GUIDs restored.");
        }

        private static void RestoreExistingSceneSetup(SceneSetup[] setup)
        {
            var survivingScenes = new List<SceneSetup>();
            int activeIndex = -1;
            int firstLoadedIndex = -1;
            foreach (SceneSetup scene in setup)
            {
                // Rollback may have deleted a generated Bootstrap/Sample scene that was open.
                if (string.IsNullOrEmpty(scene.path) || !File.Exists(scene.path)) continue;
                if (scene.isLoaded && firstLoadedIndex < 0) firstLoadedIndex = survivingScenes.Count;
                if (scene.isLoaded && scene.isActive) activeIndex = survivingScenes.Count;
                survivingScenes.Add(scene);
            }
            if (survivingScenes.Count == 0)
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                return;
            }
            if (activeIndex < 0)
            {
                activeIndex = firstLoadedIndex >= 0 ? firstLoadedIndex : 0;
                SceneSetup replacement = survivingScenes[activeIndex];
                replacement.isLoaded = true;
                replacement.isActive = true;
                survivingScenes[activeIndex] = replacement;
            }
            EditorSceneManager.RestoreSceneManagerSetup(survivingScenes.ToArray());
        }

        /// <summary>Creates missing asset folders through Unity so every GUID is Unity-generated.</summary>
        public static void EnsureAssetFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || path == "Assets" || path == "ProjectSettings") return;
            EditorPathPolicy.ResolveWithinRoot(UnityEngine.Application.dataPath, Path.GetFullPath(path));
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            EnsureAssetFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        /// <summary>Sets an existing serialized reference and fails on schema mismatch.</summary>
        public static void SetReference(Object owner, string field, Object value)
        {
            var serialized = new SerializedObject(owner);
            SerializedProperty property = serialized.FindProperty(field);
            if (property == null) throw new InvalidOperationException(owner.GetType().Name + "." + field + " is missing.");
            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Preflight(BootstrapMigrationRequest request)
        {
            if (request == null || string.IsNullOrEmpty(request.ProjectId)
                || request.ProjectId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || request.ProjectId.Contains("..") || request.ProjectId.Contains("/") || request.ProjectId.Contains("\\"))
                throw new ArgumentException("A simple project identifier is required.");
            if (request.EntryType == null || request.EntryType.IsAbstract || !typeof(ApplicationRootBase).IsAssignableFrom(request.EntryType))
                throw new ArgumentException("EntryType must be a concrete ApplicationRootBase.");
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Wait for Edit Mode and compilation/import completion.");
            if (PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Close Prefab Mode before migration.");
            if (request.RequireSharedAssets && (AssetDatabase.LoadAssetAtPath<GameObject>(SharedRootPath) == null
                || AssetDatabase.LoadAssetAtPath<GameObject>(SharedUiPath) == null))
                throw new InvalidOperationException("Run the source project's Apply Migration, sync its generated shared prefabs and metadata, then import them here before applying the template migration.");
            for (int index = 0; index < SceneManager.sceneCount; index++)
                if (SceneManager.GetSceneAt(index).isDirty)
                    throw new InvalidOperationException("Save or revert every dirty scene before migration.");
            foreach (string path in Paths(request))
            {
                if (!path.StartsWith("ProjectSettings/", StringComparison.Ordinal))
                    EditorPathPolicy.ResolveWithinRoot(UnityEngine.Application.dataPath, Path.GetFullPath(path));
                Object asset = AssetDatabase.LoadMainAssetAtPath(path);
                if (asset != null && EditorUtility.IsDirty(asset))
                    throw new InvalidOperationException("Save or revert dirty asset: " + path);
            }
        }

        private static string[] Paths(BootstrapMigrationRequest request)
        {
            var paths = new List<string> { SharedUiPath, SharedRootPath, request.ProductRootPath, request.BootstrapScenePath };
            paths.AddRange(request.AdditionalAssetPaths);
            paths.Add("ProjectSettings/EditorBuildSettings.asset");
            return paths.ToArray();
        }

        private static string BackupDirectory(BootstrapMigrationRequest request) =>
            EditorPathPolicy.ResolveWithinRoot(Path.GetFullPath("Library"), "MiniGameKitBootstrap/" + request.ProjectId);

        private static void GenerateSharedAssets()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(SharedUiPath) == null)
            {
                var ui = new GameObject("UIRoot", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(UIRoot));
                try
                {
                    ui.layer = LayerMask.NameToLayer("UI");
                    ui.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                    CanvasScaler scaler = ui.GetComponent<CanvasScaler>();
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution = new Vector2(1080, 1920);
                    scaler.matchWidthOrHeight = 0.5f;
                    foreach (string name in new[] { "Bottom", "Main", "Hud", "Popup", "Toast", "Top" })
                    {
                        var layer = new GameObject(name, typeof(RectTransform));
                        layer.layer = ui.layer;
                        var rect = (RectTransform)layer.transform;
                        rect.SetParent(ui.transform, false);
                        rect.anchorMin = Vector2.zero;
                        rect.anchorMax = Vector2.one;
                        rect.offsetMin = Vector2.zero;
                        rect.offsetMax = Vector2.zero;
                        SetReference(ui.GetComponent<UIRoot>(), char.ToLowerInvariant(name[0]) + name.Substring(1), rect);
                    }
                    SavePrefab(ui, SharedUiPath);
                }
                finally { Object.DestroyImmediate(ui); }
            }
            if (AssetDatabase.LoadAssetAtPath<GameObject>(SharedRootPath) != null) return;
            var root = new GameObject("ApplicationRoot");
            try
            {
                var camera = new GameObject("MainCamera", typeof(Camera), typeof(AudioListener));
                camera.tag = "MainCamera";
                camera.transform.SetParent(root.transform, false);
                camera.transform.localPosition = new Vector3(0, 0, -10);
                camera.GetComponent<Camera>().orthographic = true;
                ((GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SharedUiPath), root.transform)).name = "UIRoot";
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule)).transform.SetParent(root.transform, false);
                new GameObject("ServicesRoot").transform.SetParent(root.transform, false);
                SavePrefab(root, SharedRootPath);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static void GenerateProductRoot(BootstrapMigrationRequest request)
        {
            GameObject original = AssetDatabase.LoadAssetAtPath<GameObject>(request.ProductRootPath);
            GameObject authored = original != null ? PrefabUtility.LoadPrefabContents(request.ProductRootPath) : null;
            var product = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SharedRootPath));
            try
            {
                product.name = "AppRoot";
                if (authored != null) BootstrapHierarchyCopy.Copy(authored, product);
                Component entry = product.GetComponent(request.EntryType) ?? product.AddComponent(request.EntryType);
                SetReference(entry, "mainCamera", product.transform.Find("MainCamera").GetComponent<Camera>());
                SetReference(entry, "uiRoot", product.transform.Find("UIRoot").GetComponent<UIRoot>());
                SetReference(entry, "eventSystem", product.transform.Find("EventSystem").GetComponent<EventSystem>());
                SetReference(entry, "servicesRoot", product.transform.Find("ServicesRoot"));
                request.ConfigureRoot?.Invoke(product);
                SavePrefab(product, request.ProductRootPath);
            }
            finally
            {
                Object.DestroyImmediate(product);
                if (authored != null) PrefabUtility.UnloadPrefabContents(authored);
            }
        }

        private static BootstrapSceneOverrides CaptureSceneOverrides(BootstrapMigrationRequest request)
        {
            if (!File.Exists(request.BootstrapScenePath)) return null;
            Scene scene = EditorSceneManager.OpenScene(request.BootstrapScenePath, OpenSceneMode.Single);
            BootstrapSceneOverrides result = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.GetComponent(request.EntryType) == null) continue;
                if (result != null) throw new InvalidOperationException("Multiple application roots in Bootstrap.");
                if (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root) != request.ProductRootPath)
                    throw new InvalidOperationException("Bootstrap uses a custom application root; migrate it manually.");
                result = BootstrapSceneOverrides.Capture(root);
            }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            return result;
        }

        private static void MigrateBootstrapScene(BootstrapMigrationRequest request, BootstrapSceneOverrides sceneOverrides)
        {
            Scene scene = File.Exists(request.BootstrapScenePath)
                ? EditorSceneManager.OpenScene(request.BootstrapScenePath, OpenSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject product = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.GetComponent(request.EntryType) == null) continue;
                if (product != null) throw new InvalidOperationException("Bootstrap contains multiple application roots.");
                product = root;
            }
            if (product == null)
                product = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(request.ProductRootPath), scene);
            else if (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(product) != request.ProductRootPath)
                throw new InvalidOperationException("Bootstrap application root is not the expected prefab instance; migrate this custom scene manually.");
            sceneOverrides?.Apply(product);
            Transform ui = product.transform.Find("UIRoot");
            var serialized = new SerializedObject(ui);
            foreach (string axis in new[] { "x", "y", "z" })
            {
                SerializedProperty property = serialized.FindProperty("m_LocalScale." + axis);
                if (property.prefabOverride && property.floatValue == 0)
                    PrefabUtility.RevertPropertyOverride(property, InteractionMode.AutomatedAction);
            }
            if (!EditorSceneManager.SaveScene(scene, request.BootstrapScenePath))
                throw new IOException("Could not save Bootstrap scene: " + request.BootstrapScenePath);
            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(request.BootstrapScenePath, true) };
            foreach (EditorBuildSettingsScene existing in EditorBuildSettings.scenes)
                if (existing.path != request.BootstrapScenePath) scenes.Add(existing);
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void ValidateGenerated(BootstrapMigrationRequest request)
        {
            GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(request.ProductRootPath);
            if (root == null || PrefabUtility.GetPrefabAssetType(root) != PrefabAssetType.Variant)
                throw new InvalidOperationException("Product root must be a variant: " + request.ProductRootPath);
            if (root.GetComponent(request.EntryType) == null) throw new InvalidOperationException("Product root entry component missing.");
            root.GetComponentInChildren<UIRoot>(true).ValidateForStartup();
            var entry = new SerializedObject(root.GetComponent(request.EntryType));
            foreach (string field in new[] { "mainCamera", "uiRoot", "uiConfig", "eventSystem", "servicesRoot" })
                if (entry.FindProperty(field)?.objectReferenceValue == null)
                    throw new InvalidOperationException("Product root missing reference: " + field);
        }

        private static void SavePrefab(GameObject root, string path)
        {
            if (PrefabUtility.SaveAsPrefabAsset(root, path) == null)
                throw new IOException("Could not save prefab: " + path);
        }
    }
}
