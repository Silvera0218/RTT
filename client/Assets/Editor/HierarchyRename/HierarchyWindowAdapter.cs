using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace HierarchyRename.Editor
{
internal static class HierarchyWindowAdapter
{
    private const string HierarchyWindowTypeName = "UnityEditor.SceneHierarchyWindow";

    private static readonly Type hierarchyWindowType =
        typeof(EditorWindow).Assembly.GetType(HierarchyWindowTypeName, false);

    private static readonly MethodInfo frameObjectMethod = hierarchyWindowType?.GetMethod(
        "FrameObject",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
        null,
        new[] { typeof(int), typeof(bool) },
        null);

    private static bool failureLogged;

    internal static bool InternalApiAvailable =>
        hierarchyWindowType != null && frameObjectMethod != null;

    internal static bool IsHierarchyWindow(EditorWindow window)
    {
        return window != null &&
               hierarchyWindowType != null &&
               hierarchyWindowType.IsInstanceOfType(window);
    }

    internal static bool TryFrameObject(EditorWindow window, int instanceId)
    {
        if (!IsHierarchyWindow(window) || frameObjectMethod == null)
        {
            LogFailureOnce("UnityEditor.SceneHierarchyWindow.FrameObject(int, bool) is unavailable.");
            return false;
        }

        try
        {
            frameObjectMethod.Invoke(window, new object[] { instanceId, false });
            window.Repaint();
            return true;
        }
        catch (Exception exception)
        {
            LogFailureOnce($"Could not frame hierarchy object {instanceId}. {exception.GetBaseException().Message}");
            return false;
        }
    }

    private static void LogFailureOnce(string message)
    {
        if (failureLogged)
        {
            return;
        }

        failureLogged = true;
        Debug.LogError($"[Hierarchy Rename] {message} Rename navigation was left unchanged.");
    }
}
}
