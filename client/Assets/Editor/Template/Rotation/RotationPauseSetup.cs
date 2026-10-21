using System;
using Rotation.Battle;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit.Template.Editor
{
    public static class RotationPauseSetup
    {
        public const string Path = "Assets/YooAssets/DefaultPackage/UIPrefab/PauseView.prefab";
        private static readonly string[] Buttons = { "Panel/ContinueBtn", "Panel/ReturnBtn", "Panel/CloseBtn" };
        private static readonly string[] Fields = { "continueButton", "returnButton", "closeButton" };

        [MenuItem("MiniGameKit/Rotation/Pause/Rebind Prefab")]
        public static void Rebind()
        {
            var root = PrefabUtility.LoadPrefabContents(Path);
            try
            {
                var view = root.GetComponent<PauseView>() ?? root.AddComponent<PauseView>();
                var fields = new SerializedObject(view);
                for (int i = 0; i < Buttons.Length; i++)
                {
                    var node = Node(root, Buttons[i]);
                    var image = node.GetComponent<Image>() ?? throw new InvalidOperationException("Pause button image missing: " + Buttons[i]);
                    var button = node.GetComponent<Button>() ?? node.gameObject.AddComponent<Button>();
                    image.raycastTarget = true; button.targetGraphic = image;
                    button.navigation = new Navigation { mode = Navigation.Mode.None };
                    fields.FindProperty(Fields[i]).objectReferenceValue = button;
                }
                var mask = Node(root, "Mask").GetComponent<Image>() ?? throw new InvalidOperationException("Pause input mask missing.");
                mask.raycastTarget = true; fields.FindProperty("mask").objectReferenceValue = mask;
                fields.ApplyModifiedPropertiesWithoutUndo();
                view.ValidateBindings(); PrefabUtility.SaveAsPrefabAsset(root, Path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            Validate();
        }

        [MenuItem("MiniGameKit/Rotation/Pause/Validate Bindings")]
        public static void Validate()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var view = root == null ? null : root.GetComponent<PauseView>();
            if (view == null) throw new InvalidOperationException("PauseView is not bound.");
            view.ValidateBindings(); var fields = new SerializedObject(view);
            for (int i = 0; i < Buttons.Length; i++)
            {
                var node = Node(root, Buttons[i]); var button = node.GetComponent<Button>();
                if (button == null || button.targetGraphic != node.GetComponent<Image>()
                    || fields.FindProperty(Fields[i]).objectReferenceValue != button)
                    throw new InvalidOperationException("Pause button binding mismatch: " + Buttons[i]);
            }
            var mask = Node(root, "Mask").GetComponent<Image>();
            if (fields.FindProperty("mask").objectReferenceValue != mask)
                throw new InvalidOperationException("Pause mask binding mismatch.");
            var rect = (RectTransform)mask.transform;
            if (rect.anchorMin != Vector2.zero || rect.anchorMax != Vector2.one || rect.offsetMin != Vector2.zero || rect.offsetMax != Vector2.zero)
                throw new InvalidOperationException("Pause mask must stretch to the full screen.");
        }
        private static Transform Node(GameObject root, string path) => root.transform.Find(path)
            ?? throw new InvalidOperationException("Pause node missing: " + path);
    }
}
