using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rotation;
using Rotation.Battle;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Y = YooAsset.Editor;

namespace MiniGameKit.Template.Editor
{
    /// <summary>Authors audio and score bindings without changing existing artwork or layout.</summary>
    public static class RotationAudioSetup
    {
        private const string AudioRoot = "Assets/YooAssets/DefaultPackage/Audio/";
        private static IEnumerable<string> Pages => AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/YooAssets/DefaultPackage/UIPrefab" })
            .Select(AssetDatabase.GUIDToAssetPath).Concat(new[] { RotationResourceAudit.LoadingPrefabPath });

        [MenuItem("MiniGameKit/Rotation/Audio/Setup And Validate")]
        public static void Setup()
        {
            foreach (string path in Pages)
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try { Bind(root); PrefabUtility.SaveAsPrefabAsset(root, path); }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            AssetDatabase.SaveAssets(); Validate();
        }
        private static HashSet<Button> ActionSoundButtons(GameObject root)
        {
            var excluded = new HashSet<Button>();
            foreach (var command in root.GetComponentsInChildren<RotationBattleCommandButton>(true))
                excluded.Add(command.GetComponent<Button>());
            if (root.GetComponent<BattleView>() != null)
                foreach (var slot in root.GetComponentsInChildren<RotationItemSlot>(true))
                    excluded.Add(new SerializedObject(slot).FindProperty("button").objectReferenceValue as Button);
            Add(root.GetComponent<MainView>(), "continueButton", "restartButton");
            Add(root.GetComponent<SupplyView>(), "confirmButton", "nextButton");
            Add(root.GetComponent<StorePopupView>(), "buyButton");
            Add(root.GetComponent<SettleView>(), "nextLevelButton", "restartButton", "adButton");
            return excluded;

            void Add(Component view, params string[] fields)
            {
                if (view == null) return;
                var serialized = new SerializedObject(view);
                foreach (string field in fields)
                    excluded.Add(serialized.FindProperty(field).objectReferenceValue as Button);
            }
        }
        public static void Bind(GameObject root)
        {
            var excluded = ActionSoundButtons(root);
            foreach (var button in root.GetComponentsInChildren<Button>(true))
            {
                if (excluded.Contains(button))
                {
                    var duplicate = button.GetComponent<RotationButtonSound>();
                    if (duplicate != null) UnityEngine.Object.DestroyImmediate(duplicate);
                    continue;
                }
                var sound = button.GetComponent<RotationButtonSound>() ?? button.gameObject.AddComponent<RotationButtonSound>();
                var fields = new SerializedObject(sound);
                Set(fields, "button", button); fields.ApplyModifiedPropertiesWithoutUndo();
            }
            var battle = root.GetComponent<BattleView>();
            if (battle == null) return;
            var view = new SerializedObject(battle);
            var effects = new SerializedObject(battle.Effects);
            var overlay = effects.FindProperty("overlay").objectReferenceValue as RectTransform;
            if (overlay == null) throw new InvalidOperationException("Bind battle effects before score feedback.");
            var template = overlay.Find("ScoreParticleTemplate")?.GetComponent<Image>();
            if (template == null)
            {
                var node = new GameObject("ScoreParticleTemplate", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                node.layer = 5; node.transform.SetParent(overlay, false); template = node.GetComponent<Image>();
                template.rectTransform.anchorMin = template.rectTransform.anchorMax = Vector2.one * .5f;
                template.rectTransform.sizeDelta = Vector2.one * 14;
            }
            template.raycastTarget = false; template.maskable = false; template.preserveAspect = true;
            template.gameObject.SetActive(false);
            var feedback = root.GetComponent<RotationScoreFeedback>() ?? root.AddComponent<RotationScoreFeedback>();
            var fieldsFeedback = new SerializedObject(feedback);
            Set(fieldsFeedback, "particleTemplate", template); Set(fieldsFeedback, "overlay", overlay);
            Set(fieldsFeedback, "progress", view.FindProperty("progress").objectReferenceValue);
            Set(fieldsFeedback, "progressFill", effects.FindProperty("progressFill").objectReferenceValue);
            fieldsFeedback.ApplyModifiedPropertiesWithoutUndo();
            Set(view, "scoreFeedback", feedback); view.ApplyModifiedPropertiesWithoutUndo();
        }
        private static void Set(SerializedObject fields, string name, UnityEngine.Object value)
        {
            if (value == null) throw new InvalidOperationException("Missing audio/score binding: " + name);
            fields.FindProperty(name).objectReferenceValue = value;
        }
        [MenuItem("MiniGameKit/Rotation/Audio/Validate")]
        public static void Validate()
        {
            var sounds = (RotationSound[])Enum.GetValues(typeof(RotationSound));
            if (sounds.Length != 25 || Directory.GetFiles(AudioRoot, "*.wav").Length != sounds.Length)
                throw new InvalidOperationException("Rotation requires exactly 25 WAV sounds.");
            foreach (var sound in sounds)
            {
                string address = RotationAudioService.Address(sound), path = "Assets/YooAssets/DefaultPackage/" + address + ".wav";
                if (address.Any(c => c > 127) || AssetDatabase.LoadAssetAtPath<AudioClip>(path) == null)
                    throw new InvalidOperationException("Missing audio address: " + address);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null || !importer.forceToMono || !importer.defaultSampleSettings.preloadAudioData
                    || importer.defaultSampleSettings.loadType != AudioClipLoadType.DecompressOnLoad)
                    throw new InvalidOperationException("Invalid short-sound import settings: " + path);
            }
            var package = Y.AssetBundleCollectorSettingData.Setting.Packages.Single(p => p.PackageName == TemplateYooAssetBuild.Settings.PackageName);
            var collectors = package.Groups.SelectMany(g => g.Collectors).Where(c => c.CollectPath == AudioRoot.TrimEnd('/')).ToArray();
            if (collectors.Length != 1 || collectors[0].PackRuleName != "PackDirectory" || collectors[0].AddressRuleName != nameof(TemplateAddressRule))
                throw new InvalidOperationException("Audio requires one directory-packed addressable collector.");
            foreach (string path in Pages)
            {
                var root = AssetDatabase.LoadAssetAtPath<GameObject>(path); var excluded = ActionSoundButtons(root);
                foreach (var button in root.GetComponentsInChildren<Button>(true))
                {
                    var sound = button.GetComponent<RotationButtonSound>();
                    if (excluded.Contains(button))
                    { if (sound != null) throw new InvalidOperationException("Action sound must not also play a UI click: " + path + "/" + button.name); continue; }
                    if (sound == null) throw new InvalidOperationException("Missing button sound: " + path + "/" + button.name);
                    sound.ValidateBindings();
                }
                if (root.TryGetComponent<BattleView>(out var battle))
                {
                    if (battle.ScoreFeedback == null) throw new InvalidOperationException("Missing battle score feedback.");
                    battle.ScoreFeedback.ValidateBindings();
                }
            }
        }
    }
}
