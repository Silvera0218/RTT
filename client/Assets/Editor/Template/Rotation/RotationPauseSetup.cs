using System;
using Rotation.Battle;
using MiniGameKit.UI.Controls;
using TMPro;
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
                BindDemo(root, fields);
                fields.ApplyModifiedPropertiesWithoutUndo();
                view.ValidateBindings(); PrefabUtility.SaveAsPrefabAsset(root, Path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            Validate();
        }

        private static void BindDemo(GameObject root, SerializedObject fields)
        {
            void Set(string name, UnityEngine.Object value) => fields.FindProperty(name).objectReferenceValue = value;
            foreach (var pair in new[] { ("itemTab", "Panel/Item"), ("specialTab", "Panel/SpecialBlock") })
            {
                var node = Node(root, pair.Item2); var image = node.GetComponent<Image>();
                var button = node.GetComponent<Button>() ?? node.gameObject.AddComponent<Button>();
                image.raycastTarget = true; button.targetGraphic = image;
                button.transition = Selectable.Transition.None; button.navigation = new Navigation { mode = Navigation.Mode.None };
                Set(pair.Item1, button); Set(pair.Item1 + "Image", image);
            }
            Sprite Sprite(string folder, string name) => AssetDatabase.LoadAssetAtPath<Sprite>("Assets/YooAssets/DefaultPackage/UI/" + folder + "/" + name + ".png")
                ?? throw new InvalidOperationException("Pause sprite missing: " + folder + "/" + name);
            Set("tabSelected", Sprite("CommonUI", "tab_selected")); Set("tabUnselected", Sprite("CommonUI", "tab_unselected"));
            Set("cellSelected", Sprite("PauseUI", "Select")); Set("cellUnselected", Sprite("PauseUI", "Unselect"));
            var scroll = Node(root, "Panel/ScrollView").GetComponent<ScrollRect>();
            var loop = scroll.GetComponent<LoopScrollView>();
            var template = Node(root, "Panel/ScrollView/Item");
            var cell = template.GetComponent<RotationPauseDemoCell>() ?? template.gameObject.AddComponent<RotationPauseDemoCell>();
            var imageBackground = template.GetComponent<Image>();
            var cellButton = template.GetComponent<Button>() ?? template.gameObject.AddComponent<Button>();
            cellButton.targetGraphic = imageBackground; imageBackground.raycastTarget = true;
            cellButton.transition = Selectable.Transition.None; cellButton.navigation = new Navigation { mode = Navigation.Mode.None };
            var icon = Node(root, "Panel/ScrollView/Item/Icon").GetComponent<Image>(); icon.raycastTarget = false;
            var cellFields = new SerializedObject(cell);
            cellFields.FindProperty("button").objectReferenceValue = cellButton;
            cellFields.FindProperty("background").objectReferenceValue = imageBackground;
            cellFields.FindProperty("icon").objectReferenceValue = icon; cellFields.ApplyModifiedPropertiesWithoutUndo();
            if (template.GetComponent<TemplateRootCell>() == null) template.gameObject.AddComponent<TemplateRootCell>();
            template.gameObject.SetActive(false);
            scroll.horizontal = true; scroll.vertical = false; scroll.movementType = ScrollRect.MovementType.Clamped;
            var loopFields = new SerializedObject(loop);
            loopFields.FindProperty("direction").enumValueIndex = (int)LoopScrollDirection.Horizontal;
            loopFields.FindProperty("layoutMode").enumValueIndex = 0;
            loopFields.FindProperty("configuredScrollRect").objectReferenceValue = scroll;
            loopFields.FindProperty("configuredContent").objectReferenceValue = scroll.content;
            loopFields.FindProperty("itemTemplate").objectReferenceValue = template;
            loopFields.FindProperty("paddingEnd").floatValue = Mathf.Max(0, loopFields.FindProperty("paddingEnd").floatValue);
            loopFields.ApplyModifiedPropertiesWithoutUndo();
            if (scroll.content.GetComponent<LayoutGroup>() != null || scroll.content.GetComponent<ContentSizeFitter>() != null)
                throw new InvalidOperationException("Pause LoopScrollView must own content layout.");
            Set("scroll", scroll); Set("list", loop); Set("itemTemplate", cell);
            Set("itemName", Node(root, "Panel/Name").GetComponent<TMP_Text>());
            Set("description", Node(root, "Panel/DesText").GetComponent<TMP_Text>());
            Node(root, "Panel/Name").GetComponent<TMP_Text>().text = "";
            Node(root, "Panel/DesText").GetComponent<TMP_Text>().text = "";
            Node(root, "Panel/Text").GetComponent<TMP_Text>().text = "效果演示";
            var area = Node(root, "Panel/DesContent");
            var clip = area.GetComponent<RectMask2D>() ?? area.gameObject.AddComponent<RectMask2D>();
            var board = Child(area, "DemoBoard", typeof(RectTransform));
            Stretch((RectTransform)board, Vector2.zero, Vector2.zero);
            var statusNode = Child(area, "DemoStatus", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            var status = statusNode.GetComponent<TMP_Text>(); var nameText = Node(root, "Panel/Name").GetComponent<TMP_Text>();
            status.font = nameText.font; status.fontSharedMaterial = nameText.fontSharedMaterial;
            status.fontSize = 22; status.alignment = TextAlignmentOptions.Center; status.color = Color.white;
            status.raycastTarget = false; status.text = "";
            statusNode.gameObject.SetActive(false);
            var statusRect = (RectTransform)statusNode;
            statusRect.anchorMin = Vector2.zero; statusRect.anchorMax = new Vector2(1, 0);
            statusRect.offsetMin = new Vector2(12, 4); statusRect.offsetMax = new Vector2(-12, 60);
            var cellNode = Child(root.transform, "DemoCellTemplate", typeof(RectTransform), typeof(CanvasRenderer), typeof(RotationCellImage));
            var cellImage = cellNode.GetComponent<Image>(); cellImage.raycastTarget = false; cellNode.gameObject.SetActive(false);
            Set("demoRoot", board); Set("demoClip", clip); Set("demoStatus", status); Set("cellTemplate", cellImage);
            area.GetComponent<Image>().raycastTarget = false;
            Node(root, "Panel/Icon").gameObject.SetActive(false);
            Node(root, "Panel/Icon").GetComponent<Image>().sprite = null;
        }
        private static Transform Child(Transform parent, string name, params Type[] components)
        {
            var node = parent.Find(name);
            if (node == null) { node = new GameObject(name, components).transform; node.SetParent(parent, false); }
            return node;
        }
        private static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
        { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = min; rect.offsetMax = max; }

        [MenuItem("MiniGameKit/Rotation/Pause/Validate Bindings")]
        public static void Validate()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var view = root == null ? null : root.GetComponent<PauseView>();
            if (view == null) throw new InvalidOperationException("PauseView is not bound.");
            view.ValidateBindings(); var fields = new SerializedObject(view);
            var scroll = Node(root, "Panel/ScrollView").GetComponent<ScrollRect>();
            var loop = scroll.GetComponent<LoopScrollView>(); var loopFields = new SerializedObject(loop);
            if (loopFields.FindProperty("direction").enumValueIndex != (int)LoopScrollDirection.Horizontal
                || loopFields.FindProperty("itemTemplate").objectReferenceValue != Node(root, "Panel/ScrollView/Item")
                || fields.FindProperty("list").objectReferenceValue != loop
                || fields.FindProperty("demoRoot").objectReferenceValue != Node(root, "Panel/DesContent/DemoBoard")
                || Node(root, "Panel/Icon").gameObject.activeSelf
                || Node(root, "Panel/DesContent/DemoStatus").gameObject.activeSelf
                || scroll.content.GetComponent<LayoutGroup>() != null || scroll.content.GetComponent<ContentSizeFitter>() != null)
                throw new InvalidOperationException("Pause demo hierarchy or list configuration is invalid.");
            var boardRect = (RectTransform)Node(root, "Panel/DesContent/DemoBoard");
            if (boardRect.anchorMin != Vector2.zero || boardRect.anchorMax != Vector2.one
                || boardRect.offsetMin != Vector2.zero || boardRect.offsetMax != Vector2.zero)
                throw new InvalidOperationException("Pause DemoBoard must fill DesContent with zero offsets.");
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
