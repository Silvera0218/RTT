using System;
using Rotation;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit.Template.Editor
{
    /// <summary>Asset-side settings bindings, safe to repeat after PSD regeneration.</summary>
    public static class RotationSettingSetup
    {
        public const string Path = "Assets/YooAssets/DefaultPackage/UIPrefab/SettingView.prefab";
        private static readonly string[] Buttons = { "SoundBtn", "PlanA", "PlanB", "ComfirmBtn", "CloseBtn", "VibrationBtn" };
        private static readonly string[] Fields = { "soundButton", "planAButton", "planBButton", "confirmButton", "closeButton", "vibrationButton" };

        [MenuItem("MiniGameKit/Rotation/Setting/Rebind Prefabs")]
        public static void Rebind()
        {
            var root = PrefabUtility.LoadPrefabContents(Path);
            try
            {
                var view = root.GetComponent<SettingView>() ?? root.AddComponent<SettingView>();
                var fields = new SerializedObject(view);
                foreach (var graphic in root.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
                for (int i = 0; i < Buttons.Length; i++) Set(fields, Fields[i], Button(root, "Panel/" + Buttons[i]));
                var slider = Get<Slider>(root, "Panel/Slider");
                slider.fillRect = Get<RectTransform>(root, "Panel/Slider/Fill Area/Fill");
                slider.handleRect = Get<RectTransform>(root, "Panel/Slider/Handle/Handle");
                slider.targetGraphic = Get<Image>(root, "Panel/Slider/Handle/Handle");
                slider.targetGraphic.raycastTarget = true;
                Get<Image>(root, "Panel/Slider/Background").raycastTarget = true;
                slider.minValue = 0; slider.maxValue = 1; slider.wholeNumbers = false;
                slider.direction = Slider.Direction.LeftToRight; slider.interactable = true;
                slider.navigation = new Navigation { mode = Navigation.Mode.None };
                slider.SetValueWithoutNotify(RotationLocalSettings.DefaultSoundVolume);
                Set(fields, "soundSlider", slider);
                var percent = Get<TMP_Text>(root, "Panel/PercentText"); percent.text = "50%"; Set(fields, "percentText", percent);
                var vibration = Get<TMP_Text>(root, "Panel/VibrationBtn/Text");
                vibration.text = "震动：开"; Set(fields, "vibrationText", vibration);
                Set(fields, "soundOn", Node(root, "Panel/SoundBtn/SoundOn").gameObject);
                Set(fields, "soundOff", Node(root, "Panel/SoundBtn/SoundOff").gameObject);
                Node(root, "Panel/SoundBtn/SoundOn").gameObject.SetActive(true);
                Node(root, "Panel/SoundBtn/SoundOff").gameObject.SetActive(false);
                var a = Get<Image>(root, "Panel/PlanA"); var b = Get<Image>(root, "Panel/PlanB");
                a.sprite = Sprite("Select"); b.sprite = Sprite("Unselect");
                Set(fields, "planAImage", a); Set(fields, "planBImage", b);
                var mask = Get<Image>(root, "Mask"); mask.raycastTarget = true; Set(fields, "mask", mask);
                var rect = mask.rectTransform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                fields.ApplyModifiedPropertiesWithoutUndo(); view.ValidateBindings();
                RotationAudioSetup.Bind(root);
                PrefabUtility.SaveAsPrefabAsset(root, Path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            root = PrefabUtility.LoadPrefabContents(RotationBattleSetup.MainPath);
            try
            {
                var fields = new SerializedObject(Get<MainView>(root, ""));
                Set(fields, "settingButton", Button(root, "Panel/SettingBtn")); fields.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, RotationBattleSetup.MainPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            Validate();
        }

        [MenuItem("MiniGameKit/Rotation/Setting/Validate Bindings")]
        public static void Validate()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var view = Get<SettingView>(root, ""); view.ValidateBindings();
            var fields = new SerializedObject(view);
            for (int i = 0; i < Buttons.Length; i++)
            {
                var button = Get<Button>(root, "Panel/" + Buttons[i]);
                if (fields.FindProperty(Fields[i]).objectReferenceValue != button || button.targetGraphic != Get<Image>(root, "Panel/" + Buttons[i]))
                    throw new InvalidOperationException("Settings button binding mismatch: " + Buttons[i]);
                var sound = button.GetComponent<RotationButtonSound>();
                if (sound == null) throw new InvalidOperationException("Settings button sound missing: " + Buttons[i]);
                sound.ValidateBindings();
            }
            var slider = Get<Slider>(root, "Panel/Slider");
            if (fields.FindProperty("vibrationText").objectReferenceValue != Get<TMP_Text>(root, "Panel/VibrationBtn/Text"))
                throw new InvalidOperationException("Settings vibration label binding mismatch.");
            if (slider.fillRect != Get<RectTransform>(root, "Panel/Slider/Fill Area/Fill")
                || slider.handleRect != Get<RectTransform>(root, "Panel/Slider/Handle/Handle")
                || !slider.interactable || slider.minValue != 0 || slider.maxValue != 1 || slider.wholeNumbers)
                throw new InvalidOperationException("Settings slider binding mismatch.");
            var rect = Get<Image>(root, "Mask").rectTransform;
            var fitter = rect.GetComponent<AspectRatioFitter>();
            // Unity can serialize reset driven anchors; EnvelopeParent restores full coverage on enable.
            bool drivenCoverage = fitter != null && fitter.enabled && fitter.aspectMode == AspectRatioFitter.AspectMode.EnvelopeParent
                && fitter.aspectRatio > 0;
            if (!drivenCoverage && (rect.anchorMin != Vector2.zero || rect.anchorMax != Vector2.one || rect.offsetMin != Vector2.zero || rect.offsetMax != Vector2.zero))
                throw new InvalidOperationException("Settings mask must stretch to the full screen.");
            var main = AssetDatabase.LoadAssetAtPath<GameObject>(RotationBattleSetup.MainPath);
            var setting = Get<Button>(main, "Panel/SettingBtn");
            if (new SerializedObject(Get<MainView>(main, "")).FindProperty("settingButton").objectReferenceValue != setting
                || setting.targetGraphic == null || !setting.targetGraphic.raycastTarget)
                throw new InvalidOperationException("Main settings button binding mismatch.");
            Sprite("Select"); Sprite("Unselect");
        }
        private static Sprite Sprite(string name) => AssetDatabase.LoadAssetAtPath<Sprite>("Assets/YooAssets/DefaultPackage/UI/Setting/" + name + ".png")
            ?? throw new InvalidOperationException("Settings sprite missing: " + name);
        private static Transform Node(GameObject root, string path) => root == null ? throw new InvalidOperationException("Missing settings prefab.")
            : (path == "" ? root.transform : root.transform.Find(path)) ?? throw new InvalidOperationException("Settings node missing: " + path);
        private static T Get<T>(GameObject root, string path) where T : Component => Node(root, path).GetComponent<T>()
            ?? throw new InvalidOperationException("Settings component missing: " + path + "/" + typeof(T).Name);
        private static Button Button(GameObject root, string path)
        {
            var node = Node(root, path); var button = node.GetComponent<Button>() ?? node.gameObject.AddComponent<Button>();
            button.targetGraphic = Get<Image>(root, path); button.targetGraphic.raycastTarget = true;
            button.navigation = new Navigation { mode = Navigation.Mode.None }; return button;
        }
        private static void Set(SerializedObject fields, string name, UnityEngine.Object value)
        { if (value == null) throw new InvalidOperationException("Missing settings binding: " + name); fields.FindProperty(name).objectReferenceValue = value; }
    }
}
