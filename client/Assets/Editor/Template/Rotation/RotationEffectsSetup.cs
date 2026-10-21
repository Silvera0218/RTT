using System;
using MiniGameKit.Effects;
using MiniGameKit.Animation.Spine;
using Rotation.Battle;
using Spine.Unity;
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
            RebuildSettlementPrefabs();
            Edit(RotationBattleSetup.BattlePath, BindBattle); Edit(SettlePath, BindSettlement);
            AssetDatabase.SaveAssets(); Validate();
        }
        [MenuItem("MiniGameKit/Rotation/Effects/Rebuild Settlement Effects")]
        public static void RebuildSettlementEffects()
        {
            RebuildSettlementPrefabs(); Edit(SettlePath, BindSettlement);
            AssetDatabase.SaveAssets(); Validate();
        }
        private static void RebuildSettlementPrefabs()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UIEffectCatalog>(CatalogPath);
            if (catalog == null) throw new InvalidOperationException("Missing Rotation UI effects catalog.");
            RebuildSettlementEffect(catalog, RotationEffects.Success, "Success", "tgcg", UIEffectPlayback.EnterLoop);
            RebuildSettlementEffect(catalog, RotationEffects.Fail, "Fail", "tgsb", UIEffectPlayback.Hold);
            EditorUtility.SetDirty(catalog);
        }
        private static void RebuildSettlementEffect(UIEffectCatalog catalog, int id, string folder, string stem, UIEffectPlayback playback)
        {
            string prefix = "Assets/YooAssets/DefaultPackage/UIEffect/" + folder + "/";
            var dataAsset = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(prefix + stem + "_SkeletonData.asset");
            var atlas = AssetDatabase.LoadAssetAtPath<SpineAtlasAsset>(prefix + stem + "_Atlas.asset");
            var sourceMaterial = AssetDatabase.LoadAssetAtPath<Material>(prefix + stem + "_Material.mat");
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + stem + ".png");
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + stem + ".json");
            var atlasText = AssetDatabase.LoadAssetAtPath<TextAsset>(prefix + stem + ".atlas.txt");
            if (dataAsset == null || atlas == null || sourceMaterial == null || texture == null || json == null || atlasText == null)
                throw new InvalidOperationException("Settlement Spine export is incomplete: " + prefix);
            bool straight = sourceMaterial.HasProperty("_StraightAlphaInput") && sourceMaterial.GetFloat("_StraightAlphaInput") > .5f;
            var importer = (TextureImporter)AssetImporter.GetAtPath(prefix + stem + ".png");
            importer.npotScale = TextureImporterNPOTScale.None; importer.wrapMode = TextureWrapMode.Clamp;
            importer.alphaIsTransparency = straight; importer.mipmapEnabled = false;
            importer.SaveAndReimport();
            sourceMaterial.mainTexture = texture; EditorUtility.SetDirty(sourceMaterial);
            atlas.atlasFile = atlasText; atlas.materials = new[] { sourceMaterial }; atlas.Clear(); EditorUtility.SetDirty(atlas);
            dataAsset.skeletonJSON = json; dataAsset.atlasAssets = new AtlasAssetBase[] { atlas }; dataAsset.Clear(); EditorUtility.SetDirty(dataAsset);
            var data = dataAsset.GetSkeletonData(false);
            if (data == null || data.FindAnimation("animation") == null || playback == UIEffectPlayback.EnterLoop && data.FindAnimation("animation2") == null)
                throw new InvalidOperationException("Settlement animation cannot be parsed. Check the export/version: " + prefix);
            string materialPath = prefix + folder + "UI.mat";
            var template = AssetDatabase.LoadAssetAtPath<Material>("Assets/Spine/Runtime/spine-unity/Materials/SkeletonGraphicDefault.mat");
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null) { material = new Material(template) { name = folder + "UI" }; AssetDatabase.CreateAsset(material, materialPath); }
            material.shader = template.shader; material.SetFloat("_StraightAlphaInput", straight ? 1 : 0);
            if (straight) material.EnableKeyword("_STRAIGHT_ALPHA_INPUT"); else material.DisableKeyword("_STRAIGHT_ALPHA_INPUT");
            EditorUtility.SetDirty(material);
            string prefabPath = prefix + folder + ".prefab";
            bool existing = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null;
            var root = existing ? PrefabUtility.LoadPrefabContents(prefabPath) : new GameObject(folder, typeof(RectTransform), typeof(SpineUIEffect));
            try
            {
                root.layer = 5;
                var adapter = root.GetComponent<SpineUIEffect>() ?? root.AddComponent<SpineUIEffect>();
                var node = root.transform.Find("Graphic") as RectTransform;
                if (node == null)
                {
                    node = new GameObject("Graphic", typeof(RectTransform), typeof(CanvasRenderer), typeof(SkeletonGraphic)).GetComponent<RectTransform>();
                    node.SetParent(root.transform, false);
                }
                node.gameObject.layer = 5;
                var graphic = node.GetComponent<SkeletonGraphic>() ?? node.gameObject.AddComponent<SkeletonGraphic>();
                graphic.skeletonDataAsset = dataAsset; graphic.material = material; graphic.raycastTarget = false;
                graphic.freeze = true; graphic.unscaledTime = true;
                var fields = new SerializedObject(adapter); Set(fields, "graphic", graphic);
                fields.FindProperty("referenceSize").vector2Value = new Vector2(data.Width, data.Height) * dataAsset.scale;
                fields.FindProperty("referenceCenter").vector2Value = new Vector2(data.X + data.Width * .5f, data.Y + data.Height * .5f) * dataAsset.scale;
                fields.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally { if (existing) PrefabUtility.UnloadPrefabContents(root); else UnityEngine.Object.DestroyImmediate(root); }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath).GetComponent<SpineUIEffect>();
            foreach (var entry in catalog.Effects) if (entry.id == id)
            {
                entry.prefab = prefab; entry.animation = "animation"; entry.loopAnimation = playback == UIEffectPlayback.EnterLoop ? "animation2" : string.Empty;
                entry.playback = playback; return;
            }
            throw new InvalidOperationException("Missing settlement effect id: " + id);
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
            CalibrateHpEffectLayout();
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
            RotationAudioSetup.Bind(root);
        }
        [MenuItem("MiniGameKit/Rotation/Effects/Rebuild HP Effect Layout")]
        public static void CalibrateHpEffectLayout()
        {
            const string path = "Assets/YooAssets/DefaultPackage/UIEffect/Hp/Hp.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var adapter = root.GetComponent<SpineUIEffect>();
                if (adapter == null) throw new InvalidOperationException("HP effect requires SpineUIEffect.");
                var fields = new SerializedObject(adapter);
                var graphic = fields.FindProperty("graphic").objectReferenceValue as SkeletonGraphic;
                if (graphic == null || graphic.skeletonDataAsset == null) throw new InvalidOperationException("HP effect requires its serialized SkeletonGraphic.");
                var data = graphic.skeletonDataAsset.GetSkeletonData(false);
                if (data == null || data.FindAnimation("animation") == null) throw new InvalidOperationException("HP effect animation cannot be parsed.");
                var skeleton = new global::Spine.Skeleton(data);
                var state = new global::Spine.AnimationState(graphic.skeletonDataAsset.GetAnimationStateData());
                state.SetAnimation(0, "animation", false); state.Apply(skeleton); skeleton.UpdateWorldTransform();
                var slot = skeleton.FindSlot("xin01_00000");
                var heart = slot?.Attachment as global::Spine.RegionAttachment;
                if (heart == null) throw new InvalidOperationException("HP effect must provide the first-frame heart slot xin01_00000.");
                // Exported skeleton bounds include an invisible context plate and particle travel.
                // The trimmed first-frame region still includes a large blue glow. Its green/orange
                // heart body occupies pixel rect (27,32)-(125,113) in the 165x155 atlas region.
                // Align that body, rather than the glow, to the existing life icon.
                var vertices = new float[8]; heart.ComputeWorldVertices(slot.Bone, vertices, 0, 2);
                Vector2 min = new Vector2(vertices[0], vertices[1]), max = min;
                for (int i = 2; i < vertices.Length; i += 2)
                { min = Vector2.Min(min, new Vector2(vertices[i], vertices[i + 1])); max = Vector2.Max(max, new Vector2(vertices[i], vertices[i + 1])); }
                Vector2 regionSize = max - min;
                Vector2 bodyMin = min + new Vector2(regionSize.x * (27f / 165f), regionSize.y * (42f / 155f));
                Vector2 bodyMax = min + new Vector2(regionSize.x * (125f / 165f), regionSize.y * (123f / 155f));
                fields.FindProperty("referenceSize").vector2Value = bodyMax - bodyMin;
                fields.FindProperty("referenceCenter").vector2Value = (bodyMin + bodyMax) * .5f;
                fields.ApplyModifiedPropertiesWithoutUndo(); PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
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
