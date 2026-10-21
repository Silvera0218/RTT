using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MiniGameKit.UI;
using Rotation;
using Rotation.Battle;
using UnityEditor;
using UnityEngine;

namespace MiniGameKit.Template.Editor
{
    /// <summary>Read-only project resource checks. The menu reports all errors; builds reject invalid assets.</summary>
    public static class RotationResourceAudit
    {
        public const string LoadingPrefabPath = "Assets/Resources/Prefabs/LoadingView.prefab";
        private static readonly string[] Roots = { "Assets/YooAssets", "Assets/Resources", "Assets/Scenes" };
        private static readonly HashSet<string> Extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".prefab", ".unity", ".asset", ".mat", ".spriteatlas" };
        private static readonly string[] ViewNames =
            { "loading", "login", "main", "popup", "battle", "settle", "battleBag", "supply", "store", "storePopup", "pause", "setting" };

        public static IEnumerable<string> GetRequiredAddresses(bool excludesLogin)
        {
            var config = AssetDatabase.LoadAssetAtPath<UIConfig>("Assets/Resources/Config/UIConfig.asset");
            if (config == null) throw new InvalidOperationException("Rotation UIConfig is missing.");
            config.ValidateForStartup();
            return ViewNames.Where(name => !excludesLogin || name != "login")
                .Select(name => config.Get(new UIViewKey("rotation." + name)))
                .Where(item => !item.IsBuiltIn).Select(item => item.Address)
                .Concat(RotationAtlasSetup.RequiredAddresses)
                .Concat(Enum.GetValues(typeof(RotationSound)).Cast<RotationSound>().Select(RotationAudioService.Address))
                .Concat(new[] { TemplateYooAssetBuild.Settings.MainSceneAddress, "Config/ConstCfgs",
                    "Config/ItemCfgs", "Config/SpecialBlockCfgs", "Config/RotationLevelCfgs" }).ToArray();
        }

        [MenuItem("MiniGameKit/Rotation/Audit Resources")]
        public static void Run()
        {
            var errors = Collect();
            foreach (string error in errors) Debug.LogError("[Rotation.ResourceAudit] " + error);
            try { TemplateYooAssetBuild.Settings.ValidateForRemoteStartup(); }
            catch (Exception error) { Debug.LogWarning("[Rotation.ResourceAudit] Remote resource configuration: " + error.Message); }
            Debug.Log("[Rotation.ResourceAudit] Complete: " + errors.Count + " error(s). No assets changed or packed.");
        }

        public static void ValidateForBuild()
        {
            var errors = Collect();
            if (errors.Count > 0) throw new InvalidOperationException("Resource audit failed:\n" + string.Join("\n", errors));
        }

