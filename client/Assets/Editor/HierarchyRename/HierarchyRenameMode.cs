using UnityEditor;
using UnityEngine;

namespace HierarchyRename.Editor
{
[InitializeOnLoad]
internal static class HierarchyRenameMode
{
    private const string MenuPath = "MiniGameKit/UI/Hierarchy Rename Mode";
    private const string SessionKey = "HierarchyRename.Editor.ModeEnabled";
    private const string ControlNamePrefix = "HierarchyRename.Editor.Name.";
    private const float IconWidth = 16f;
    private const float RightPadding = 2f;

    private static readonly HierarchyRenameSession session = new HierarchyRenameSession();

    private static bool modeEnabled;
    private static bool focusRequested;
    private static bool navigationInProgress;
    private static EditorWindow editingWindow;

    static HierarchyRenameMode()
    {
        modeEnabled = SessionState.GetBool(SessionKey, false);

        EditorApplication.hierarchyWindowItemOnGUI -= OnHierarchyItemGui;
        EditorApplication.hierarchyWindowItemOnGUI += OnHierarchyItemGui;
        EditorApplication.update -= OnEditorUpdate;
        EditorApplication.update += OnEditorUpdate;
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        EditorApplication.quitting -= CommitAndStopEditing;
        EditorApplication.quitting += CommitAndStopEditing;
        Selection.selectionChanged -= OnSelectionChanged;
        Selection.selectionChanged += OnSelectionChanged;
        AssemblyReloadEvents.beforeAssemblyReload -= CommitAndStopEditing;
        AssemblyReloadEvents.beforeAssemblyReload += CommitAndStopEditing;

        EditorApplication.delayCall += RestoreMenuState;
    }

    [MenuItem(MenuPath, false, 2000)]
    private static void ToggleMode()
    {
        if (modeEnabled)
        {
            CommitAndStopEditing();
            SetModeEnabled(false);
            Debug.Log("[Hierarchy Rename] Mode disabled.");
            return;
        }

        SetModeEnabled(true);
        Debug.Log("[Hierarchy Rename] Mode enabled for this editor session.");
        TryBeginFromFocusedHierarchy();
    }

    [MenuItem(MenuPath, true)]
    private static bool ValidateToggleMode()
    {
        Menu.SetChecked(MenuPath, modeEnabled);
        return true;
    }

    private static void SetModeEnabled(bool enabled)
    {
        modeEnabled = enabled;
        SessionState.SetBool(SessionKey, enabled);
        Menu.SetChecked(MenuPath, enabled);
        EditorApplication.RepaintHierarchyWindow();
    }

    private static void RestoreMenuState()
    {
        Menu.SetChecked(MenuPath, modeEnabled);
        if (modeEnabled)
        {
            TryBeginFromFocusedHierarchy();
        }
    }

    private static void OnHierarchyItemGui(int instanceId, Rect selectionRect)
    {
        if (!CanEditInCurrentEditorState())
        {
            return;
        }

        GameObject item = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
        if (item == null)
        {
            return;
        }

        HandleSelectedRowClick(item, selectionRect);

        if (!session.IsEditing ||
            session.Target != item ||
            Selection.activeGameObject != item ||
            EditorWindow.focusedWindow != editingWindow)
        {
            return;
        }

        DrawRenameField(instanceId, selectionRect);
    }

    private static void HandleSelectedRowClick(GameObject item, Rect selectionRect)
    {
        if (session.IsEditing && session.Target == item)
        {
            return;
        }

        Event currentEvent = Event.current;
        if (currentEvent == null ||
            currentEvent.type != EventType.MouseDown ||
            currentEvent.button != 0 ||
            !selectionRect.Contains(currentEvent.mousePosition) ||
            Selection.activeGameObject != item)
        {
            return;
        }

        EditorApplication.delayCall += () =>
        {
            if (CanBeginEditing(item, EditorWindow.focusedWindow))
            {
                BeginEditing(item, EditorWindow.focusedWindow);
            }
        };
    }

    private static void DrawRenameField(int instanceId, Rect selectionRect)
    {
        string controlName = ControlNamePrefix + instanceId;
        Event currentEvent = Event.current;
        bool ownsKeyboard = GUI.GetNameOfFocusedControl() == controlName;

        if (ownsKeyboard && TryHandleRenameKey(currentEvent))
        {
            return;
        }

        Rect textRect = selectionRect;
        textRect.xMin += IconWidth;
        textRect.xMax -= RightPadding;

        GUI.SetNextControlName(controlName);
        EditorGUI.BeginChangeCheck();
        string draftName = EditorGUI.TextField(textRect, session.DraftName);
        if (EditorGUI.EndChangeCheck())
        {
            session.UpdateDraft(draftName);
        }

        if (!focusRequested || currentEvent.type != EventType.Repaint)
        {
            return;
        }

        EditorGUI.FocusTextInControl(controlName);
        EditorGUIUtility.editingTextField = true;
        TextEditor textEditor = GUIUtility.GetStateObject(
            typeof(TextEditor),
            GUIUtility.keyboardControl) as TextEditor;
        textEditor?.SelectAll();
        focusRequested = false;
    }

