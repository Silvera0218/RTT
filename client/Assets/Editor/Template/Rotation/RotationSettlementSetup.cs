using System;
using MiniGameKit.Ads;
using MiniGameKit.UI;
using Rotation.Battle;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit.Template.Editor
{
    /// <summary>Permanent authoring tool: only modifies the settlement prefab.</summary>
    public static class RotationSettlementSetup
    {
        public const string Path = "Assets/YooAssets/DefaultPackage/UIPrefab/SettleView.prefab";
        private static readonly string[] Buttons = { "SuccessPanel/NextLevelBtn", "SuccessPanel/ReturnBtn", "FailPanel/RestartBtn", "FailPanel/AdBtn", "FailPanel/ReturnBtn" };
        private static readonly string[] ButtonFields = { "nextLevelButton", "returnButton", "restartButton", "adButton", "failReturnButton" };
        private static readonly string[] Texts = { "FailPanel/ReasonText", "FailPanel/CurScore", "FailPanel/HistoryScore", "FailPanel/CurLevel", "FailPanel/Count" };
        private static readonly string[] TextFields = { "reasonText", "currentScore", "historyScore", "currentLevel", "extraCount" };

        [MenuItem("MiniGameKit/Rotation/Settlement/Rebind Prefab")]
        public static void Rebind()
        {
            var root = PrefabUtility.LoadPrefabContents(Path);
            try
            {
                var view = root.GetComponent<SettleView>() ?? root.AddComponent<SettleView>();
                var fields = new SerializedObject(view);
                Set(fields, "successPanel", Node(root, "SuccessPanel").gameObject);
                Set(fields, "failPanel", Node(root, "FailPanel").gameObject);
                for (int i = 0; i < Buttons.Length; i++)
                {
                    var node = Node(root, Buttons[i]);
                    var button = node.GetComponent<Button>() ?? node.gameObject.AddComponent<Button>();
                    button.targetGraphic = node.GetComponent<Image>() ?? throw new InvalidOperationException("Missing button Image: " + Buttons[i]);
                    button.targetGraphic.raycastTarget = true;
                    button.navigation = new Navigation { mode = Navigation.Mode.None };
                    Set(fields, ButtonFields[i], button);
                }
                for (int i = 0; i < Texts.Length; i++) Set(fields, TextFields[i], Node(root, Texts[i]).GetComponent<TMP_Text>());
                var background = Node(root, "Bg").GetComponent<Image>(); background.raycastTarget = true;
                // A tiny atlas sprite samples transparent padding when stretched across the screen.
                // A sprite-free Image uses UGUI's white texture and keeps the mask alpha uniform.
                background.sprite = null; background.overrideSprite = null;
                background.type = Image.Type.Simple; background.material = null;
                var backgroundFitter = background.GetComponent<AspectRatioFitter>();
                if (backgroundFitter != null) UnityEngine.Object.DestroyImmediate(backgroundFitter);
                background.rectTransform.anchorMin = Vector2.zero; background.rectTransform.anchorMax = Vector2.one;
                background.rectTransform.offsetMin = background.rectTransform.offsetMax = Vector2.zero;
                Set(fields, "background", background);
                var safe = root.GetComponent<UISafeAreaAdapter>() ?? root.AddComponent<UISafeAreaAdapter>();
                var safeFields = new SerializedObject(safe); var targets = safeFields.FindProperty("targets"); targets.arraySize = 2;
                for (int i = 0; i < 2; i++)
                {
                    var target = targets.GetArrayElementAtIndex(i);
                    target.FindPropertyRelative("target").objectReferenceValue = Node(root, i == 0 ? "SuccessPanel" : "FailPanel");
                    target.FindPropertyRelative("safeAnchorMin").vector2Value = Vector2.zero;
                    target.FindPropertyRelative("safeAnchorMax").vector2Value = Vector2.one;
                    target.FindPropertyRelative("avoidMenuButton").boolValue = true;
                }
                safeFields.ApplyModifiedPropertiesWithoutUndo(); Set(fields, "safeArea", safe);
                fields.FindProperty("adSettings").objectReferenceValue = AssetDatabase.LoadAssetAtPath<RewardedAdSettings>("Assets/Resources/Config/RewardedAdSettings.asset");
                fields.ApplyModifiedPropertiesWithoutUndo();
                Node(root, "SuccessPanel").gameObject.SetActive(false); Node(root, "FailPanel").gameObject.SetActive(false);
                RotationEffectsSetup.BindSettlement(root);
                view.ValidateBindings(); PrefabUtility.SaveAsPrefabAsset(root, Path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            Validate();
        }

        [MenuItem("MiniGameKit/Rotation/Settlement/Validate Bindings")]
        public static void Validate()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var view = root == null ? null : root.GetComponent<SettleView>();
            if (view == null) throw new InvalidOperationException("SettleView is not bound.");
            view.ValidateBindings();
            var serialized = new SerializedObject(view);
            for (int i = 0; i < Texts.Length; i++)
                if (serialized.FindProperty(TextFields[i]).objectReferenceValue != Node(root, Texts[i]).GetComponent<TMP_Text>())
                    throw new InvalidOperationException("Settlement text binding mismatch: " + Texts[i]);
            for (int i = 0; i < Buttons.Length; i++)
            {
                var button = Node(root, Buttons[i]).GetComponent<Button>();
                if (button == null || button.targetGraphic != Node(root, Buttons[i]).GetComponent<Image>()
                    || serialized.FindProperty(ButtonFields[i]).objectReferenceValue != button)
                    throw new InvalidOperationException("Settlement button binding mismatch: " + Buttons[i]);
            }
            var targets = new SerializedObject(root.GetComponent<UISafeAreaAdapter>()).FindProperty("targets");
            root.GetComponent<UISafeAreaAdapter>().ValidateBindings();
            if (targets.arraySize != 2) throw new InvalidOperationException("Settlement safe-area targets missing.");
            for (int i = 0; i < 2; i++)
                if (targets.GetArrayElementAtIndex(i).FindPropertyRelative("target").objectReferenceValue != Node(root, i == 0 ? "SuccessPanel" : "FailPanel")
                    || !targets.GetArrayElementAtIndex(i).FindPropertyRelative("avoidMenuButton").boolValue)
                    throw new InvalidOperationException("Settlement safe-area binding mismatch.");
            if (Node(root, "SuccessPanel").gameObject.activeSelf || Node(root, "FailPanel").gameObject.activeSelf)
                throw new InvalidOperationException("Settlement panels must be hidden until data is bound.");
            var bg = (RectTransform)Node(root, "Bg");
            var background = bg.GetComponent<Image>();
            if (background == null || !background.enabled || !bg.gameObject.activeSelf
                || serialized.FindProperty("background").objectReferenceValue != background
                || background.sprite != null || background.overrideSprite != null || background.type != Image.Type.Simple
                || bg.GetComponent<AspectRatioFitter>() != null)
                throw new InvalidOperationException("Settlement background must be a sprite-free solid Image without an aspect fitter.");
            if (bg.anchorMin != Vector2.zero || bg.anchorMax != Vector2.one || bg.offsetMin != Vector2.zero || bg.offsetMax != Vector2.zero)
                throw new InvalidOperationException("Settlement background must stretch to the full screen.");
        }
        private static Transform Node(GameObject root, string path) => root.transform.Find(path)
            ?? throw new InvalidOperationException("Settlement node missing: " + path);
        private static void Set(SerializedObject fields, string name, UnityEngine.Object value)
        {
            if (value == null) throw new InvalidOperationException("Settlement binding missing: " + name);
            fields.FindProperty(name).objectReferenceValue = value;
        }
    }
}