        private static List<string> Collect()
        {
            var errors = new List<string>();
            foreach (string path in AssetDatabase.GetAllAssetPaths().Where(path => Roots.Any(root => path.StartsWith(root + "/", StringComparison.Ordinal))
                         && Extensions.Contains(Path.GetExtension(path))))
            {
                Check(errors, path, () =>
                {
                    string text = File.ReadAllText(path);
                    if (!text.StartsWith("%YAML", StringComparison.Ordinal)) return;
                    foreach (string guid in Regex.Matches(text, @"guid: ([0-9a-fA-F]{32})").Cast<Match>().Select(match => match.Groups[1].Value).Distinct())
                        if (!guid.StartsWith("0000000000000000", StringComparison.Ordinal) && string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(guid)))
                            errors.Add(path + ": unresolved GUID " + guid);
                });
            }
            CheckPage(errors, "LoadingView", typeof(LoadingView), new[] { "progressSlider", "failurePanel", "failureText", "retryButton", "editAccountButton" });
            Check(errors, "Built-in startup Loading", ValidateStartupLoading);
            CheckPage(errors, "LoginView", typeof(LoginView), new[] { "accountInput", "loginButton" });
            CheckPage(errors, "MainView", typeof(MainView), new[] { "continueButton", "restartButton", "settingButton", "restartText", "bestScoreText", "levelText", "scoreText", "levelDigits" });
            CheckPage(errors, "SettingView", typeof(SettingView), new[] { "soundButton", "planAButton", "planBButton", "confirmButton", "closeButton", "soundSlider", "percentText", "soundOn", "soundOff", "planAImage", "planBImage", "mask" });
            CheckPage(errors, "PopupView", typeof(PopupView), new[] { "titleText", "messageText", "primaryText", "secondaryText", "primaryButton", "secondaryButton", "closeButton" });
            CheckPage(errors, "PauseView", typeof(PauseView), new[] { "continueButton", "returnButton", "closeButton", "mask" });
            CheckPage(errors, "BattleView", typeof(BattleView), new[] { "presentation", "boardRoot", "cellTemplate", "currentPreview", "nextPreview", "totalScore", "levelScore", "goalScore", "coinCount", "dropCount", "progress", "hearts", "pauseButton", "layoutA.root", "layoutA.commandButtons", "layoutA.itemGroup", "layoutA.bagButton", "layoutA.itemSlots", "layoutB.root", "layoutB.commandButtons", "layoutB.itemGroup", "layoutB.bagButton", "layoutB.itemSlots", "coinDisplays" });
            CheckPage(errors, "SettleView", typeof(SettleView), new[] { "successPanel", "failPanel", "nextLevelButton", "returnButton", "failReturnButton", "restartButton", "adButton", "coinCount", "reasonText", "currentScore", "historyScore", "currentLevel", "extraCount", "background", "safeArea", "coinDisplays" });
            CheckPage(errors, "BattleBagView", typeof(BattleBagView), new[] { "background", "closeButton", "quickSlots", "reserveTemplate", "scroll", "reserveList", "quickCount", "reserveCount" });
            CheckPage(errors, "SupplyView", typeof(SupplyView), new[] { "options", "confirmButton", "refreshButton", "nextButton", "coinCount", "refreshText", "adSettings", "storeButton", "coinArea", "interaction" });
            CheckPage(errors, "StoreView", typeof(StoreView), new[] { "list", "itemTemplate", "buyTab", "sellTab", "returnButton", "buyBackground", "sellBackground", "coins", "interaction" });
            CheckPage(errors, "StorePopupView", typeof(StorePopupView), new[] { "icon", "mask", "itemName", "description", "ownedCount", "cost", "buyButton", "closeButton" });
            Check(errors, "Store bindings/features", RotationStoreSetup.Validate);
            Check(errors, "Item config and bindings", RotationItemSetup.Validate);
            Check(errors, "Settlement bindings", RotationSettlementSetup.Validate);
            Check(errors, "Audio resources and score feedback", RotationAudioSetup.Validate);
            Check(errors, "Pause bindings", RotationPauseSetup.Validate);
            Check(errors, "Setting bindings", RotationSettingSetup.Validate);
            Check(errors, "MainView bindings", () => AssetDatabase.LoadAssetAtPath<GameObject>(RotationBattleSetup.MainPath).GetComponent<MainView>().ValidateBindings());
            Check(errors, "BattleView bindings", () => AssetDatabase.LoadAssetAtPath<GameObject>(RotationBattleSetup.BattlePath).GetComponent<BattleView>().ValidateBindings());
            Check(errors, "Atlas configuration/ownership", RotationAtlasSetup.Validate);
            if (RotationBuildPolicy.Selected == RotationBuildPlatform.Wechat)
                Check(errors, "WeChat release configuration", RotationWechatBuild.ValidateConfiguration);
            Check(errors, "Interaction targets and presentation", RotationBattleSetup.Validate);
            Check(errors, "Score style", () => AssetDatabase.LoadAssetAtPath<RotationScoreStyle>(RotationBattleSetup.ScoreStylePath).Validate());
            var config = AssetDatabase.LoadAssetAtPath<UIConfig>("Assets/Resources/Config/UIConfig.asset");
            var names = ViewNames;
            var pages = new[] { "LoadingView", "LoginView", "MainView", "PopupView", "BattleView", "SettleView", "BattleBagView", "SupplyView", "StoreView", "StorePopupView", "PauseView", "SettingView" };
            var layers = new[] { 5, 1, 1, 3, 1, 3, 3, 3, 3, 3, 3, 3 };
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                Check(errors, "UIConfig/rotation." + names[i], () =>
                {
                    var item = config.Get(new UIViewKey("rotation." + names[index]));
                    if (item.Address != "UIPrefab/" + pages[index] || (int)item.Layer != layers[index]
                        || item.IsBuiltIn != (names[index] == "loading"))
                        throw new InvalidOperationException("Unexpected address or UI layer.");
                });
            }
            return errors.Distinct().ToList();
        }

        public static void ValidateNoRemoteStartupLoading(IEnumerable<string> paths)
        {
            foreach (string path in paths)
                foreach (string dependency in AssetDatabase.GetDependencies(path, true))
                    if (dependency == LoadingPrefabPath || dependency.StartsWith("Assets/Resources/UI/Loading", StringComparison.Ordinal))
                        throw new InvalidOperationException("Built-in Loading must not also be included in a remote bundle: " + path + " -> " + dependency);
        }

        private static void ValidateStartupLoading()
        {
            const string appPath = "Assets/Resources/Prefabs/AppRoot.prefab";
            GameObject app = PrefabUtility.LoadPrefabContents(appPath);
            try
            {
                var entry = app.GetComponent<RotationApplicationRoot>();
                var serialized = new SerializedObject(entry);
                var view = serialized.FindProperty("startupLoadingView").objectReferenceValue as LoadingView;
                var uiRoot = serialized.FindProperty("uiRoot").objectReferenceValue as UIRoot;
                var camera = serialized.FindProperty("mainCamera").objectReferenceValue as Camera;
                if (view == null || uiRoot == null || camera == null)
                    throw new InvalidOperationException("AppRoot startup infrastructure is missing.");
                view.ValidateStartupBindings();
                if (!view.gameObject.activeSelf || view.transform.parent != uiRoot.GetLayer(UILayer.Top)
                    || app.GetComponentsInChildren<LoadingView>(true).Length != 1)
                    throw new InvalidOperationException("AppRoot requires exactly one active LoadingView on Top.");
                if (AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromOriginalSource(view)) != LoadingPrefabPath)
                    throw new InvalidOperationException("AppRoot must reference the canonical built-in Loading prefab.");
                if (camera.clearFlags != CameraClearFlags.SolidColor)
                    throw new InvalidOperationException("Startup camera must clear to a solid color.");
                var failure = new SerializedObject(view).FindProperty("failurePanel").objectReferenceValue as GameObject;
                if (failure.activeSelf) throw new InvalidOperationException("Loading failure panel must be hidden by default.");
                var cover = view.GetComponent<UnityEngine.UI.Image>();
                if (cover == null || cover.color.a != 1f || !cover.raycastTarget)
                    throw new InvalidOperationException("Loading requires an opaque full-screen input cover.");
                foreach (var image in view.GetComponentsInChildren<UnityEngine.UI.Image>(true))
                    if (image.sprite != null && !AssetDatabase.GetAssetPath(image.sprite).StartsWith("Assets/Resources/UI/Loading/", StringComparison.Ordinal))
                        throw new InvalidOperationException("Loading image must be built in: " + image.name);
            }
            finally { PrefabUtility.UnloadPrefabContents(app); }
            if (!AssetDatabase.GetDependencies(appPath, true).Contains(LoadingPrefabPath))
                throw new InvalidOperationException("Loading must be included by the startup AppRoot dependency graph.");
            if (AssetDatabase.LoadAssetAtPath<GameObject>("Assets/YooAssets/DefaultPackage/UIPrefab/LoadingView.prefab") != null
                || AssetDatabase.IsValidFolder("Assets/YooAssets/DefaultPackage/UI/Loading"))
                throw new InvalidOperationException("Remove the remote Loading copy; startup uses the built-in instance.");
        }

        private static void CheckPage(List<string> errors, string page, Type type, string[] fields)
        {
            string path = page == "LoadingView" ? LoadingPrefabPath : "Assets/YooAssets/DefaultPackage/UIPrefab/" + page + ".prefab";
            Check(errors, path, () =>
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) throw new InvalidOperationException("Prefab is missing.");
                var safeArea = prefab.GetComponent<UISafeAreaAdapter>();
                if (safeArea == null) throw new InvalidOperationException("Missing root UISafeAreaAdapter.");
                safeArea.ValidateBindings();
                var safeTargets = new SerializedObject(safeArea).FindProperty("targets");
                string[] expectedTargets = page == "LoadingView" ? new[] { "SafeContent", "FailurePanel/SafeContent" }
                    : page == "SettleView" ? new[] { "SuccessPanel", "FailPanel" } : new[] { "Panel" };
                if (safeTargets.arraySize != expectedTargets.Length)
                    throw new InvalidOperationException("Unexpected safe-area target count.");
                for (int i = 0; i < safeTargets.arraySize; i++)
                {
                    var target = safeTargets.GetArrayElementAtIndex(i);
                    if (target.FindPropertyRelative("target").objectReferenceValue != prefab.transform.Find(expectedTargets[i]))
                        throw new InvalidOperationException("Wrong safe-area content target: " + expectedTargets[i]);
                    if (!target.FindPropertyRelative("avoidMenuButton").boolValue)
                        throw new InvalidOperationException("Safe-area target must avoid the mini-game capsule: " + i);
                    Vector2 min = page == "BattleBagView" ? new Vector2(0.5f, 0.5f) : Vector2.zero;
                    Vector2 max = page == "BattleBagView" ? new Vector2(0.5f, 0.5f) : Vector2.one;
                    if (target.FindPropertyRelative("safeAnchorMin").vector2Value != min
                        || target.FindPropertyRelative("safeAnchorMax").vector2Value != max)
                        throw new InvalidOperationException("Wrong safe-area influence anchors: " + i);
                }
                foreach (var component in prefab.GetComponentsInChildren<Component>(true))
                    if (component == null) errors.Add(path + ": missing component script.");
                var view = prefab.GetComponent(type);
                if (view == null) throw new InvalidOperationException("Missing root component " + type.Name);
                var serialized = new SerializedObject(view);
                foreach (string field in fields)
                {
                    var property = serialized.FindProperty(field);
                    if (property == null) { errors.Add(path + "/" + field + ": field not found."); continue; }
                    if (property.isArray)
                    {
                        if (property.arraySize == 0) errors.Add(path + "/" + field + ": empty array.");
                        for (int i = 0; i < property.arraySize; i++)
                            if (property.GetArrayElementAtIndex(i).objectReferenceValue == null) errors.Add(path + "/" + field + "[" + i + "]: missing reference.");
                    }
                    else if (property.objectReferenceValue == null) errors.Add(path + "/" + field + ": missing reference.");
                }
            });
        }
        private static void Check(List<string> errors, string context, Action check)
        {
            try { check(); } catch (Exception error) { errors.Add(context + ": " + error.Message); }
        }
    }
}
