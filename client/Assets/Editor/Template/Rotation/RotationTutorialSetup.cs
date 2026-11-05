using System;
using Rotation;
using Rotation.Battle;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit.Template.Editor
{
    /// <summary>Existing tutorials use serialized references. Creation is a separate, explicit editor action.</summary>
    public static class RotationTutorialSetup
    {
        private static readonly string[] HudPaths = { "Panel/TopArea/TotalScore", "Panel/TopArea/ScoreTitle", "Panel/TopArea/Score",
            "Panel/TopArea/Slider", "Panel/TopArea/HeartGroup", "Panel/LeftArea/CurBlock", "Panel/LeftArea/CurBlockBg",
            "Panel/LeftArea/NextBlock", "Panel/LeftArea/NextBlockBg", "Panel/LeftArea/BlockCountBg" };

        private static readonly (string field, string node, string sprite)[] GuideBindings = {
            ("dropGuideA", "DropGuideA", "tutorial_action_guide"),
            ("blockGuide", "BlockGuide", "黄色方块 拷贝 3"), ("fingerGuide", "FingerGuide", "图层 16") };

        public static void BindBattle(GameObject root)
        {
            ValidateExisting(root, false);
        }

        [MenuItem("MiniGameKit/Rotation/Tutorial/Create Initial UI")]
        public static void CreateInitialUI()
        {
            var root = PrefabUtility.LoadPrefabContents(RotationBattleSetup.BattlePath);
            try
            {
                var battleView = root.GetComponent<BattleView>();
                if (battleView == null) throw new InvalidOperationException("BattleView component is missing; cannot create tutorial UI.");
                var fields = new SerializedObject(battleView);
                if (fields.FindProperty("tutorial").objectReferenceValue != null
                    || root.GetComponentsInChildren<RotationTutorialView>(true).Length != 0
                    || Node(root.transform, "Panel").Find("Tutorial") != null)
                    throw new InvalidOperationException("Tutorial UI already exists. Repair its serialized references in the Inspector; initial creation will not replace it.");
                GenerateInitialUI(root);
                ValidateExisting(root, true);
                if (PrefabUtility.SaveAsPrefabAsset(root, RotationBattleSetup.BattlePath) == null)
                    throw new InvalidOperationException("Failed to save the generated tutorial prefab.");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static void GenerateInitialUI(GameObject root)
        {
            var font = Required<TMP_Text>(root, "Panel/TopArea/Score/Aim");
            var panel = Node(root.transform, "Panel");
            var overlay = Child(panel, "Tutorial", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            overlay.SetAsLastSibling();
            var view = overlay.GetComponent<RotationTutorialView>() ?? overlay.gameObject.AddComponent<RotationTutorialView>();
            var fields = new SerializedObject(view);
            Set(fields, "stepText", Label(overlay, "Step", font, new Vector2(.5f, 1), new Vector2(0, -275), new Vector2(900, 60), 48, "第0关 · 01 / 02 · 重心与旋转", autoSize: false));
            Set(fields, "titleText", Label(overlay, "Title", font, new Vector2(.5f, 1), new Vector2(0, -355), new Vector2(900, 100), 60, "把方块放到右边", autoSize: false));
            Set(fields, "copyText", Label(overlay, "Tip", font, new Vector2(.5f, 1), new Vector2(0, -465), new Vector2(900, 140), 48, "右移一次，再点下落。看看结构会怎么转。", autoSize: false));
            var next = GuideButton(overlay, "Next", font, new Vector2(.5f, .22f), Vector2.zero, new Vector2(520, 120), "重试进入第1关", "btn_green");
            next.gameObject.SetActive(false); Set(fields, "nextButton", next);
            foreach (var binding in GuideBindings)
            {
                var node = Child(overlay, binding.node, Vector2.one * .5f, Vector2.one * .5f,
                    Vector2.zero, Vector2.one * (binding.field == "fingerGuide" ? 192 : 204));
                var image = node.gameObject.AddComponent<Image>();
                image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/YooAssets/DefaultPackage/UI/BattleUI/" + binding.sprite + ".png")
                    ?? throw new InvalidOperationException("Tutorial PSD sprite missing: " + binding.sprite);
                image.color = Color.white;
                image.raycastTarget = false; node.gameObject.SetActive(false);
                Set(fields, binding.field, node);
            }
            fields.FindProperty("fingerTip").vector2Value = new Vector2(.06f, .96f);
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
            ValidateExisting(battle, true);
        }

        private static void ValidateExisting(GameObject root, bool checkDefaultVisibility)
        {
            if (root == null || root.GetComponent<BattleView>() == null)
                throw new InvalidOperationException("BattleView prefab or component is missing.");
            var battle = new SerializedObject(root.GetComponent<BattleView>());
            var view = Reference<RotationTutorialView>(battle, "tutorial", root.transform);
            var fields = new SerializedObject(view);
            var boundNodes = new System.Collections.Generic.HashSet<Transform>();
            foreach (var name in new[] { "stepText", "titleText", "copyText" })
                if (!boundNodes.Add(Reference<TMP_Text>(fields, name, view.transform).transform))
                    throw new InvalidOperationException("Tutorial fields must reference distinct nodes: " + name);
            var next = Reference<Button>(fields, "nextButton", view.transform);
            if (next.targetGraphic == null || next.targetGraphic != next.GetComponent<Image>() || !boundNodes.Add(next.transform))
                throw new InvalidOperationException("Tutorial completion retry binding is invalid.");
            foreach (var binding in GuideBindings)
            {
                var guide = Reference<RectTransform>(fields, binding.field, view.transform);
                if (!boundNodes.Add(guide)) throw new InvalidOperationException("Tutorial fields must reference distinct nodes: " + binding.field);
                var image = guide.GetComponent<Image>();
                if (image == null || image.sprite == null || image.raycastTarget || guide.GetComponent<Selectable>() != null)
                    throw new InvalidOperationException("Tutorial guide requires a non-interactive Image with a sprite: " + binding.field);
                if (checkDefaultVisibility && guide.gameObject.activeSelf)
                    throw new InvalidOperationException("Tutorial guide must be hidden by default: " + binding.field);
            }
            var hud = fields.FindProperty("normalHud");
            if (hud.arraySize == 0) throw new InvalidOperationException("Tutorial normalHud references are missing.");
            for (int i = 0; i < hud.arraySize; i++)
            {
                var target = hud.GetArrayElementAtIndex(i).objectReferenceValue as GameObject;
                if (target == null || target == root || !target.transform.IsChildOf(root.transform)
                    || target.transform.IsChildOf(view.transform) || view.transform.IsChildOf(target.transform))
                    throw new InvalidOperationException("Tutorial normalHud[" + i + "] must reference a HUD node in this prefab outside the tutorial hierarchy.");
            }
            view.ValidateBindings();
            if (checkDefaultVisibility && (view.gameObject.activeSelf || next.gameObject.activeSelf))
                throw new InvalidOperationException("Tutorial overlay and retry button must be hidden by default.");
            foreach (var graphic in view.GetComponentsInChildren<Graphic>(true))
                if (graphic.raycastTarget && graphic != next.targetGraphic)
                    throw new InvalidOperationException("Tutorial decoration intercepts board input: " + graphic.name);
        }

        private static T Reference<T>(SerializedObject fields, string name, Transform owner) where T : Component
        {
            var value = fields.FindProperty(name)?.objectReferenceValue as T;
            if (value == null || value.transform == owner || !value.transform.IsChildOf(owner))
                throw new InvalidOperationException(fields.targetObject.GetType().Name + "." + name
                    + " is missing or outside its owner hierarchy. Assign the existing component in the Inspector; no node was created.");
            return value;
        }

        private static RectTransform Child(Transform parent, string name, Vector2 min, Vector2 max, Vector2 position, Vector2 size)
        {
            var node = parent.Find(name) as RectTransform;
            if (node != null) throw new InvalidOperationException("Initial tutorial creation found an existing node: " + name);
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
