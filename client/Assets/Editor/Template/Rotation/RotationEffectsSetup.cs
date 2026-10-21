using System;
using MiniGameKit.Effects;
using Rotation.Battle;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit.Template.Editor
{
    /// <summary>Only authors effect anchors/bindings. Existing PSD artwork and layout are preserved.</summary>
    public static class RotationEffectsSetup
    {
        public const string CatalogPath = "Assets/YooAssets/DefaultPackage/UIEffect/RotationUIEffects.asset";
        private const string SettlePath = "Assets/YooAssets/DefaultPackage/UIPrefab/SettleView.prefab";
        [MenuItem("MiniGameKit/Rotation/Effects/Setup And Validate")]
        public static void Setup()
        {
            Edit(RotationBattleSetup.BattlePath, BindBattle); Edit(SettlePath, BindSettlement);
            AssetDatabase.SaveAssets(); Validate();
        }
        [MenuItem("MiniGameKit/Rotation/Effects/Validate")]
        public static void Validate()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UIEffectCatalog>(CatalogPath);
            if (catalog == null) throw new InvalidOperationException("Missing Rotation UI effects catalog.");
            catalog.Validate();
            if (catalog.Effects.Length != 6) throw new InvalidOperationException("Rotation requires six UI effects.");
            for (int id = RotationEffects.BlockExplosion; id <= RotationEffects.Hp; id++)
            {
                bool found = false;
                foreach (var entry in catalog.Effects) if (entry.id == id) found = true;
                if (!found) throw new InvalidOperationException("Rotation UI effect id missing: " + id);
            }
            AssetDatabase.LoadAssetAtPath<GameObject>(RotationBattleSetup.BattlePath).GetComponent<BattleView>().Effects.ValidateBindings();
            AssetDatabase.LoadAssetAtPath<GameObject>(SettlePath).GetComponent<SettleView>().Effects.ValidateBindings();
            Debug.Log("[Rotation.Effects] Six effects and serialized UI anchors validated.");
        }
        public static void BindBattle(GameObject root)
        {
            var view = root.GetComponent<BattleView>();
            var effect = root.GetComponent<RotationBattleEffects>() ?? root.AddComponent<RotationBattleEffects>();
            var fields = new SerializedObject(effect);
            Set(fields, "catalog", AssetDatabase.LoadAssetAtPath<UIEffectCatalog>(CatalogPath));
            Set(fields, "poolRoot", Anchor(root.transform, "EffectPool", true));
            Set(fields, "overlay", Anchor(Node(root, "Panel"), "EffectsOverlay", true));
            var source = new SerializedObject(view);
            Set(fields, "progress", source.FindProperty("progress").objectReferenceValue);
            var slider = (Slider)source.FindProperty("progress").objectReferenceValue;
            Set(fields, "progressFill", slider.fillRect.GetComponent<Image>());
            var hearts = fields.FindProperty("hearts"); var sourceHearts = source.FindProperty("hearts");
            hearts.arraySize = sourceHearts.arraySize;
            for (int i = 0; i < hearts.arraySize; i++) hearts.GetArrayElementAtIndex(i).objectReferenceValue = sourceHearts.GetArrayElementAtIndex(i).objectReferenceValue;
            fields.ApplyModifiedPropertiesWithoutUndo();
            Set(source, "effects", effect); source.ApplyModifiedPropertiesWithoutUndo();
        }
        public static void BindSettlement(GameObject root)
        {
            var effect = root.GetComponent<RotationSettlementEffects>() ?? root.AddComponent<RotationSettlementEffects>();
            var fields = new SerializedObject(effect);
            Set(fields, "successAnchor", Banner(Node(root, "SuccessPanel"), "SuccessEffect", new Vector2(938, 598), new Vector2(-3, 232)));
            Set(fields, "failAnchor", Banner(Node(root, "FailPanel"), "FailEffect", new Vector2(938, 301), new Vector2(-1.5f, 469.5f)));
            BindArtwork(fields, "successArtwork", Node(root, "SuccessPanel"));
            BindArtwork(fields, "failArtwork", Node(root, "FailPanel"));
            fields.ApplyModifiedPropertiesWithoutUndo();
            var view = new SerializedObject(root.GetComponent<SettleView>()); Set(view, "effects", effect); view.ApplyModifiedPropertiesWithoutUndo();
        }
        private static void BindArtwork(SerializedObject fields, string name, Transform panel)
        {
            int count = 0;
            for (int i = 0; i < panel.childCount; i++) if (panel.GetChild(i).name == "Icon" && panel.GetChild(i).GetComponent<Graphic>() != null) count++;
            var array = fields.FindProperty(name); array.arraySize = count; int index = 0;
            for (int i = 0; i < panel.childCount; i++)
                if (panel.GetChild(i).name == "Icon" && panel.GetChild(i).TryGetComponent<Graphic>(out var graphic)) array.GetArrayElementAtIndex(index++).objectReferenceValue = graphic;
        }
        private static RectTransform Anchor(Transform parent, string name, bool stretch)
        {
            var existing = parent.Find(name) as RectTransform;
            if (existing != null) return existing;
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.gameObject.layer = 5; rect.SetParent(parent, false);
            rect.anchorMin = stretch ? Vector2.zero : Vector2.one * .5f;
            rect.anchorMax = stretch ? Vector2.one : Vector2.one * .5f;
            rect.offsetMin = rect.offsetMax = Vector2.zero; return rect;
        }
        private static RectTransform Banner(Transform panel, string name, Vector2 size, Vector2 position)
        {
            var existing = panel.Find(name) as RectTransform;
            if (existing != null) return existing;
            var rect = Anchor(panel, name, false); rect.sizeDelta = size; rect.anchoredPosition = position; return rect;
        }
        private static Transform Node(GameObject root, string path) => root.transform.Find(path) ?? throw new InvalidOperationException("Missing effect anchor parent: " + path);
        private static void Set(SerializedObject fields, string field, UnityEngine.Object value)
        {
            if (value == null) throw new InvalidOperationException("Missing effect binding: " + field);
            fields.FindProperty(field).objectReferenceValue = value;
        }
        private static void Edit(string path, Action<GameObject> edit)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try { edit(root); PrefabUtility.SaveAsPrefabAsset(root, path); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }
}
