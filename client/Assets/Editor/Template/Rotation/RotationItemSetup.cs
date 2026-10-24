using System;
using System.IO;
using System.Linq;
using MiniGameKit.Ads;
using MiniGameKit.Data;
using Rotation.Battle;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit.Template.Editor
{
    /// <summary>Repeatable asset authoring after PSD regeneration. Never runs as a runtime repair.</summary>
    public static class RotationItemSetup
    {
        public const string SupplyPath = "Assets/YooAssets/DefaultPackage/UIPrefab/SupplyView.prefab";
        [Serializable] private sealed class Rows<T> { public T[] rows; }

        [MenuItem("MiniGameKit/Rotation/Items/Rebind Prefabs")]
        public static void Rebind()
        {
            Edit(RotationBattleSetup.BattlePath, BindBattle);
            Edit(SupplyPath, BindSupply);
            AssetDatabase.SaveAssets(); Validate();
        }
        public static void BindBattle(GameObject root)
        {
            RotationBattleSetup.BindLayoutCommands(root);
            BindBattleItems(root, "Panel/RightArea/ItemGroupA");
            BindRewardFeedback(root);
        }
        private static void BindBattleItems(GameObject root, string group)
        {
            var template = Node(root, group + "/Item");
            for (int i = 2; i <= 3; i++) if (root.transform.Find(group + "/Item" + i) == null)
            { var copy = UnityEngine.Object.Instantiate(template.gameObject, template.parent, false); copy.name = "Item" + i; }
            var slots = new RotationItemSlot[3];
            for (int i = 0; i < 3; i++)
            {
                string path = group + "/Item" + (i == 0 ? "" : (i + 1).ToString());
                foreach (var graphic in Node(root, path).GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
                slots[i] = Slot(root, path, "Icon", "Text", null, graphic: "Bg");
                BindBattleUsage(root, path, slots[i]);
            }
            var fields = new SerializedObject(Get<BattleView>(root, ""));
            Set(fields, "itemGroup", Node(root, group).gameObject);
            Array(fields, "itemSlots", slots); fields.ApplyModifiedPropertiesWithoutUndo();
            // Both fast drop layouts share the authored inventory.
            Node(root, group).gameObject.SetActive(false);
        }
        private static void BindBattleUsage(GameObject root, string path, RotationItemSlot slot)
        {
            Node(root, path + "/Bg").SetAsFirstSibling();
            Node(root, path + "/Icon").SetSiblingIndex(1);
            Node(root, path + "/TextBg").SetSiblingIndex(2);
            Node(root, path + "/Text").SetSiblingIndex(3);
            Rect(root, path + "/Icon", 0, 36, 126, 126);
            var label = Get<TMP_Text>(root, path + "/Text");
            label.enableAutoSizing = false; label.fontSize = 40; label.fontStyle = FontStyles.Bold;
            var fields = new SerializedObject(slot);
            var free = Badge(root, path, "FreeBadge", "item_free_badge", 21, -19.151f, 92);
            Set(fields, "freeBadge", free);
            Set(fields, "adBadge", Badge(root, path, "AdBadge", "item_ad_badge", 3, -20.151f, 118));
            var countNode = free.transform.Find("Count");
            if (countNode == null)
            {
                var created = new GameObject("Count", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
                created.layer = 5; created.transform.SetParent(free.transform, false); countNode = created.transform;
            }
            var count = Ensure<TextMeshProUGUI>(countNode);
            count.font = label.font; count.fontSharedMaterial = label.fontSharedMaterial;
            count.text = "1"; count.color = new Color32(43, 89, 0, 255); count.fontStyle = FontStyles.Bold;
            count.enableAutoSizing = true; count.fontSize = 32; count.fontSizeMin = 12; count.fontSizeMax = 32;
            count.alignment = TextAlignmentOptions.Center; count.enableWordWrapping = false; count.raycastTarget = false;
            Rect(root, path + "/FreeBadge/Count", 0, 0, 72, 37);
            Set(fields, "count", count);
            fields.ApplyModifiedPropertiesWithoutUndo();
        }
        private static void BindRewardFeedback(GameObject root)
        {
            var overlay = RewardRect(Node(root, "Panel"), "ItemRewardOverlay", true);
            overlay.SetAsLastSibling();
            var particles = RewardRect(overlay, "Particles", true);
            var graphic = Ensure<RotationScoreParticleGraphic>(particles);
            graphic.raycastTarget = false; graphic.maskable = false;
            var iconRect = RewardRect(overlay, "FlyingIcon", false);
            var icon = Ensure<Image>(iconRect); icon.raycastTarget = false; icon.preserveAspect = true;
            iconRect.sizeDelta = Vector2.one * 180; icon.gameObject.SetActive(false);
            var reward = Ensure<RotationItemRewardFeedback>(root.transform);
            var fields = new SerializedObject(reward);
            Set(fields, "overlay", overlay); Set(fields, "particleGraphic", graphic); Set(fields, "icon", icon);
            fields.ApplyModifiedPropertiesWithoutUndo();
            var view = new SerializedObject(Get<BattleView>(root, ""));
            Set(view, "itemReward", reward); view.ApplyModifiedPropertiesWithoutUndo();
        }
        private static RectTransform RewardRect(Transform parent, string name, bool stretch)
        {
            var rect = parent.Find(name) as RectTransform;
            if (rect == null)
            {
                rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
                rect.gameObject.layer = 5; rect.SetParent(parent, false);
            }
            rect.anchorMin = stretch ? Vector2.zero : Vector2.one * .5f;
            rect.anchorMax = stretch ? Vector2.one : Vector2.one * .5f;
            rect.pivot = Vector2.one * .5f; rect.anchoredPosition = rect.sizeDelta = Vector2.zero;
            return rect;
        }
        private static GameObject Badge(GameObject root, string path, string name, string sprite, float x, float y, float width)
        {
            var parent = Node(root, path);
            var node = parent.Find(name);
            if (node == null)
            {
                var created = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                created.transform.SetParent(parent, false); node = created.transform;
            }
            var image = Ensure<Image>(node);
            image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/YooAssets/DefaultPackage/UI/BattleUI/" + sprite + ".png")
                ?? throw new InvalidOperationException("Missing battle item badge: " + sprite);
            image.color = Color.white; image.raycastTarget = false; image.preserveAspect = true;
            Rect(root, path + "/" + name, x, y, width, 41);
            node.SetAsLastSibling(); node.gameObject.SetActive(false);
            return node.gameObject;
        }
        private static void BindSupply(GameObject root)
        {
            foreach (var graphic in root.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            Stretch((RectTransform)Node(root, "Panel")); var blocker = Get<Image>(root, "Panel"); blocker.color = Color.clear; blocker.raycastTarget = true;
            Rect(root, "Panel/Title", 0, 1000, 420, 90); Rect(root, "Panel/TitleBg", 0, 1050, 1080, 293);
            // 顶栏跟随安全区顶部；在 1080x2480 设计尺寸下保留原有位置。
            foreach (string path in new[] { "Panel/Title", "Panel/TitleBg" })
            {
                var rect = (RectTransform)Node(root, path);
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
                rect.anchoredPosition -= new Vector2(0f, 1240f);
            }
            var slots = new RotationItemSlot[3];
            for (int i = 0; i < 3; i++)
            {
                string path = "Panel/Item" + (i + 1); Rect(root, path, 0, 560 - 410 * i, 920, 347);
                Rect(root, path + "/Name", 120, 75, 580, 55); Rect(root, path + "/Des", 120, -25, 562, 121);
                slots[i] = Slot(root, path, "Icon", "Name", null, "Des", "Bg", "SelectBg", "NewTag");
                Node(root, path + "/SelectBg").gameObject.SetActive(false); Node(root, path + "/NewTag").gameObject.SetActive(false);
            }
            Rect(root, "Panel/ConfirmBtn", 0, -720, 924, 128); Rect(root, "Panel/GotoBtn", 0, -720, 924, 128); Rect(root, "Panel/AdBtn", 0, -880, 924, 128);
            foreach (string path in new[] { "Panel/ConfirmBtn/Text", "Panel/GotoBtn/Text", "Panel/AdBtn/Text" }) Rect(root, path, 0, 0, 650, 70);
            Get<TMP_Text>(root, "Panel/ConfirmBtn/Text").text = "确认领取"; Get<TMP_Text>(root, "Panel/GotoBtn/Text").text = "前往下一关";
            Node(root, "Panel/GotoBtn").gameObject.SetActive(false);
            var fields = new SerializedObject(Ensure<SupplyView>(root.transform)); Array(fields, "options", slots);
            Set(fields, "confirmButton", Button(root, "Panel/ConfirmBtn")); Set(fields, "refreshButton", Button(root, "Panel/AdBtn")); Set(fields, "nextButton", Button(root, "Panel/GotoBtn"));
            Set(fields, "refreshText", Get<TMP_Text>(root, "Panel/AdBtn/Text"));
            Set(fields, "adSettings", AssetDatabase.LoadAssetAtPath<RewardedAdSettings>("Assets/Resources/Config/RewardedAdSettings.asset")); fields.ApplyModifiedPropertiesWithoutUndo();
            HideItemIcons(root);
        }
        [MenuItem("MiniGameKit/Rotation/Items/Validate Bindings")]
        public static void Validate()
        {
            Get<SupplyView>(AssetDatabase.LoadAssetAtPath<GameObject>(SupplyPath), "").ValidateBindings();
            var ordinary = JsonUtility.FromJson<Rows<global::ItemConfigCfg>>("{\"rows\":" + File.ReadAllText("Assets/YooAssets/DefaultPackage/Config/Json/ItemCfgs.json") + "}").rows;
            var special = JsonUtility.FromJson<Rows<global::SpecialBlockConfigCfg>>("{\"rows\":" + File.ReadAllText("Assets/YooAssets/DefaultPackage/Config/Json/SpecialBlockCfgs.json") + "}").rows;
            var catalog = new RotationItemCatalog(ordinary, special); catalog.ValidateComplete();
            var sourceNames = AssetDatabase.FindAssets("t:Sprite", new[] { "Assets/YooAssets/DefaultPackage/UI/Item" })
                .Select(AssetDatabase.GUIDToAssetPath).SelectMany(AssetDatabase.LoadAllAssetsAtPath).OfType<Sprite>().Select(s => s.name).ToArray();
            foreach (var item in catalog.All) if (!sourceNames.Contains(item.SpriteName)) throw new InvalidOperationException("Missing configured item sprite: " + item.SpriteName);
        }
        public static void HideItemIcons(GameObject root)
        {
            foreach (var slot in root.GetComponentsInChildren<RotationItemSlot>(true))
            {
                var icon = new SerializedObject(slot).FindProperty("icon").objectReferenceValue as Image;
                if (icon != null) { icon.enabled = false; icon.sprite = null; }
            }
        }
        private static RotationItemSlot Slot(GameObject root, string path, string icon, string name, string count, string description = null, string graphic = null, string selected = null, string newTag = null)
        {
            var slot = Ensure<RotationItemSlot>(Node(root, path)); var fields = new SerializedObject(slot);
            Set(fields, "icon", Get<Image>(root, path + "/" + icon)); Set(fields, "itemName", Get<TMP_Text>(root, path + "/" + name));
            fields.FindProperty("count").objectReferenceValue = count == null ? null : Get<TMP_Text>(root, path + "/" + count);
            fields.FindProperty("description").objectReferenceValue = description == null ? null : Get<TMP_Text>(root, path + "/" + description);
            fields.FindProperty("button").objectReferenceValue = graphic == null ? null : Button(root, path, path + "/" + graphic);
            fields.FindProperty("selected").objectReferenceValue = selected == null ? null : Node(root, path + "/" + selected).gameObject;
            fields.FindProperty("newTag").objectReferenceValue = newTag == null ? null : Node(root, path + "/" + newTag).gameObject;
            fields.ApplyModifiedPropertiesWithoutUndo(); Get<Image>(root, path + "/" + icon).preserveAspect = true;
            foreach (string label in new[] { name, count, description }.Where(s => s != null))
            { var text = Get<TMP_Text>(root, path + "/" + label); text.enableAutoSizing = true; text.fontSizeMin = 16; text.fontSizeMax = 40; }
            return slot;
        }
        private static void Rect(GameObject root, string path, float x, float y, float w, float h)
        { var rect = (RectTransform)Node(root, path); rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f); rect.anchoredPosition = new Vector2(x, y); rect.sizeDelta = new Vector2(w, h); }
        private static void Stretch(RectTransform rect) { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
        private static string Relative(GameObject root, Transform node) => AnimationUtility.CalculateTransformPath(node, root.transform);
        private static T Ensure<T>(Transform node) where T : Component => node.GetComponent<T>() ?? node.gameObject.AddComponent<T>();
        private static T Get<T>(GameObject root, string path) where T : Component => Node(root, path).GetComponent<T>() ?? throw new InvalidOperationException("Missing component: " + path + "/" + typeof(T).Name);
        private static Transform Node(GameObject root, string path) => root == null ? throw new InvalidOperationException("Missing prefab")
            : (path == "" ? root.transform : root.transform.Find(path)) ?? throw new InvalidOperationException("Missing item node: " + path);
        private static Button Button(GameObject root, string path, string graphic = null)
        { var button = Ensure<Button>(Node(root, path)); button.targetGraphic = Get<Image>(root, graphic ?? path); button.targetGraphic.raycastTarget = true; button.navigation = new Navigation { mode = Navigation.Mode.None }; return button; }
        private static void Set(SerializedObject fields, string name, UnityEngine.Object value)
        { if (value == null) throw new InvalidOperationException("Missing item binding: " + name); fields.FindProperty(name).objectReferenceValue = value; }
        private static void Array<T>(SerializedObject fields, string name, T[] values) where T : UnityEngine.Object
        { var array = fields.FindProperty(name); array.arraySize = values.Length; for (int i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = values[i]; }
        private static void Edit(string path, Action<GameObject> edit)
        { var root = PrefabUtility.LoadPrefabContents(path); try { edit(root); PrefabUtility.SaveAsPrefabAsset(root, path); } finally { PrefabUtility.UnloadPrefabContents(root); } }
    }
}
