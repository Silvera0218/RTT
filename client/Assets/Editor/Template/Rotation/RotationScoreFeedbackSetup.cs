using System;
using System.IO;
using MiniGameKit.Editor.UI;
using Rotation.Battle;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit.Template.Editor
{
    /// <summary>Authors only score feedback nodes; never rebuilds the hand-authored battle layout.</summary>
    public static class RotationScoreFeedbackSetup
    {
        private const string ArtRoot = "Assets/YooAssets/DefaultPackage/UI/Float/";
        [MenuItem("MiniGameKit/Rotation/Score Feedback/Setup And Validate")]
        public static void Setup()
        {
            var root = PrefabUtility.LoadPrefabContents(RotationBattleSetup.BattlePath);
            try { Bind(root); PrefabUtility.SaveAsPrefabAsset(root, RotationBattleSetup.BattlePath); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            DirectorySpriteAtlasService.Rebuild(new[] { new DirectorySpriteAtlasRequest(ArtRoot.TrimEnd('/'),
                "Assets/YooAssets/DefaultPackage/UI/Sprites/Float.spriteatlas", false, false, 4, false, false, true,
                FilterMode.Bilinear, "WebGL", true, 2048, false, path => true,
                TextureImporterFormat.ASTC_4x4, TextureImporterCompression.Compressed) });
            AssetDatabase.SaveAssets(); Validate();
        }
        [MenuItem("MiniGameKit/Rotation/Score Feedback/Validate")]
        public static void Validate()
        {
            foreach (string file in Directory.GetFiles(ArtRoot, "*", SearchOption.TopDirectoryOnly))
                foreach (char c in Path.GetFileName(file)) if (c > 127) throw new InvalidOperationException("Float filenames must be ASCII: " + file);
            if (Directory.GetFiles(ArtRoot, "*.png").Length != 39) throw new InvalidOperationException("Float requires 39 source PNGs.");
            var battle = AssetDatabase.LoadAssetAtPath<GameObject>(RotationBattleSetup.BattlePath);
            var feedback = battle.GetComponent<RotationScoreFeedback>();
            feedback.ValidateBindings();
            var fields = new SerializedObject(feedback);
            var layer = fields.FindProperty("overlay").objectReferenceValue as RectTransform;
            var effectLayer = new SerializedObject(battle.GetComponent<RotationBattleEffects>()).FindProperty("overlay").objectReferenceValue as RectTransform;
            var boardLayer = new SerializedObject(battle.GetComponent<BattleView>()).FindProperty("boardRoot").objectReferenceValue as RectTransform;
            var popup = fields.FindProperty("popup").objectReferenceValue as RotationScorePopup;
            var hudLayer = battle.transform.Find("Panel/TopArea");
            if (layer == effectLayer || layer.parent != effectLayer.parent || layer.parent != boardLayer.parent
                || layer.GetSiblingIndex() <= effectLayer.GetSiblingIndex() || layer.GetSiblingIndex() <= boardLayer.GetSiblingIndex()
                || hudLayer == null || hudLayer.parent != layer.parent || layer.GetSiblingIndex() <= hudLayer.GetSiblingIndex()
                || popup.transform.parent != layer || popup.transform.GetSiblingIndex() != layer.childCount - 1)
                throw new InvalidOperationException("Score feedback must render above the board, battle effects and score HUD, with its popup above particles.");
            Debug.Log("[Rotation.ScoreFeedback] Art names, fixed glyph slots and serialized feedback bindings validated.");
        }
        public static void Bind(GameObject root)
        {
            var view = new SerializedObject(root.GetComponent<BattleView>());
            var effects = new SerializedObject(root.GetComponent<RotationBattleEffects>());
            var overlay = effects.FindProperty("overlay").objectReferenceValue as RectTransform;
            if (overlay == null) throw new InvalidOperationException("Bind battle effect anchors before score feedback.");
            var old = overlay.Find("ScoreParticleTemplate");
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            // Keep all score visuals in a later sibling branch. Effects may append/reorder pooled
            // children at any time without ever drawing over the popup or its number glyphs.
            var scoreOverlay = Rect(overlay.parent, "ScoreOverlay", Vector2.zero, Vector2.one, Vector2.one * .5f);
            scoreOverlay.SetAsLastSibling();
            MoveLegacy(overlay, scoreOverlay, "ScoreParticles"); MoveLegacy(overlay, scoreOverlay, "ScorePopup");
            var meshNode = Rect(scoreOverlay, "ScoreParticles", Vector2.zero, Vector2.one, Vector2.one * .5f);
            var mesh = Component<RotationScoreParticleGraphic>(meshNode);
            mesh.raycastTarget = false; mesh.maskable = false;
            var popupRoot = Rect(scoreOverlay, "ScorePopup", Vector2.one * .5f, Vector2.one * .5f, new Vector2(.5f, 0));
            var popup = Component<RotationScorePopup>(popupRoot); var popupGroup = Group(popupRoot);
            var impact = Rect(popupRoot, "Impact", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(.5f, .15f));
            var title = Picture(impact, "Title", new Vector2(.5f, 1), new Vector2(.5f, 1));
            var fields = new SerializedObject(popup);
            Set(fields, "root", popupRoot); Set(fields, "impact", impact); Set(fields, "group", popupGroup);
            Set(fields, "impactGroup", Group(impact)); Set(fields, "title", title);
            Number(fields.FindProperty("total"), impact, "Total", new Vector2(.5f, 1), Vector2.one * .5f);
            var tags = fields.FindProperty("tags"); tags.arraySize = 6;
            for (int i = 0; i < 6; i++)
            {
                var tag = Rect(popupRoot, "Tag" + i, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, .5f));
                var entry = tags.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("root").objectReferenceValue = tag;
                entry.FindPropertyRelative("group").objectReferenceValue = Group(tag);
                entry.FindPropertyRelative("label").objectReferenceValue = Picture(tag, "Label", new Vector2(0, .5f), new Vector2(0, .5f));
                Number(entry.FindPropertyRelative("number"), tag, "Number", new Vector2(0, .5f), new Vector2(0, .5f));
            }
            Sprites(fields, "titles", new[] { "title_perfect", "title_double_clear", "title_triple_clear", "title_blast_clear", "title_glass_mirror", "title_block_clear", "title_fallback_clear" });
            Sprites(fields, "labels", new[] { "label_base", "label_color", "label_diamond", "label_heavy", "label_blast", "label_combo_2", "label_combo_3" });
            Digits(fields, "scoreDigits", "score"); Digits(fields, "bonusDigits", "bonus");
            fields.ApplyModifiedPropertiesWithoutUndo();
            var feedback = root.GetComponent<RotationScoreFeedback>() ?? root.AddComponent<RotationScoreFeedback>();
            var bindings = new SerializedObject(feedback);
            Set(bindings, "particleGraphic", mesh); Set(bindings, "popup", popup); Set(bindings, "overlay", scoreOverlay);
            Set(bindings, "progress", view.FindProperty("progress").objectReferenceValue);
            Set(bindings, "progressFill", effects.FindProperty("progressFill").objectReferenceValue);
            Set(bindings, "hudBottom", ((Slider)view.FindProperty("progress").objectReferenceValue).transform);
            Set(bindings, "inventoryRail", ((GameObject)view.FindProperty("itemGroup").objectReferenceValue).transform);
            bindings.ApplyModifiedPropertiesWithoutUndo();
            Set(view, "scoreFeedback", feedback); view.ApplyModifiedPropertiesWithoutUndo();
            popupRoot.gameObject.SetActive(false); feedback.ValidateBindings();
        }
        private static void MoveLegacy(Transform source, Transform destination, string name)
        {
            var existing = source.Find(name);
            if (existing != null && destination.Find(name) == null) existing.SetParent(destination, false);
        }
        private static void Number(SerializedProperty property, Transform parent, string name, Vector2 anchor, Vector2 pivot)
        {
            var rect = Rect(parent, name, anchor, anchor, pivot);
            property.FindPropertyRelative("root").objectReferenceValue = rect;
            var slots = property.FindPropertyRelative("glyphs"); slots.arraySize = 11;
            for (int i = 0; i < 11; i++)
                slots.GetArrayElementAtIndex(i).objectReferenceValue = Picture(rect, "Glyph" + i, new Vector2(0, .5f), new Vector2(0, .5f));
        }
        private static void Digits(SerializedObject fields, string name, string prefix)
        {
            var names = new string[11];
            for (int i = 0; i < 10; i++) names[i] = prefix + "_digit_" + i;
            names[10] = prefix + "_plus"; Sprites(fields, name, names);
        }
        private static void Sprites(SerializedObject fields, string name, string[] names)
        {
            var array = fields.FindProperty(name); array.arraySize = names.Length;
            for (int i = 0; i < names.Length; i++)
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtRoot + names[i] + ".png");
                if (sprite == null) throw new InvalidOperationException("Missing Float art: " + names[i]);
                array.GetArrayElementAtIndex(i).objectReferenceValue = sprite;
            }
        }
        private static T Component<T>(RectTransform node) where T : Component => node.GetComponent<T>() ?? node.gameObject.AddComponent<T>();
        private static CanvasGroup Group(RectTransform node)
        { var group = Component<CanvasGroup>(node); group.blocksRaycasts = group.interactable = false; return group; }
        private static Image Picture(Transform parent, string name, Vector2 anchor, Vector2 pivot)
        {
            var image = Component<Image>(Rect(parent, name, anchor, anchor, pivot));
            image.raycastTarget = false; image.maskable = false; image.preserveAspect = true; return image;
        }
        private static RectTransform Rect(Transform parent, string name, Vector2 min, Vector2 max, Vector2 pivot)
        {
            var rect = parent.Find(name) as RectTransform;
            if (rect == null) { rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); rect.SetParent(parent, false); }
            rect.gameObject.layer = 5; rect.anchorMin = min; rect.anchorMax = max; rect.pivot = pivot;
            rect.anchoredPosition = rect.sizeDelta = Vector2.zero; return rect;
        }
        private static void Set(SerializedObject fields, string name, UnityEngine.Object value)
        { if (value == null) throw new InvalidOperationException("Missing score feedback binding: " + name); fields.FindProperty(name).objectReferenceValue = value; }
    }
}