    private static bool TryHandleRenameKey(Event currentEvent)
    {
        if (currentEvent == null ||
            currentEvent.type != EventType.KeyDown ||
            currentEvent.alt ||
            currentEvent.control ||
            currentEvent.command ||
            currentEvent.shift)
        {
            return false;
        }

        switch (currentEvent.keyCode)
        {
            case KeyCode.Escape:
                ReleaseTextKeyboardFocus();
                session.Cancel();
                StopEditingState();
                currentEvent.Use();
                return true;

            case KeyCode.Return:
            case KeyCode.KeypadEnter:
                ReleaseTextKeyboardFocus();
                session.Commit();
                StopEditingState();
                currentEvent.Use();
                return true;

            case KeyCode.UpArrow:
                Navigate(-1);
                currentEvent.Use();
                return true;

            case KeyCode.DownArrow:
                Navigate(1);
                currentEvent.Use();
                return true;

            default:
                return false;
        }
    }

    private static void Navigate(int direction)
    {
        GameObject currentTarget = session.Target;
        if (currentTarget == null)
        {
            return;
        }

        if (!HierarchyTraversal.TryGetAdjacent(
                HierarchyTraversal.BuildCurrentOrder(),
                currentTarget.GetInstanceID(),
                direction,
                out GameObject adjacent))
        {
            EditorApplication.Beep();
            return;
        }

        EditorWindow hierarchyWindow = editingWindow;
        if (!HierarchyWindowAdapter.TryFrameObject(hierarchyWindow, adjacent.GetInstanceID()))
        {
            return;
        }

        ReleaseTextKeyboardFocus();
        session.Commit();
        navigationInProgress = true;
        try
        {
            Selection.activeGameObject = adjacent;
        }
        finally
        {
            navigationInProgress = false;
        }

        BeginEditing(adjacent, hierarchyWindow);
        EditorApplication.delayCall += () =>
        {
            if (CanBeginEditing(adjacent, hierarchyWindow) &&
                Selection.activeGameObject == adjacent &&
                session.IsEditing &&
                session.Target == adjacent)
            {
                editingWindow = hierarchyWindow;
                focusRequested = true;
                EditorApplication.RepaintHierarchyWindow();
            }
        };
    }

    private static void OnSelectionChanged()
    {
        if (navigationInProgress)
        {
            return;
        }

        GameObject selectedObject = Selection.activeGameObject;
        if (session.IsEditing && session.Target != selectedObject)
        {
            session.Commit();
            StopEditingState();
        }

        EditorWindow focusedWindow = EditorWindow.focusedWindow;
        if (CanBeginEditing(selectedObject, focusedWindow))
        {
            BeginEditing(selectedObject, focusedWindow);
        }
    }

    private static void TryBeginFromFocusedHierarchy()
    {
        GameObject selectedObject = Selection.activeGameObject;
        EditorWindow focusedWindow = EditorWindow.focusedWindow;
        if (CanBeginEditing(selectedObject, focusedWindow))
        {
            BeginEditing(selectedObject, focusedWindow);
        }
    }

    private static bool CanBeginEditing(GameObject gameObject, EditorWindow window)
    {
        return gameObject != null &&
               CanEditInCurrentEditorState() &&
               Selection.objects.Length == 1 &&
               HierarchyWindowAdapter.IsHierarchyWindow(window);
    }

    private static bool CanEditInCurrentEditorState()
    {
        return modeEnabled &&
               !EditorApplication.isPlaying &&
               !EditorApplication.isPlayingOrWillChangePlaymode;
    }

    private static void BeginEditing(GameObject gameObject, EditorWindow hierarchyWindow)
    {
        if (session.IsEditing && session.Target != gameObject)
        {
            session.Commit();
        }

        session.Begin(gameObject);
        editingWindow = hierarchyWindow;
        focusRequested = true;
        EditorApplication.RepaintHierarchyWindow();
    }

    private static void OnEditorUpdate()
    {
        if (!session.IsEditing)
        {
            return;
        }

        if (!CanEditInCurrentEditorState() ||
            Selection.objects.Length != 1 ||
            Selection.activeGameObject != session.Target ||
            EditorWindow.focusedWindow != editingWindow ||
            !HierarchyWindowAdapter.IsHierarchyWindow(EditorWindow.focusedWindow))
        {
            CommitAndStopEditing();
        }
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode ||
            state == PlayModeStateChange.EnteredPlayMode)
        {
            CommitAndStopEditing();
        }
    }

    private static void CommitAndStopEditing()
    {
        if (session.IsEditing)
        {
            session.Commit();
        }

        StopEditingState();
    }

    private static void StopEditingState()
    {
        editingWindow = null;
        focusRequested = false;
        EditorApplication.RepaintHierarchyWindow();
    }

    private static void ReleaseTextKeyboardFocus()
    {
        GUI.FocusControl(null);
        EditorGUIUtility.editingTextField = false;
    }
}
}
