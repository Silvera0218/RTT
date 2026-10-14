using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit.Editor.UI
{
internal static class HierarchyCopyPathMenu
{
    private const string IgnoredCanvasName = "Canvas (Environment)";
    private const string UiPositionSizeClipboardPrefix = "UNITY_UI_POSITION_SIZE:";
    private const int UiPositionSizeClipboardVersion = 2;

    private static UiPositionSizeData copiedUiPositionSize;

    [MenuItem("GameObject/Copy Path", false, 49)]
    private static void CopyPath(MenuCommand command)
    {
        GameObject target = ResolveTarget(command);
        if (target == null)
        {
            return;
        }

        string path = BuildHierarchyPath(target.transform);
        EditorGUIUtility.systemCopyBuffer = path;
        Debug.Log($"[HierarchyCopyPathMenu] Copied: {path}", target);
    }

    [MenuItem("GameObject/Copy Path", true)]
    private static bool ValidateCopyPath(MenuCommand command)
    {
        return ResolveTarget(command) != null;
    }

    [MenuItem("GameObject/Copy UI Position Size", false, 50)]
    private static void CopyUiPositionSize(MenuCommand command)
    {
        RectTransform target = ResolveRectTransformTarget(command);
        if (target == null)
        {
            return;
        }

        copiedUiPositionSize = UiPositionSizeData.From(target);
        EditorGUIUtility.systemCopyBuffer = UiPositionSizeClipboardPrefix + JsonUtility.ToJson(copiedUiPositionSize);
        Debug.Log(
            $"[HierarchyCopyPathMenu] Copied UI absolute position size: center={copiedUiPositionSize.worldCenter}, size={copiedUiPositionSize.worldSize}",
            target);
    }

    [MenuItem("GameObject/Copy UI Position Size", true)]
    private static bool ValidateCopyUiPositionSize(MenuCommand command)
    {
        return ResolveRectTransformTarget(command) != null;
    }

    [MenuItem("GameObject/Paste UI Position Size", false, 51)]
    private static void PasteUiPositionSize(MenuCommand command)
    {
        if (!TryGetCopiedUiPositionSize(out UiPositionSizeData data))
        {
            return;
        }

        RectTransform[] targets = ResolveSelectedRectTransformTargets(command);
        if (targets.Length == 0)
        {
            return;
        }

        foreach (RectTransform target in targets)
        {
            ApplyUiPositionSize(target, data);
        }
    }

    [MenuItem("GameObject/Paste UI Position Size", true)]
    private static bool ValidatePasteUiPositionSize(MenuCommand command)
    {
        return TryGetCopiedUiPositionSize(out _) && ResolveSelectedRectTransformTargets(command).Length > 0;
    }

    [MenuItem("GameObject/一键 UI 命名", false, 52)]
    private static void RenameChineseNamedUiHierarchy(MenuCommand command)
    {
        GameObject target = ResolveTarget(command);
        if (target == null)
        {
            return;
        }

        int renamedCount = RenameChineseNamedUiHierarchy(target);
        EditorApplication.RepaintHierarchyWindow();
        Debug.Log(
            $"[HierarchyCopyPathMenu] UI naming completed under '{BuildHierarchyPath(target.transform)}': renamed {renamedCount} object(s).",
            target);
    }

    [MenuItem("GameObject/一键 UI 命名", true)]
    private static bool ValidateRenameChineseNamedUiHierarchy(MenuCommand command)
    {
        return ResolveTarget(command) != null;
    }

    private static GameObject ResolveTarget(MenuCommand command)
    {
        if (command != null)
        {
            if (command.context is GameObject gameObject)
            {
                return gameObject;
            }

            if (command.context is Component component)
            {
                return component.gameObject;
            }
        }

        return Selection.activeGameObject;
    }

    private static RectTransform ResolveRectTransformTarget(MenuCommand command)
    {
        GameObject target = ResolveTarget(command);
        return target != null ? target.GetComponent<RectTransform>() : null;
    }

    private static RectTransform[] ResolveSelectedRectTransformTargets(MenuCommand command)
    {
        var targets = new List<RectTransform>();
        GameObject[] selectedObjects = Selection.gameObjects;

        if (selectedObjects != null)
        {
            foreach (GameObject selectedObject in selectedObjects)
            {
                AddRectTransformTarget(selectedObject, targets);
            }
        }

        if (targets.Count == 0)
        {
            AddRectTransformTarget(ResolveTarget(command), targets);
        }

        return targets.ToArray();
    }

    private static void AddRectTransformTarget(GameObject gameObject, List<RectTransform> targets)
    {
        if (gameObject == null)
        {
            return;
        }

        RectTransform rectTransform = gameObject.GetComponent<RectTransform>();
        if (rectTransform != null && !targets.Contains(rectTransform))
        {
            targets.Add(rectTransform);
        }
    }

    private static bool TryGetCopiedUiPositionSize(out UiPositionSizeData data)
    {
        string clipboard = EditorGUIUtility.systemCopyBuffer;
        if (!string.IsNullOrEmpty(clipboard) &&
            clipboard.StartsWith(UiPositionSizeClipboardPrefix, StringComparison.Ordinal))
        {
            string json = clipboard.Substring(UiPositionSizeClipboardPrefix.Length);
            try
            {
                data = JsonUtility.FromJson<UiPositionSizeData>(json);
                if (IsValidUiPositionSizeData(data))
                {
                    copiedUiPositionSize = data;
                    return true;
                }
            }
            catch (ArgumentException)
            {
                // Fall back to the in-memory copy below if the clipboard content was edited.
            }
        }

        data = IsValidUiPositionSizeData(copiedUiPositionSize) ? copiedUiPositionSize : null;
        return data != null;
    }

    private static void ApplyUiPositionSize(RectTransform target, UiPositionSizeData data)
    {
        if (target == null || data == null)
        {
            return;
        }

        ChildWorldState[] childStates = CaptureChildWorldStates(target);
        UnityEngine.Object[] undoTargets = BuildUndoTargets(target, childStates);

        Undo.RegisterCompleteObjectUndo(undoTargets, "Paste UI Position Size");

        ApplyWorldSize(target, data.worldSize);
        AlignWorldCenter(target, data.worldCenter);

        RestoreChildWorldStates(childStates);
        RecordPrefabModifications(target, childStates);
        EditorUtility.SetDirty(target);
    }

    private static bool IsValidUiPositionSizeData(UiPositionSizeData data)
    {
        return data != null &&
               data.version == UiPositionSizeClipboardVersion &&
               IsFinite(data.worldCenter) &&
               IsFinite(data.worldSize) &&
               data.worldSize.x >= 0f &&
               data.worldSize.y >= 0f;
    }

    private static bool IsFinite(Vector2 value)
    {
        return IsFinite(value.x) && IsFinite(value.y);
    }

    private static bool IsFinite(Vector3 value)
    {
        return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private static void ApplyWorldSize(RectTransform target, Vector2 worldSize)
    {
        float worldUnitsPerLocalX = GetWorldUnitsPerLocalUnit(target, Vector3.right);
        float worldUnitsPerLocalY = GetWorldUnitsPerLocalUnit(target, Vector3.up);
        float localWidth = worldUnitsPerLocalX > Mathf.Epsilon ? worldSize.x / worldUnitsPerLocalX : worldSize.x;
        float localHeight = worldUnitsPerLocalY > Mathf.Epsilon ? worldSize.y / worldUnitsPerLocalY : worldSize.y;

        target.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, localWidth);
        target.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, localHeight);
    }

    private static float GetWorldUnitsPerLocalUnit(RectTransform target, Vector3 localAxis)
    {
        Vector3 worldAxis = target.TransformVector(localAxis);
        return worldAxis.magnitude;
    }

    private static void AlignWorldCenter(RectTransform target, Vector3 worldCenter)
    {
        Vector3 currentCenter = CalculateWorldCenter(target);
        target.position += worldCenter - currentCenter;
    }

    private static Vector3 CalculateWorldCenter(RectTransform target)
    {
        Vector3[] corners = GetWorldCorners(target);
        return (corners[0] + corners[1] + corners[2] + corners[3]) * 0.25f;
    }

    private static Vector3[] GetWorldCorners(RectTransform target)
    {
        var corners = new Vector3[4];
        target.GetWorldCorners(corners);
        return corners;
    }

    private static ChildWorldState[] CaptureChildWorldStates(RectTransform target)
    {
        Transform[] transforms = target.GetComponentsInChildren<Transform>(true);
        var states = new List<ChildWorldState>(Mathf.Max(0, transforms.Length - 1));

        foreach (Transform child in transforms)
        {
            if (child == target)
            {
                continue;
            }

            states.Add(new ChildWorldState(child, child.position, child.rotation));
        }

        return states.ToArray();
    }

    private static UnityEngine.Object[] BuildUndoTargets(RectTransform target, ChildWorldState[] childStates)
    {
        var undoTargets = new List<UnityEngine.Object> { target };

        foreach (ChildWorldState childState in childStates)
        {
            if (childState.Transform != null)
            {
                undoTargets.Add(childState.Transform);
            }
        }

        return undoTargets.ToArray();
    }

    private static void RestoreChildWorldStates(ChildWorldState[] childStates)
    {
        foreach (ChildWorldState childState in childStates)
        {
            if (childState.Transform == null)
            {
                continue;
            }

            childState.Transform.SetPositionAndRotation(childState.Position, childState.Rotation);
        }
    }

    private static void RecordPrefabModifications(RectTransform target, ChildWorldState[] childStates)
    {
        RecordPrefabModification(target);

        foreach (ChildWorldState childState in childStates)
        {
            RecordPrefabModification(childState.Transform);
        }
    }

    private static void RecordPrefabModification(Transform transform)
    {
        if (transform == null || !PrefabUtility.IsPartOfPrefabInstance(transform))
        {
            return;
        }

        PrefabUtility.RecordPrefabInstancePropertyModifications(transform);
        EditorUtility.SetDirty(transform);
    }

    internal static int RenameChineseNamedUiHierarchy(GameObject root)
    {
        if (root == null)
        {
            return 0;
        }

        var renameTargets = new List<GameObject>();
        var replacementNames = new List<string>();
        CollectUiRenameTargets(root, renameTargets, replacementNames);

        if (renameTargets.Count == 0)
        {
            return 0;
        }

        ApplyUiRenames(renameTargets, replacementNames);
        return renameTargets.Count;
    }

    private static void CollectUiRenameTargets(
        GameObject root,
        ICollection<GameObject> renameTargets,
        ICollection<string> replacementNames)
    {
        Transform[] hierarchy = root.GetComponentsInChildren<Transform>(true);
        foreach (Transform transform in hierarchy)
        {
            GameObject current = transform.gameObject;
            if (!ContainsChinese(current.name) ||
                !TryResolveUiName(current.GetComponents<Component>(), out string replacementName))
            {
                continue;
            }

            renameTargets.Add(current);
            replacementNames.Add(replacementName);
        }
    }

    private static void ApplyUiRenames(
        IReadOnlyList<GameObject> renameTargets,
        IReadOnlyList<string> replacementNames)
    {
        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("One-click UI Naming");

        try
        {
            for (int index = 0; index < renameTargets.Count; index++)
            {
                GameObject target = renameTargets[index];
                Undo.RecordObject(target, "One-click UI Naming");
                target.name = replacementNames[index];

                if (PrefabUtility.IsPartOfPrefabInstance(target))
                {
                    PrefabUtility.RecordPrefabInstancePropertyModifications(target);
                }

                EditorUtility.SetDirty(target);
            }
        }
        finally
        {
            Undo.CollapseUndoOperations(undoGroup);
        }
    }

    internal static bool TryResolveUiName(
        IReadOnlyList<Component> components,
        out string resolvedName)
    {
        bool hasImage = false;
        if (components != null)
        {
            foreach (Component component in components)
            {
                if (component is TMP_Text || component is UnityEngine.UI.Text)
                {
                    resolvedName = "Text";
                    return true;
                }

                if (component is Image || component is RawImage)
                {
                    hasImage = true;
                }
            }
        }

        resolvedName = hasImage ? "Image" : null;
        return hasImage;
    }

    private static bool ContainsChinese(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        foreach (char character in value)
        {
            if ((character >= '\u3400' && character <= '\u4dbf') ||
                (character >= '\u4e00' && character <= '\u9fff') ||
                (character >= '\uf900' && character <= '\ufaff'))
            {
                return true;
            }
        }

        return false;
    }

    internal static string BuildHierarchyPath(Transform target)
    {
        var builder = new StringBuilder(target.name);
        Transform current = target.parent;
        while (current != null)
        {
            if (current.name == IgnoredCanvasName)
            {
                current = current.parent;
                continue;
            }

            builder.Insert(0, '/');
            builder.Insert(0, current.name);
            current = current.parent;
        }

        return builder.ToString();
    }

    [Serializable]
    private sealed class UiPositionSizeData
    {
        public int version;
        public Vector3 worldCorner0;
        public Vector3 worldCorner1;
        public Vector3 worldCorner2;
        public Vector3 worldCorner3;
        public Vector3 worldCenter;
        public Vector2 worldSize;

        public UiPositionSizeData()
        {
        }

        public static UiPositionSizeData From(RectTransform target)
        {
            Vector3[] corners = GetWorldCorners(target);
            return new UiPositionSizeData
            {
                version = UiPositionSizeClipboardVersion,
                worldCorner0 = corners[0],
                worldCorner1 = corners[1],
                worldCorner2 = corners[2],
                worldCorner3 = corners[3],
                worldCenter = (corners[0] + corners[1] + corners[2] + corners[3]) * 0.25f,
                worldSize = new Vector2(
                    Vector3.Distance(corners[0], corners[3]),
                    Vector3.Distance(corners[0], corners[1]))
            };
        }
    }

    private readonly struct ChildWorldState
    {
        public readonly Transform Transform;
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;

        public ChildWorldState(Transform transform, Vector3 position, Quaternion rotation)
        {
            Transform = transform;
            Position = position;
            Rotation = rotation;
        }
    }
}
}
