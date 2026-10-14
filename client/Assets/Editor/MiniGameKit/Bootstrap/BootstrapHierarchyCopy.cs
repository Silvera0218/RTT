using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MiniGameKit.Editor.Bootstrap
{
    /// <summary>Copies authored hierarchy data onto an inherited skeleton and remaps internal references.</summary>
    internal static class BootstrapHierarchyCopy
    {
        public static void Copy(GameObject source, GameObject destination)
        {
            var map = new Dictionary<Object, Object>();
            CreateMap(source.transform, destination.transform, map);
            foreach (KeyValuePair<Object, Object> pair in map)
            {
                if (!(pair.Key is Component component)) continue;
                var serialized = new SerializedObject(pair.Value);
                var authored = new SerializedObject(component);
                SerializedProperty property = authored.GetIterator();
                if (property.Next(true))
                {
                    do
                    {
                        // Preserve Unity's ownership and prefab correspondence on the destination.
                        if (property.name == "m_GameObject" || property.name == "m_Father"
                            || property.name == "m_Children" || property.name == "m_RootOrder"
                            || property.name == "m_CorrespondingSourceObject" || property.name == "m_PrefabInstance"
                            || property.name == "m_PrefabAsset" || property.name == "m_ObjectHideFlags"
                            || property.name == "m_Script") continue;
                        serialized.CopyFromSerializedProperty(property);
                    } while (property.Next(false));
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
                SerializedProperty iterator = serialized.GetIterator();
                while (iterator.Next(true))
                {
                    if (iterator.propertyType != SerializedPropertyType.ObjectReference) continue;
                    Object reference = iterator.objectReferenceValue;
                    if (reference != null && map.TryGetValue(reference, out Object replacement))
                        iterator.objectReferenceValue = replacement;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.RecordPrefabInstancePropertyModifications(pair.Value);
            }
        }

        private static void CreateMap(Transform source, Transform destination, IDictionary<Object, Object> map)
        {
            map.Add(source.gameObject, destination.gameObject);
            destination.gameObject.layer = source.gameObject.layer;
            destination.gameObject.tag = source.gameObject.tag;
            destination.gameObject.SetActive(source.gameObject.activeSelf);
            GameObjectUtility.SetStaticEditorFlags(destination.gameObject, GameObjectUtility.GetStaticEditorFlags(source.gameObject));
            PrefabUtility.RecordPrefabInstancePropertyModifications(destination.gameObject);
            var typeCounts = new Dictionary<Type, int>();
            foreach (Component component in source.GetComponents<Component>())
            {
                if (component == null) throw new InvalidOperationException("Missing script in product prefab: " + source.name);
                Type type = component.GetType();
                typeCounts.TryGetValue(type, out int index);
                Component[] candidates = destination.GetComponents(type);
                Component target = index < candidates.Length ? candidates[index] : destination.gameObject.AddComponent(type);
                if (target == null) throw new InvalidOperationException("Cannot copy component: " + type.FullName);
                map.Add(component, target);
                typeCounts[type] = index + 1;
            }
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 0; index < source.childCount; index++)
            {
                Transform child = source.GetChild(index);
                if (!names.Add(child.name)) throw new InvalidOperationException("Duplicate sibling name prevents safe prefab migration: " + child.name);
                Transform match = destination.Find(child.name);
                if (match == null)
                {
                    var created = child is RectTransform
                        ? new GameObject(child.name, typeof(RectTransform)) : new GameObject(child.name);
                    match = created.transform;
                    match.SetParent(destination, false);
                }
                match.SetSiblingIndex(index);
                CreateMap(child, match, map);
            }
        }
    }
}
