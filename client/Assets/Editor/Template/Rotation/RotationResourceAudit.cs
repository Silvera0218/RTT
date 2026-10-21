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
        private static readonly string[] Roots = { "Assets/YooAssets", "Assets/Resources", "Assets/Scenes" };
        private static readonly HashSet<string> Extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".prefab", ".unity", ".asset", ".mat", ".spriteatlas" };
        private static readonly string[] ViewNames =
            { "loading", "login", "main", "popup", "battle", "settle", "battleBag", "supply", "store", "storePopup", "pause" };

        public static IEnumerable<string> GetRequiredAddresses(bool excludesLogin)
        {
            var config = AssetDatabase.LoadAssetAtPath<UIConfig>("Assets/Resources/Config/UIConfig.asset");
            if (config == null) throw new InvalidOperationException("Rotation UIConfig is missing.");
            config.ValidateForStartup();
            return ViewNames.Where(name => !excludesLogin || name != "login")
                .Select(name => config.Get(new UIViewKey("rotation." + name)).Address)
                .Concat(RotationAtlasSetup.RequiredAddresses)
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
            CheckPage(errors, "LoadingView", typeof(LoadingView), new[] { "progressSlider" });
            CheckPage(errors, "LoginView", typeof(LoginView), new[] { "accountInput", "loginButton" });
            CheckPage(errors, "MainView", typeof(MainView), new[] { "continueButton", "restartButton", "restartText", "bestScoreText", "levelText", "scoreText", "levelDigits" });
            CheckPage(errors, "PopupView", typeof(PopupView), new[] { "titleText", "messageText", "primaryText", "secondaryText", "primaryButton", "secondaryButton", "closeButton" });
            CheckPage(errors, "PauseView", typeof(PauseView), new[] { "continueButton", "returnButton", "closeButton", "mask" });
            CheckPage(errors, "BattleView", typeof(BattleView), new[] { "presentation", "boardRoot", "cellTemplate", "currentPreview", "nextPreview", "totalScore", "levelScore", "goalScore", "coinCount", "dropCount", "progress", "hearts", "pauseButton", "commandButtons", "itemGroup", "bagButton", "itemSlots", "coinDisplays" });
            CheckPage(errors, "SettleView", typeof(SettleView), new[] { "successPanel", "failPanel", "nextLevelButton", "returnButton", "failReturnButton", "restartButton", "adButton", "coinCount", "reasonText", "currentScore", "historyScore", "currentLevel", "extraCount", "background", "safeArea", "coinDisplays" });
            CheckPage(errors, "BattleBagView", typeof(BattleBagView), new[] { "background", "closeButton", "quickSlots", "reserveTemplate", "scroll", "reserveList", "quickCount", "reserveCount" });
            CheckPage(errors, "SupplyView", typeof(SupplyView), new[] { "options", "confirmButton", "refreshButton", "nextButton", "coinCount", "refreshText", "adSettings", "storeButton", "coinArea", "interaction" });
            CheckPage(errors, "StoreView", typeof(StoreView), new[] { "list", "itemTemplate", "buyTab", "sellTab", "returnButton", "buyBackground", "sellBackground", "coins", "interaction" });
            CheckPage(errors, "StorePopupView", typeof(StorePopupView), new[] { "icon", "mask", "itemName", "description", "ownedCount", "cost", "buyButton", "closeButton" });
            Check(errors, "Store bindings/features", RotationStoreSetup.Validate);
            Check(errors, "Item config and bindings", RotationItemSetup.Validate);
            Check(errors, "Settlement bindings", RotationSettlementSetup.Validate);
            Check(errors, "Pause bindings", RotationPauseSetup.Validate);
            Check(errors, "MainView bindings", () => AssetDatabase.LoadAssetAtPath<GameObject>(RotationBattleSetup.MainPath).GetComponent<MainView>().ValidateBindings());
            Check(errors, "BattleView bindings", () => AssetDatabase.LoadAssetAtPath<GameObject>(RotationBattleSetup.BattlePath).GetComponent<BattleView>().ValidateBindings());
            Check(errors, "Atlas configuration/ownership", RotationAtlasSetup.Validate);
            if (RotationBuildPolicy.Selected == RotationBuildPlatform.Wechat)
                Check(errors, "WeChat release configuration", RotationWechatBuild.ValidateConfiguration);
            Check(errors, "Interaction targets and presentation", RotationBattleSetup.Validate);
            Check(errors, "Score style", () => AssetDatabase.LoadAssetAtPath<RotationScoreStyle>(RotationBattleSetup.ScoreStylePath).Validate());
            var config = AssetDatabase.LoadAssetAtPath<UIConfig>("Assets/Resources/Config/UIConfig.asset");
            var names = ViewNames;
            var pages = new[] { "LoadingView", "LoginView", "MainView", "PopupView", "BattleView", "SettleView", "BattleBagView", "SupplyView", "StoreView", "StorePopupView", "PauseView" };
            var layers = new[] { 5, 1, 1, 3, 1, 3, 3, 3, 3, 3, 3 };
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                Check(errors, "UIConfig/rotation." + names[i], () =>
                {
                    var item = config.Get(new UIViewKey("rotation." + names[index]));
                    if (item.Address != "UIPrefab/" + pages[index] || (int)item.Layer != layers[index])
                        throw new InvalidOperationException("Unexpected address or UI layer.");
                });
            }
            return errors.Distinct().ToList();
        }

        private static void CheckPage(List<string> errors, string page, Type type, string[] fields)
        {
            string path = "Assets/YooAssets/DefaultPackage/UIPrefab/" + page + ".prefab";
            Check(errors, path, () =>
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) throw new InvalidOperationException("Prefab is missing.");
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
