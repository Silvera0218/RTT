using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MiniGameKit.Editor.Bootstrap
{
    /// <summary>Retains property overrides when ordinary-prefab file IDs become inherited variant IDs.</summary>
    internal sealed class BootstrapSceneOverrides
    {
        private sealed class Entry
        {
            public string targetPath;
            public Type targetType;
            public int targetIndex;
            public PropertyModification modification;
            public string referencePath;
            public Type referenceType;
            public int referenceIndex;
        }

        private readonly List<Entry> entries = new List<Entry>();

        public static BootstrapSceneOverrides Capture(GameObject instance)
        {
            if (PrefabUtility.GetAddedComponents(instance).Count != 0 || PrefabUtility.GetRemovedComponents(instance).Count != 0
                || PrefabUtility.GetAddedGameObjects(instance).Count != 0 || PrefabUtility.GetRemovedGameObjects(instance).Count != 0)
                throw new InvalidOperationException("Bootstrap has structural prefab overrides; apply or migrate those explicitly before bootstrap migration.");
            var result = new BootstrapSceneOverrides();
            GameObject asset = PrefabUtility.GetCorrespondingObjectFromSource(instance);
            foreach (PropertyModification modification in PrefabUtility.GetPropertyModifications(instance) ?? Array.Empty<PropertyModification>())
            {
                if (modification.target == null) throw new InvalidOperationException("Bootstrap contains an unresolved prefab override.");
                var entry = new Entry { modification = modification };
                Describe(modification.target, asset.transform, out entry.targetPath, out entry.targetType, out entry.targetIndex);
                if (entry.targetPath == "UIRoot" && modification.propertyPath.StartsWith("m_LocalScale.", StringComparison.Ordinal)
                    && float.TryParse(modification.value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float scale)
                    && scale == 0) continue;
                Object reference = modification.objectReference;
                Transform referencedTransform = AsTransform(reference);
                if (referencedTransform != null && (referencedTransform == asset.transform || referencedTransform.IsChildOf(asset.transform)))
                    Describe(reference, asset.transform, out entry.referencePath, out entry.referenceType, out entry.referenceIndex);
                else if (referencedTransform != null && !EditorUtility.IsPersistent(reference))
                    throw new InvalidOperationException("Bootstrap override refers to a scene object; migrate that custom reference manually before running this tool.");
                result.entries.Add(entry);
            }
            return result;
        }

        public void Apply(GameObject instance)
        {
            GameObject asset = PrefabUtility.GetCorrespondingObjectFromSource(instance);
            var modifications = new List<PropertyModification>();
            foreach (Entry entry in entries)
            {
                modifications.Add(new PropertyModification
                {
                    target = Resolve(asset.transform, entry.targetPath, entry.targetType, entry.targetIndex),
                    propertyPath = entry.modification.propertyPath,
                    value = entry.modification.value,
                    objectReference = entry.referenceType == null ? entry.modification.objectReference
                        : Resolve(asset.transform, entry.referencePath, entry.referenceType, entry.referenceIndex)
                });
            }
            PrefabUtility.SetPropertyModifications(instance, modifications.ToArray());
        }

        private static void Describe(Object value, Transform root, out string path, out Type type, out int index)
        {
            Transform transform = AsTransform(value);
            if (transform == null || (transform != root && !transform.IsChildOf(root)))
                throw new InvalidOperationException("Unexpected prefab override target: " + value);
            path = AnimationUtility.CalculateTransformPath(transform, root);
            type = value.GetType();
            index = value is Component ? Array.IndexOf(transform.GetComponents(type), value) : 0;
        }

        private static Object Resolve(Transform root, string path, Type type, int index)
        {
            Transform transform = string.IsNullOrEmpty(path) ? root : root.Find(path);
            if (transform == null) throw new InvalidOperationException("Prefab override target no longer exists: " + path);
            if (type == typeof(GameObject)) return transform.gameObject;
            Component[] components = transform.GetComponents(type);
            if (index < 0 || index >= components.Length) throw new InvalidOperationException("Prefab override component no longer exists: " + path);
            return components[index];
        }

        private static Transform AsTransform(Object value) => value is GameObject gameObject ? gameObject.transform : (value as Component)?.transform;
    }
}
