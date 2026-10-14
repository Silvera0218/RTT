using UnityEditor;
using UnityEngine;

namespace HierarchyRename.Editor
{
internal sealed class HierarchyRenameSession
{
    private GameObject target;
    private string originalName;
    private string draftName;

    internal bool IsEditing => target != null;

    internal GameObject Target => target;

    internal string DraftName => draftName ?? string.Empty;

    internal void Begin(GameObject gameObject)
    {
        if (gameObject == null)
        {
            Cancel();
            return;
        }

        target = gameObject;
        originalName = gameObject.name;
        draftName = originalName;
    }

    internal void UpdateDraft(string value)
    {
        if (!IsEditing)
        {
            return;
        }

        draftName = value ?? string.Empty;
    }

    internal bool Commit()
    {
        GameObject commitTarget = target;
        string committedOriginalName = originalName;
        string committedDraftName = draftName ?? string.Empty;
        Clear();

        if (commitTarget == null || committedOriginalName == committedDraftName)
        {
            return false;
        }

        Undo.RecordObject(commitTarget, "Rename GameObject");
        commitTarget.name = committedDraftName;
        if (PrefabUtility.IsPartOfPrefabInstance(commitTarget))
        {
            PrefabUtility.RecordPrefabInstancePropertyModifications(commitTarget);
        }

        EditorUtility.SetDirty(commitTarget);
        EditorApplication.RepaintHierarchyWindow();
        return true;
    }

    internal void Cancel()
    {
        Clear();
        EditorApplication.RepaintHierarchyWindow();
    }

    private void Clear()
    {
        target = null;
        originalName = null;
        draftName = null;
    }
}
}
