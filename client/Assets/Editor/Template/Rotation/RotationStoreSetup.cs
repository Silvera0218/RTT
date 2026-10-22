using System;
using MiniGameKit.UI.Controls;
using Rotation;
using Rotation.Battle;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit.Template.Editor
{
    public static class RotationStoreSetup
    {
        public const string StorePath = "Assets/YooAssets/DefaultPackage/UIPrefab/StoreView.prefab";
        public const string PopupPath = "Assets/YooAssets/DefaultPackage/UIPrefab/StorePopupView.prefab";
        public const string FeaturesPath = "Assets/Resources/Config/RotationFeatureSettings.asset";
        [MenuItem("MiniGameKit/Rotation/商店与金币设置")]
        public static void OpenSettings()
        {
            var asset = AssetDatabase.LoadAssetAtPath<RotationFeatureSettings>(FeaturesPath);
            if (asset == null) throw new InvalidOperationException("Missing RotationFeatureSettings asset.");
            Selection.activeObject = asset; EditorGUIUtility.PingObject(asset);
        }
        [MenuItem("MiniGameKit/Rotation/Store/Rebind Prefabs")]
        public static void Rebind()
        {
            Edit(StorePath, BindStore); Edit(PopupPath, BindPopup); Edit(RotationItemSetup.SupplyPath, BindSupply);
            Edit(RotationBattleSetup.BattlePath, BindBattleCurrency); Edit(RotationSettlementSetup.Path, BindSettleCurrency);
            foreach (string path in new[] { RotationBattleSetup.BattlePath, RotationItemSetup.BagPath, RotationItemSetup.SupplyPath })
                Edit(path, HideItemIcons);
            AssetDatabase.SaveAssets(); Validate();
        }
        private static void BindStore(GameObject root)
        {
            var loop = Get<LoopScrollView>(root, "Panel/ScrollView");
            var template = Node(root, "Panel/ScrollView/Item"); Ensure<TemplateRootCell>(template);
            var item = Ensure<RotationStoreItem>(template); var cell = new SerializedObject(item);
            Set(cell, "icon", Get<Image>(root, "Panel/ScrollView/Item/ItemIcon")); Set(cell, "itemName", Get<TMP_Text>(root, "Panel/ScrollView/Item/Name"));
            Set(cell, "price", Get<TMP_Text>(root, "Panel/ScrollView/Item/Price")); Set(cell, "ownedCount", Get<TMP_Text>(root, "Panel/ScrollView/Item/HasCount"));
            foreach (var graphic in template.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            Set(cell, "button", Button(root, "Panel/ScrollView/Item")); cell.ApplyModifiedPropertiesWithoutUndo(); template.gameObject.SetActive(false);
            HideIcon(Get<Image>(root, "Panel/ScrollView/Item/ItemIcon"));
            var list = new SerializedObject(loop); Set(list, "configuredScrollRect", Get<ScrollRect>(root, "Panel/ScrollView"));
            Set(list, "configuredContent", Node(root, "Panel/ScrollView/Viewport/Content")); Set(list, "itemTemplate", template); list.ApplyModifiedPropertiesWithoutUndo();
            var fields = new SerializedObject(Ensure<StoreView>(root.transform)); Set(fields, "list", loop); Set(fields, "itemTemplate", item);
            Set(fields, "buyTab", Button(root, "Panel/BuyBtn")); Set(fields, "sellTab", Button(root, "Panel/SaleBtn")); Set(fields, "returnButton", Button(root, "Panel/ReturnBtn"));
            Set(fields, "buyBackground", Get<Image>(root, "Panel/BuyBtn")); Set(fields, "sellBackground", Get<Image>(root, "Panel/SaleBtn"));
            Set(fields, "coins", Get<TMP_Text>(root, "Panel/CoinArea/Text")); Set(fields, "interaction", Ensure<CanvasGroup>(root.transform)); fields.ApplyModifiedPropertiesWithoutUndo();
            Node(root, "Panel/ItemTitle").gameObject.SetActive(false); Node(root, "Panel/BlockTitle").gameObject.SetActive(false);
            var background = Get<Image>(root, "Bg"); Stretch(background.rectTransform); background.raycastTarget = true;
            Get<Image>(root, "Panel/ScrollView").raycastTarget = Get<Image>(root, "Panel/ScrollView/Viewport").raycastTarget = true;
            foreach (string name in new[] { "Name", "Price", "HasCount" }) AutoSize(Get<TMP_Text>(root, "Panel/ScrollView/Item/" + name));
        }
        private static void BindPopup(GameObject root)
        {
            foreach (var graphic in root.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            var fields = new SerializedObject(Ensure<StorePopupView>(root.transform));
            var icon = Get<Image>(root, "Panel/Icon"); HideIcon(icon); Set(fields, "icon", icon);
            var mask = Get<Image>(root, "Mask"); Stretch(mask.rectTransform); mask.raycastTarget = true; Set(fields, "mask", mask);
            Set(fields, "itemName", Get<TMP_Text>(root, "Panel/Name")); Set(fields, "description", Get<TMP_Text>(root, "Panel/Des"));
            Set(fields, "ownedCount", Get<TMP_Text>(root, "Panel/HasCount")); Set(fields, "cost", Get<TMP_Text>(root, "Panel/Cost"));
            Set(fields, "buyButton", Button(root, "Panel/BuyBtn")); Set(fields, "closeButton", Button(root, "Panel/CloseBtn")); fields.ApplyModifiedPropertiesWithoutUndo();
            foreach (string path in new[] { "Panel/Name", "Panel/Des", "Panel/Cost", "Panel/HasCount" }) AutoSize(Get<TMP_Text>(root, path));
        }
        public static void BindSupply(GameObject root)
        {
            var fields = new SerializedObject(Get<SupplyView>(root, "")); Set(fields, "storeButton", Button(root, "Panel/StoreBtn"));
            Set(fields, "coinArea", Node(root, "Panel/CoinBg").gameObject); Set(fields, "interaction", Ensure<CanvasGroup>(root.transform)); fields.ApplyModifiedPropertiesWithoutUndo();
            HideItemIcons(root);
        }
        public static void BindBattleCurrency(GameObject root) { if (root.transform.Find("Panel/TopArea/CointCount") != null) Currency(root, Get<BattleView>(root, ""), "Panel/TopArea/CoinIcon", "Panel/TopArea/CointCount"); }
        public static void BindSettleCurrency(GameObject root) => Currency(root, Get<SettleView>(root, ""), "SuccessPanel/CoinIcon", "SuccessPanel/CoinCount", "SuccessPanel/Text");
        private static void Currency(GameObject root, Component view, params string[] paths)
        {
            var fields = new SerializedObject(view); var array = fields.FindProperty("coinDisplays"); array.arraySize = paths.Length;
            for (int i = 0; i < paths.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = Node(root, paths[i]).gameObject;
            fields.ApplyModifiedPropertiesWithoutUndo();
        }
        public static void HideItemIcons(GameObject root)
        {
            foreach (var slot in root.GetComponentsInChildren<RotationItemSlot>(true))
            { var icon = new SerializedObject(slot).FindProperty("icon").objectReferenceValue as Image; if (icon == null) throw new InvalidOperationException("Missing item icon."); HideIcon(icon); }
        }
        private static void HideIcon(Image image) { image.enabled = false; image.sprite = null; }
        [MenuItem("MiniGameKit/Rotation/Store/Validate Bindings")]
        public static void Validate()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(StorePath); Get<StoreView>(root, "").ValidateBindings();
            Get<StorePopupView>(AssetDatabase.LoadAssetAtPath<GameObject>(PopupPath), "").ValidateBindings();
            var content = Node(root, "Panel/ScrollView/Viewport/Content");
            if (content.GetComponent<LayoutGroup>() != null || content.GetComponent<ContentSizeFitter>() != null) throw new InvalidOperationException("Store LoopScrollView must own content layout.");
            var fields = new SerializedObject(Get<LoopScrollView>(root, "Panel/ScrollView"));
            if (fields.FindProperty("itemTemplate").objectReferenceValue != Node(root, "Panel/ScrollView/Item")
                || fields.FindProperty("configuredContent").objectReferenceValue != content) throw new InvalidOperationException("Store loop template/content mismatch.");
            if (AssetDatabase.LoadAssetAtPath<RotationFeatureSettings>(FeaturesPath) == null) throw new InvalidOperationException("Feature settings must be included in Resources.");
        }
        private static void AutoSize(TMP_Text text) { text.enableAutoSizing = true; text.fontSizeMin = 14; text.fontSizeMax = text.fontSize; }
        private static void Stretch(RectTransform rect) { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
        private static T Ensure<T>(Transform node) where T : Component => node.GetComponent<T>() ?? node.gameObject.AddComponent<T>();
        private static T Get<T>(GameObject root, string path) where T : Component => Node(root, path).GetComponent<T>() ?? throw new InvalidOperationException("Missing store component: " + path);
        private static Transform Node(GameObject root, string path) => root == null ? throw new InvalidOperationException("Missing store prefab.")
            : (path == "" ? root.transform : root.transform.Find(path)) ?? throw new InvalidOperationException("Missing store node: " + path);
        private static Button Button(GameObject root, string path)
        { var button = Ensure<Button>(Node(root, path)); button.targetGraphic = Get<Image>(root, path); button.targetGraphic.raycastTarget = true; button.navigation = new Navigation { mode = Navigation.Mode.None }; return button; }
        private static void Set(SerializedObject fields, string name, UnityEngine.Object value)
        { if (value == null) throw new InvalidOperationException("Missing store binding: " + name); fields.FindProperty(name).objectReferenceValue = value; }
        private static void Edit(string path, Action<GameObject> edit)
        { var root = PrefabUtility.LoadPrefabContents(path); try { edit(root); PrefabUtility.SaveAsPrefabAsset(root, path); } finally { PrefabUtility.UnloadPrefabContents(root); } }
    }
}
