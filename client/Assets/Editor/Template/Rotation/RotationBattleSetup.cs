using System;
using System.Linq;
using System.IO;
using Rotation;
using Rotation.Battle;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit.Template.Editor
{
    /// <summary>Asset-side PSD binding. Runtime pages require these references and never repair themselves.</summary>
    public static class RotationBattleSetup
    {
        public const string BattlePath = "Assets/YooAssets/DefaultPackage/UIPrefab/BattleView.prefab";
        public const string MainPath = "Assets/YooAssets/DefaultPackage/UIPrefab/MainView.prefab";
        public const string PresentationPath = "Assets/YooAssets/DefaultPackage/Input/RotationBattlePresentation.asset";
        public const string ScoreStylePath = "Assets/YooAssets/DefaultPackage/Input/RotationScoreStyle.asset";
        private static readonly string[] ButtonPaths = { "Panel/DownArea/LeftBtn", "Panel/DownArea/RightBtn", "Panel/RightArea/RotateBtn" };
        private static readonly RotationBattleCommand[] ButtonCommands = {
            RotationBattleCommand.Left, RotationBattleCommand.Right, RotationBattleCommand.Rotate };
        [Serializable] private sealed class ConstRows { public global::ConstCfg[] rows; }

        [MenuItem("MiniGameKit/Rotation/Battle/Rebind Prefabs")]
        public static void Rebind()
        {
            Edit(BattlePath, root =>
            {
                var view = root.GetComponent<BattleView>() ?? root.AddComponent<BattleView>();
                var panel = Node(root, "Panel");
                var board = panel.Find("BoardRoot") as RectTransform;
                if (board == null)
                {
                    board = new GameObject("BoardRoot", typeof(RectTransform)).GetComponent<RectTransform>();
                    board.gameObject.layer = 5; board.SetParent(panel, false); board.SetAsFirstSibling();
                    board.anchorMin = new Vector2(.18f, .15f); board.anchorMax = new Vector2(.82f, .78f);
                    board.offsetMin = board.offsetMax = Vector2.zero;
                }
                var templateNode = root.transform.Find("CellTemplate");
                var template = templateNode?.GetComponent<RotationCellImage>();
                if (template == null)
                {
                    if (templateNode == null)
                    {
                        templateNode = new GameObject("CellTemplate", typeof(RectTransform), typeof(CanvasRenderer)).transform;
                        templateNode.gameObject.layer = 5; templateNode.SetParent(root.transform, false);
                    }
                    var old = templateNode.GetComponent<Image>();
                    var material = old != null ? old.material : null; var color = old != null ? old.color : Color.white;
                    if (old != null) UnityEngine.Object.DestroyImmediate(old);
                    template = templateNode.gameObject.AddComponent<RotationCellImage>();
                    template.material = material; template.color = color;
                }
                template.raycastTarget = false; template.gameObject.SetActive(false);
                var fields = new SerializedObject(view);
                var presentation = AssetDatabase.LoadAssetAtPath<RotationBattlePresentation>(PresentationPath);
                if (presentation == null) throw new InvalidOperationException("Battle presentation asset is missing.");
                var visualFields = new SerializedObject(presentation);
                Set(visualFields, "axisSprite", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/YooAssets/DefaultPackage/UI/Block/sq_center.png"));
                Set(visualFields, "pivotSprite", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/YooAssets/DefaultPackage/UI/Block/sq_gear.png"));
                Set(visualFields, "pivotInnerSprite", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/YooAssets/DefaultPackage/UI/Block/sq_gear_inner.png"));
                Set(visualFields, "waterSprite", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/YooAssets/DefaultPackage/UI/Block/sq_water.png"));
                Set(visualFields, "ghostSprite", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/YooAssets/DefaultPackage/UI/Block/sq_trans.png"));
                Set(visualFields, "outlineSprite", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/YooAssets/DefaultPackage/UI/Block/sq_line.png"));
                visualFields.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(presentation);
                Set(fields, "presentation", presentation);
                Set(fields, "boardRoot", board); Set(fields, "cellTemplate", template);
                Set(fields, "currentPreview", Node(root, "Panel/LeftArea/CurBlock"));
                Set(fields, "nextPreview", Node(root, "Panel/LeftArea/NextBlock"));
                Set(fields, "totalScore", Get<TMP_Text>(root, "Panel/TopArea/TotalScore"));
                Set(fields, "levelScore", Get<TMP_Text>(root, "Panel/TopArea/Score/Cur"));
                Set(fields, "goalScore", Get<TMP_Text>(root, "Panel/TopArea/Score/Aim"));
                Set(fields, "dropCount", Get<TMP_Text>(root, "Panel/LeftArea/BlockCountBg/BlockCount"));
                ConfigureScoreProgressPresentation(root);
                var slider = Get<Slider>(root, "Panel/TopArea/Slider"); Set(fields, "progress", slider);
                var hearts = Node(root, "Panel/TopArea/HeartGroup").GetComponentsInChildren<Image>(true);
                // The original PSD heart overlaps the group and is not controlled by the life counter.
                var legacyHeart = root.transform.Find("Panel/TopArea/Heart");
                if (legacyHeart != null) UnityEngine.Object.DestroyImmediate(legacyHeart.gameObject);
                SetArray(fields, "hearts", hearts);
                Set(fields, "pauseButton", Button(root, "Panel/TopArea/PauseBtn"));
                fields.ApplyModifiedPropertiesWithoutUndo();
                RotationItemSetup.BindBattle(root);
                RotationItemSetup.HideItemIcons(root);
                ApplyScoreStyle(Get<TMP_Text>(root, "Panel/TopArea/TotalScore"));
                Get<Graphic>(root, "Bg").raycastTarget = false;
                RotationEffectsSetup.BindBattle(root);
                RotationTutorialSetup.BindBattle(root);
                view.ValidateBindings();
            });
            Edit(MainPath, root =>
            {
                var view = Get<MainView>(root, ""); var fields = new SerializedObject(view);
                Set(fields, "continueButton", Button(root, "Panel/Btn"));
                Set(fields, "restartButton", Button(root, "Panel/RestartBtn"));
                Set(fields, "settingButton", Button(root, "Panel/SettingBtn"));
                Set(fields, "avatarImage", Get<Image>(root, "Panel/HeadIcon"));
                Set(fields, "avatarTarget", Get<RectTransform>(root, "Panel/HeadBg"));
                Set(fields, "profileName", Get<TMP_Text>(root, "Panel/ProfileName"));
                Set(fields, "restartText", Get<TMP_Text>(root, "Panel/RestartBtn/Text"));
                Set(fields, "bestScoreText", Get<TMP_Text>(root, "Panel/BrownText"));
                Set(fields, "levelText", Get<TMP_Text>(root, "Panel/LevelText"));
                Set(fields, "scoreText", Get<TMP_Text>(root, "Panel/ScoreText"));
                var level = Get<HorizontalLayoutGroup>(root, "Panel/Level");
                level.childForceExpandWidth = level.childForceExpandHeight = false;
                SetArray(fields, "levelDigits", new[] { MainDigit(root, "Tens"), MainDigit(root, "Ones") });
                fields.ApplyModifiedPropertiesWithoutUndo();
                view.ValidateBindings();
            });
            AssetDatabase.SaveAssets(); Validate();
        }

        [MenuItem("MiniGameKit/Rotation/Battle/Validate Bindings")]
        public static void Validate()
        {
            RotationTutorialSetup.Validate();
            var constants = JsonUtility.FromJson<ConstRows>("{\"rows\":" + File.ReadAllText("Assets/YooAssets/DefaultPackage/Config/Json/ConstCfgs.json") + "}")
                .rows.ToDictionary(c => c.name, StringComparer.Ordinal);
            new RotationBattleRules(key => constants.TryGetValue(key, out var row) ? row.value : throw new FormatException("Missing battle constant: " + key));
            var battle = AssetDatabase.LoadAssetAtPath<GameObject>(BattlePath);
            if (battle == null || battle.GetComponent<BattleView>() == null) throw new InvalidOperationException("BattleView is not bound.");
            if (battle.transform.Find("Panel/TopArea/Heart") != null)
                throw new InvalidOperationException("Duplicate PSD heart remains outside HeartGroup. Rebind Battle prefabs.");
            battle.GetComponent<BattleView>().ValidateBindings();
            ValidateScoreProgressPresentation(battle);
            ValidateControlPresentation(battle);
            foreach (string path in ButtonPaths
                .Concat(new[] { "Panel/RightArea/FastDropBtn", "Panel/LeftArea/FastDropBtn", "Panel/TopArea/PauseBtn" }))
            {
                var button = Get<Button>(battle, path);
                if (button.targetGraphic == null || !button.targetGraphic.raycastTarget) throw new InvalidOperationException("Button target graphic missing: " + path);
            }
            var main = AssetDatabase.LoadAssetAtPath<GameObject>(MainPath);
            Get<MainView>(main, "").ValidateBindings();
            var scoreStyle = AssetDatabase.LoadAssetAtPath<RotationScoreStyle>(ScoreStylePath);
            if (scoreStyle == null) throw new InvalidOperationException("Rotation score style is missing.");
            scoreStyle.Validate();
            ValidateScoreStyle(Get<TMP_Text>(battle, "Panel/TopArea/TotalScore"), scoreStyle);
            foreach (string path in new[] { "Panel/Btn", "Panel/RestartBtn", "Panel/SettingBtn" })
            {
                var button = Get<Button>(main, path);
                if (button.targetGraphic != Get<Image>(main, path) || !button.targetGraphic.raycastTarget)
                    throw new InvalidOperationException("Main button target graphic missing: " + path);
            }
            foreach (string name in new[] { "Tens", "Ones" })
                if (Get<Image>(main, "Panel/Level/" + name).raycastTarget)
                    throw new InvalidOperationException("Main level digit intercepts input.");
            if (Get<Graphic>(battle, "Bg").raycastTarget) throw new InvalidOperationException("Battle background intercepts gestures.");
            foreach (string path in new[] { "Panel/RightArea/ItemGroupA" })
                if (Node(battle, path).gameObject.activeSelf) throw new InvalidOperationException("Empty inventory placeholders must start hidden: " + path);
            if (!Node(battle, "Panel/RightArea/FastDropBtn").gameObject.activeSelf || Node(battle, "Panel/LeftArea/FastDropBtn").gameObject.activeSelf)
                throw new InvalidOperationException("Battle prefab must default to layout A.");
            foreach (string preview in new[] { "CurBlock", "NextBlock" })
                if (((RectTransform)Node(battle, "Panel/LeftArea/" + preview)).sizeDelta != new Vector2(100, 100))
                    throw new InvalidOperationException("Block preview must remain 100 x 100.");
        }
        [MenuItem("MiniGameKit/Rotation/Battle/Repair Score Slider Presentation")]
        public static void RepairScoreSliderPresentation()
        {
            Edit(BattlePath, ConfigureScoreProgressPresentation);
            AssetDatabase.SaveAssets();
            ValidateScoreProgressPresentation(AssetDatabase.LoadAssetAtPath<GameObject>(BattlePath));
        }
        private static void ConfigureScoreProgressPresentation(GameObject root)
        {
            var slider = Get<Slider>(root, "Panel/TopArea/Slider");
            slider.interactable = false;
            // This is a read-only score display, so the disabled Selectable tint must not darken its art.
            slider.transition = Selectable.Transition.None;
            // Stop an in-flight disabled-state fade as well as clearing any residual renderer tint.
            Get<Image>(root, "Panel/TopArea/Slider/Fill Area/Fill").CrossFadeColor(Color.white, 0, true, true);
            var background = Node(root, "Panel/TopArea/Slider/Background");
            var fillArea = Node(root, "Panel/TopArea/Slider/Fill Area");
            // Repair this pair only. Preserve all other authored sibling order and RectTransforms.
            if (background.GetSiblingIndex() > fillArea.GetSiblingIndex())
                background.SetSiblingIndex(fillArea.GetSiblingIndex());
        }
        private static void ValidateScoreProgressPresentation(GameObject root)
        {
            var slider = Get<Slider>(root, "Panel/TopArea/Slider");
            if (slider.interactable || slider.transition != Selectable.Transition.None)
                throw new InvalidOperationException("Score progress must be read-only without Selectable tinting.");
            if (Node(root, "Panel/TopArea/Slider/Background").GetSiblingIndex()
                >= Node(root, "Panel/TopArea/Slider/Fill Area").GetSiblingIndex())
                throw new InvalidOperationException("Slider Background must precede Fill Area so it cannot cover the score fill.");
        }
        public static void BindLayoutCommands(GameObject root)
        {
            var fields = new SerializedObject(Get<BattleView>(root, ""));
            var rotate = root.transform.Find("Panel/RightArea/RotateBtn") ?? Node(root, "Panel/DownArea/RotateBtn");
            rotate.SetParent(Node(root, "Panel/RightArea"), false);
            var commands = new RotationBattleCommandButton[ButtonPaths.Length];
            for (int i = 0; i < commands.Length; i++) commands[i] = Command(root, ButtonPaths[i], (int)ButtonCommands[i]);
            SetArray(fields, "sharedCommands", commands);
            Set(fields, "fastDropA", Command(root, "Panel/RightArea/FastDropBtn", 4));
            Set(fields, "fastDropB", Command(root, "Panel/LeftArea/FastDropBtn", 4));
            Node(root, "Panel/RightArea/FastDropBtn").gameObject.SetActive(true);
            Node(root, "Panel/LeftArea/FastDropBtn").gameObject.SetActive(false);
            ConfigureControlPresentation(root);
            fields.ApplyModifiedPropertiesWithoutUndo();
        }
        private static void ConfigureControlPresentation(GameObject root)
        {
            var movement = (RectTransform)Node(root, "Panel/DownArea");
            movement.anchorMin = movement.anchorMax = new Vector2(.5f, 0);
            movement.pivot = new Vector2(.5f, .5f);
            movement.anchoredPosition = Vector2.zero;
            movement.sizeDelta = Vector2.zero;
            foreach (string side in new[] { "LeftArea", "RightArea" })
            {
                var area = (RectTransform)Node(root, "Panel/" + side);
                area.anchorMin = new Vector2(area.anchorMin.x, 0);
                area.anchorMax = new Vector2(area.anchorMax.x, 1);
                area.sizeDelta = new Vector2(area.sizeDelta.x, 0);
            }
            var down = root.transform.Find("Panel/DownArea/DownBtn");
            if (down != null) down.gameObject.SetActive(false);
            // Preserve PSD sizes and centered movement spacing; lower the controls for thumb reach.
            SetControl(root, "Panel/DownArea/LeftBtn", "control_left", new Vector2(.5f, 0), new Vector2(-146.5f, 249.5f), new Vector2(252, 171));
            SetControl(root, "Panel/DownArea/RightBtn", "control_right", new Vector2(.5f, 0), new Vector2(146.5f, 249.5f), new Vector2(252, 171));
            SetControl(root, "Panel/RightArea/RotateBtn", "control_rotate", new Vector2(1, 0), new Vector2(-107, 700), new Vector2(168, 168));
            SetControl(root, "Panel/RightArea/FastDropBtn", "control_hard_drop", new Vector2(1, 0), new Vector2(-107, 508), new Vector2(168, 168));
            SetControl(root, "Panel/LeftArea/FastDropBtn", "control_hard_drop", new Vector2(0, 0), new Vector2(107, 508), new Vector2(168, 168));
        }
        private static void SetControl(GameObject root, string path, string spriteName, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var image = Get<Image>(root, path);
            image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/YooAssets/DefaultPackage/UI/BattleUI/" + spriteName + ".png")
                ?? throw new InvalidOperationException("Battle control sprite missing: " + spriteName);
            image.color = Color.white; image.preserveAspect = true; image.type = Image.Type.Simple;
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = anchor; rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position; rect.sizeDelta = size; rect.localScale = Vector3.one;
        }
        private static void ValidateControlPresentation(GameObject root)
        {
            var left = Get<Image>(root, "Panel/DownArea/LeftBtn");
            var right = Get<Image>(root, "Panel/DownArea/RightBtn");
            var movement = (RectTransform)Node(root, "Panel/DownArea");
            if (left.sprite == null || left.sprite.name != "control_left" || right.sprite == null || right.sprite.name != "control_right"
                || movement.anchorMin != new Vector2(.5f, 0) || movement.anchorMax != new Vector2(.5f, 0)
                || movement.anchoredPosition != Vector2.zero || movement.sizeDelta != Vector2.zero
                || left.rectTransform.sizeDelta != right.rectTransform.sizeDelta
                || left.rectTransform.anchoredPosition.x != -right.rectTransform.anchoredPosition.x
                || left.rectTransform.anchoredPosition.y != right.rectTransform.anchoredPosition.y)
                throw new InvalidOperationException("Battle movement controls must use matching PSD sprites and remain centered.");
            foreach (string side in new[] { "LeftArea", "RightArea" })
            {
                var area = (RectTransform)Node(root, "Panel/" + side);
                if (area.anchorMin.y != 0 || area.anchorMax.y != 1 || area.sizeDelta.y != 0)
                    throw new InvalidOperationException("Battle side controls must anchor to the screen bottom.");
            }
            var down = root.transform.Find("Panel/DownArea/DownBtn");
            if (down != null && down.gameObject.activeSelf)
                throw new InvalidOperationException("The slow drop control must remain hidden.");
            if (Get<Image>(root, "Panel/RightArea/RotateBtn").sprite?.name != "control_rotate"
                || Get<Image>(root, "Panel/RightArea/FastDropBtn").sprite?.name != "control_hard_drop")
                throw new InvalidOperationException("Battle action controls require the PSD sprites.");
        }
        private static RotationBattleCommandButton Command(GameObject root, string path, int command)
        {
            var button = Button(root, path);
            var binding = button.GetComponent<RotationBattleCommandButton>() ?? button.gameObject.AddComponent<RotationBattleCommandButton>();
            var fields = new SerializedObject(binding); fields.FindProperty("command").enumValueIndex = command;
            fields.ApplyModifiedPropertiesWithoutUndo();
            var sound = button.GetComponent<RotationButtonSound>();
            if (sound != null) UnityEngine.Object.DestroyImmediate(sound);
            return binding;
        }
        private static void ApplyScoreStyle(TMP_Text text)
        {
            var style = AssetDatabase.LoadAssetAtPath<RotationScoreStyle>(ScoreStylePath);
            if (style == null) throw new InvalidOperationException("Rotation score style is missing.");
            style.Validate(); style.Apply(text);
            string digits = System.Text.RegularExpressions.Regex.Replace(text.text ?? string.Empty, "<[^>]*>", string.Empty);
            if (int.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int value))
                text.text = style.Format(value);
        }
        private static void ValidateScoreStyle(TMP_Text text, RotationScoreStyle style)
        {
            if (!text.richText || text.overrideColorTags || text.enableVertexGradient || text.color != Color.white || text.fontSharedMaterial != style.Material)
                throw new InvalidOperationException("Score text style is invalid: " + text.name);
        }
        private static Image MainDigit(GameObject root, string name)
        {
            var parent = Node(root, "Panel/Level");
            var digit = parent.Find(name)?.GetComponent<Image>();
            if (digit == null)
            {
                digit = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
                digit.gameObject.layer = 5; digit.transform.SetParent(parent, false);
                digit.rectTransform.sizeDelta = new Vector2(318, 524);
            }
            digit.preserveAspect = true; digit.raycastTarget = false;
            digit.gameObject.SetActive(name == "Ones"); return digit;
        }
        private static void Edit(string path, Action<GameObject> edit)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try { edit(root); PrefabUtility.SaveAsPrefabAsset(root, path); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        private static Transform Node(GameObject root, string path) => (string.IsNullOrEmpty(path) ? root.transform : root.transform.Find(path))
            ?? throw new InvalidOperationException("Prefab node missing: " + path);
        private static T Get<T>(GameObject root, string path) where T : Component => Node(root, path).GetComponent<T>()
            ?? throw new InvalidOperationException("Prefab component missing: " + path + " / " + typeof(T).Name);
        private static Button Button(GameObject root, string path)
        {
            var node = Node(root, path);
            var button = node.GetComponent<Button>() ?? node.gameObject.AddComponent<Button>();
            button.targetGraphic = Get<Image>(root, path); button.targetGraphic.raycastTarget = true;
            button.navigation = new Navigation { mode = Navigation.Mode.None }; return button;
        }
        private static void Set(SerializedObject fields, string name, UnityEngine.Object value)
        {
            if (value == null) throw new InvalidOperationException("Battle binding asset missing: " + name);
            fields.FindProperty(name).objectReferenceValue = value;
        }
        private static void SetArray<T>(SerializedObject fields, string name, T[] values) where T : UnityEngine.Object
        {
            var array = fields.FindProperty(name); array.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }
}
