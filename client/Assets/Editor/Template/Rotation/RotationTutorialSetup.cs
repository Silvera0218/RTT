using System;
using Rotation;
using Rotation.Battle;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit.Template.Editor
{
    /// <summary>Creates guide controls in assets. Existing authored rectangles are preserved on rebind.</summary>
    public static class RotationTutorialSetup
    {
        private static readonly string[] HudPaths = { "Panel/TopArea/TotalScore", "Panel/TopArea/ScoreTitle", "Panel/TopArea/Score",
            "Panel/TopArea/Slider", "Panel/TopArea/HeartGroup", "Panel/LeftArea/CurBlock", "Panel/LeftArea/CurBlockBg",
            "Panel/LeftArea/NextBlock", "Panel/LeftArea/NextBlockBg", "Panel/LeftArea/BlockCountBg" };

        private static readonly (string field, string node, string sprite)[] GuideBindings = {
            ("rightGuide", "RightGuide", "tutorial_move_guide"), ("leftGuide", "LeftGuide", "tutorial_move_guide"),
            ("dropGuideA", "DropGuideA", "tutorial_action_guide"), ("dropGuideB", "DropGuideB", "tutorial_action_guide"),
            ("blockGuide", "BlockGuide", "黄色方块 拷贝 3"), ("fingerGuide", "FingerGuide", "图层 16") };

        public static void BindBattle(GameObject root)
        {
            var font = Required<TMP_Text>(root, "Panel/TopArea/Score/Aim");
            var panel = Node(root.transform, "Panel");
            var overlay = Child(panel, "Tutorial", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            overlay.SetAsLastSibling();
            var view = overlay.GetComponent<RotationTutorialView>() ?? overlay.gameObject.AddComponent<RotationTutorialView>();
            var fields = new SerializedObject(view);
            Set(fields, "stepText", Label(overlay, "Step", font, new Vector2(.5f, 1), new Vector2(0, -275), new Vector2(900, 60), 48, "第0关 · 01 / 02 · 重心与旋转", autoSize: false));
            Set(fields, "titleText", Label(overlay, "Title", font, new Vector2(.5f, 1), new Vector2(0, -355), new Vector2(900, 100), 60, "把方块放到右边", autoSize: false));
            Set(fields, "copyText", Label(overlay, "Copy", font, new Vector2(.5f, 1), new Vector2(0, -465), new Vector2(900, 140), 48, "右移一次，再点下落。看看结构会怎么转。", autoSize: false));
            var next = GuideButton(overlay, "Next", font, new Vector2(.5f, .22f), Vector2.zero, new Vector2(520, 120), "重试进入第1关", "btn_green");
            next.gameObject.SetActive(false); Set(fields, "nextButton", next);
            foreach (var binding in GuideBindings)
            {
                var node = Node(overlay, binding.node) as RectTransform;
                if (node == null) throw new InvalidOperationException("Tutorial guide rectangle missing: " + binding.node);
                var image = node.GetComponent<Image>();
                if (image == null) throw new InvalidOperationException("Tutorial guide image missing: " + binding.node);
                image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/YooAssets/DefaultPackage/UI/BattleUI/" + binding.sprite + ".png")
                    ?? throw new InvalidOperationException("Tutorial PSD sprite missing: " + binding.sprite);
                image.color = Color.white;
                foreach (var selectable in node.GetComponents<Selectable>()) UnityEngine.Object.DestroyImmediate(selectable);
                var sound = node.GetComponent<RotationButtonSound>();
                if (sound != null) UnityEngine.Object.DestroyImmediate(sound);
                image.raycastTarget = false; node.gameObject.SetActive(false);
                Set(fields, binding.field, node);
            }
            fields.FindProperty("fingerTip").vector2Value = new Vector2(.06f, .96f);
            foreach (string obsolete in new[] { "TargetMarker", "ControlMarker", "Skip", "DownGuide" })
            {
                var node = overlay.Find(obsolete);
                if (node != null) UnityEngine.Object.DestroyImmediate(node.gameObject);
            }
            var hud = fields.FindProperty("normalHud"); hud.arraySize = HudPaths.Length;
            for (int i = 0; i < HudPaths.Length; i++) hud.GetArrayElementAtIndex(i).objectReferenceValue = Node(root.transform, HudPaths[i]).gameObject;
            fields.ApplyModifiedPropertiesWithoutUndo();
            view.ValidateBindings(); overlay.gameObject.SetActive(false);
            var battle = new SerializedObject(root.GetComponent<BattleView>());
            Set(battle, "tutorial", view); battle.ApplyModifiedPropertiesWithoutUndo();
        }

        [MenuItem("MiniGameKit/Rotation/Tutorial/Validate Bindings")]
        public static void Validate()
        {
            var battle = AssetDatabase.LoadAssetAtPath<GameObject>(RotationBattleSetup.BattlePath);
            var view = Required<RotationTutorialView>(battle, "Panel/Tutorial");
            view.ValidateBindings();
            if (view.gameObject.activeSelf
                || new SerializedObject(battle.GetComponent<BattleView>()).FindProperty("tutorial").objectReferenceValue != view)
                throw new InvalidOperationException("Tutorial overlay binding or default visibility is invalid.");
            var fields = new SerializedObject(view);
            foreach (var binding in new[] { ("stepText", "Step"), ("titleText", "Title"), ("copyText", "Copy") })
                if (fields.FindProperty(binding.Item1).objectReferenceValue != Required<TMP_Text>(battle, "Panel/Tutorial/" + binding.Item2))
                    throw new InvalidOperationException("Tutorial text binding is invalid: " + binding.Item1);
            var next = Required<Button>(battle, "Panel/Tutorial/Next");
            if (fields.FindProperty("nextButton").objectReferenceValue != next || next.targetGraphic != next.GetComponent<Image>() || next.gameObject.activeSelf)
                throw new InvalidOperationException("Tutorial completion retry binding is invalid.");
            foreach (var binding in GuideBindings)
                if (fields.FindProperty(binding.field).objectReferenceValue != Node(view.transform, binding.node)
                    || Node(view.transform, binding.node).gameObject.activeSelf
                    || Required<Image>(battle, "Panel/Tutorial/" + binding.node).sprite?.name != binding.sprite)
                    throw new InvalidOperationException("Tutorial guide binding or default visibility is invalid: " + binding.field);
            foreach (string obsolete in new[] { "TargetMarker", "ControlMarker", "Skip", "DownGuide" })
                if (view.transform.Find(obsolete) != null) throw new InvalidOperationException("Obsolete tutorial node: " + obsolete);
            var hud = fields.FindProperty("normalHud");
            if (hud.arraySize != HudPaths.Length) throw new InvalidOperationException("Tutorial HUD bindings are invalid.");
            for (int i = 0; i < HudPaths.Length; i++)
                if (hud.GetArrayElementAtIndex(i).objectReferenceValue != Node(battle.transform, HudPaths[i]).gameObject)
                    throw new InvalidOperationException("Tutorial HUD binding is invalid: " + HudPaths[i]);
            foreach (var graphic in view.GetComponentsInChildren<Graphic>(true))
                if (graphic.raycastTarget && graphic != next.targetGraphic)
                    throw new InvalidOperationException("Tutorial decoration intercepts board input: " + graphic.name);
        }

        private static RectTransform Child(Transform parent, string name, Vector2 min, Vector2 max, Vector2 position, Vector2 size)
        {
            var node = parent.Find(name) as RectTransform;
            if (node != null) return node;
            node = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            node.gameObject.layer = 5; node.SetParent(parent, false);
            node.anchorMin = min; node.anchorMax = max; node.anchoredPosition = position; node.sizeDelta = size;
            return node;
        }
        private static TMP_Text Label(Transform parent, string name, TMP_Text source, Vector2 anchor, Vector2 position, Vector2 size, float fontSize, string copy, bool autoSize = true)
        {
            var node = Child(parent, name, anchor, anchor, position, size);
            var text = node.GetComponent<TMP_Text>() ?? node.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = source.font; text.fontSharedMaterial = source.font.material;
            text.fontSize = fontSize; text.enableAutoSizing = autoSize;
            text.fontSizeMin = autoSize ? fontSize * .75f : fontSize; text.fontSizeMax = fontSize;
            text.alignment = TextAlignmentOptions.Center; text.color = Color.white; text.raycastTarget = false; text.text = copy;
            return text;
        }
        private static Button GuideButton(Transform parent, string name, TMP_Text source, Vector2 anchor, Vector2 position, Vector2 size, string copy, string sprite)
        {
            var node = Child(parent, name, anchor, anchor, position, size);
            var image = node.GetComponent<Image>() ?? node.gameObject.AddComponent<Image>();
            image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/YooAssets/DefaultPackage/UI/CommonUI/" + sprite + ".png")
                ?? throw new InvalidOperationException("Tutorial button sprite missing: " + sprite);
            image.color = Color.white; image.raycastTarget = true;
            var button = node.GetComponent<Button>() ?? node.gameObject.AddComponent<Button>();
            button.targetGraphic = image; button.navigation = new Navigation { mode = Navigation.Mode.None };
            Label(node, "Text", source, new Vector2(.5f, .5f), Vector2.zero, size - new Vector2(32, 12), 34, copy);
            return button;
        }
        private static Transform Node(Transform root, string path) => root.Find(path) ?? throw new InvalidOperationException("Tutorial prefab node missing: " + path);
        private static T Required<T>(GameObject root, string path) where T : Component
            => Node(root.transform, path).GetComponent<T>() ?? throw new InvalidOperationException("Tutorial prefab component missing: " + path);
        private static void Set(SerializedObject fields, string name, UnityEngine.Object value) => fields.FindProperty(name).objectReferenceValue = value;
    }
}
