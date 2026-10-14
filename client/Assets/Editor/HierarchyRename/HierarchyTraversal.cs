using System.Collections.Generic;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HierarchyRename.Editor
{
internal static class HierarchyTraversal
{
    internal static IReadOnlyList<GameObject> BuildCurrentOrder()
    {
        PrefabStage prefabStage = PrefabStageUtility.GetCurrentPrefabStage();
        GameObject prefabRoot = prefabStage != null ? prefabStage.prefabContentsRoot : null;
        var scenes = new List<Scene>(SceneManager.sceneCount);
        for (int index = 0; index < SceneManager.sceneCount; index++)
        {
            scenes.Add(SceneManager.GetSceneAt(index));
        }

        return BuildOrder(prefabRoot, scenes);
    }

    internal static IReadOnlyList<GameObject> BuildOrder(
        GameObject prefabRoot,
        IReadOnlyList<Scene> loadedScenes)
    {
        if (prefabRoot != null)
        {
            return BuildDepthFirstOrder(new[] { prefabRoot });
        }

        var roots = new List<GameObject>();
        if (loadedScenes != null)
        {
            for (int sceneIndex = 0; sceneIndex < loadedScenes.Count; sceneIndex++)
            {
                Scene scene = loadedScenes[sceneIndex];
                if (!scene.IsValid() || !scene.isLoaded || EditorSceneManager.IsPreviewScene(scene))
                {
                    continue;
                }

                roots.AddRange(scene.GetRootGameObjects());
            }
        }

        return BuildDepthFirstOrder(roots);
    }

    internal static IReadOnlyList<GameObject> BuildDepthFirstOrder(
        IReadOnlyList<GameObject> roots)
    {
        var order = new List<GameObject>();
        if (roots == null || roots.Count == 0)
        {
            return order;
        }

        var pending = new Stack<GameObject>(roots.Count);
        for (int rootIndex = roots.Count - 1; rootIndex >= 0; rootIndex--)
        {
            GameObject root = roots[rootIndex];
            if (root != null)
            {
                pending.Push(root);
            }
        }

        while (pending.Count > 0)
        {
            GameObject current = pending.Pop();
            if (current == null)
            {
                continue;
            }

            order.Add(current);
            Transform transform = current.transform;
            for (int childIndex = transform.childCount - 1; childIndex >= 0; childIndex--)
            {
                Transform child = transform.GetChild(childIndex);
                if (child != null)
                {
                    pending.Push(child.gameObject);
                }
            }
        }

        return order;
    }

    internal static bool TryGetAdjacent(
        IReadOnlyList<GameObject> order,
        int currentInstanceId,
        int direction,
        out GameObject adjacent)
    {
        adjacent = null;
        if (order == null || order.Count == 0 || (direction != -1 && direction != 1))
        {
            return false;
        }

        for (int index = 0; index < order.Count; index++)
        {
            GameObject current = order[index];
            if (current == null || current.GetInstanceID() != currentInstanceId)
            {
                continue;
            }

            for (int adjacentIndex = index + direction;
                 adjacentIndex >= 0 && adjacentIndex < order.Count;
                 adjacentIndex += direction)
            {
                GameObject candidate = order[adjacentIndex];
                if (candidate != null)
                {
                    adjacent = candidate;
                    return true;
                }
            }

            return false;
        }

        return false;
    }
}
}
