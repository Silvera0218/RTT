using System;
using System.Collections.Generic;
using System.IO;
using AiPsd.PrefabTool.Runtime;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AiPsd.PrefabTool.Editor
{
    internal static class PsdPrefabGenerator
    {
        internal const string DefaultFontAssetPath =
            "Assets/YooAssets/Fonts/RotationGameUIFont SDF.asset";
        private const string LegacyFontAssetPath =
            "Assets/YooAssets/Fonts/MiniGameKitUIFont SDF.asset";

        private static readonly HashSet<string> TypeEchoTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "button",
            "text",
            "image",
            "icon",
            "group",
            "canvas"
        };

        private static readonly HashSet<string> KnownTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "inactive",
            "ignore",
            "skip",
            "template",
            "slice",
            "sliced",
            "raycast",
            "no_raycast",
            "input",
            "scroll",
            "loop_scroll",
            "mask",
            "tab_group",
            "dynamic",
            "runtime",
            "runtime_sprite",
            "anchor_stretch",
            "anchor_top_left",
            "anchor_top",
            "anchor_bottom",
            "anchor_bottom_left",
            "anchor_center",
            "pivot_top_left",
            "pivot_top",
            "pivot_center"
        };

        private const string IgnoreTag = "ignore";
        private const string SkipTag = "skip";
        private const string HelperGeneratedType = "__helper";
        private const string UiLayerName = "UI";
        private static bool warnedMissingUiLayer;

        public static string GeneratePrefab(PsdUiDocument document, string jsonAssetPath, PsdPrefabGenerationOptions options)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            EnsureAssetFolder(options.outputFolder);
            ValidateTags(document);
            ExportedSpriteNamePreparationResult namePreparation = PrepareExportedSpriteNames(document, jsonAssetPath, options);
            Dictionary<string, PsdUiAsset> requiredSprites = Preflight(document, options);
            PrepareSpritesForUi(requiredSprites);
            if (namePreparation.RenamedCount > 0)
            {
                Debug.Log($"PSD Prefab Tool: renamed {namePreparation.RenamedCount} duplicate exported sprite name(s) and wrote them back to '{jsonAssetPath}'.");
            }

            string rootName = GetPrefabName(document, jsonAssetPath, options.prefabName);
            string prefabPath = MakePrefabPath(options.outputFolder, rootName);
            bool updatingExistingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null;
            GameObject root = updatingExistingPrefab
                ? PrefabUtility.LoadPrefabContents(prefabPath)
                : CreateRoot(rootName);

            SyncRoot(root, rootName, updatingExistingPrefab);
            ExistingPrefabIndex existingIndex = new ExistingPrefabIndex(root);
            HashSet<PsdGeneratedMarker> usedGeneratedMarkers = new HashSet<PsdGeneratedMarker>();
            Dictionary<string, RectTransform> nodesByAssetId = new Dictionary<string, RectTransform>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, PsdUiBounds> boundsByAssetId = new Dictionary<string, PsdUiBounds>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, Component> loopScrollByAssetId = new Dictionary<string, Component>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, RectTransform> nodesByLayerPath = new Dictionary<string, RectTransform>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, PsdUiBounds> boundsByLayerPath = new Dictionary<string, PsdUiBounds>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, Component> loopScrollByLayerPath = new Dictionary<string, Component>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, PsdUiAsset> assetsById = BuildAssetsById(document);
            Dictionary<RectTransform, int> nextSiblingIndexByParent = new Dictionary<RectTransform, int>();

            try
            {
                foreach (PsdUiAsset asset in GetGenerationOrder(document))
                {
                    if (asset == null || ShouldSkip(asset))
                    {
                        continue;
                    }

                    RectTransform parent = ResolveParent(asset, nodesByAssetId, nodesByLayerPath, root.transform as RectTransform);
                    PsdUiBounds parentBounds = ResolveParentBounds(asset, boundsByAssetId, boundsByLayerPath, document);
                    GameObject node = FindOrCreateNode(asset, parent, existingIndex, usedGeneratedMarkers);
                    SyncGeneratedNode(node, asset, parent, parentBounds, options);
                    SetNextSibling(node.transform as RectTransform, parent, nextSiblingIndexByParent);
                    MarkGeneratedNode(node, asset, ResolveGeneratedComponentType(asset, options));
                    string layerPath = GetAssetLayerPath(asset);
                    if (!string.IsNullOrEmpty(asset.id))
                    {
                        nodesByAssetId[asset.id] = ResolveChildrenParent(node, asset);
                        boundsByAssetId[asset.id] = asset.bounds;
                    }

                    if (!string.IsNullOrEmpty(layerPath))
                    {
                        nodesByLayerPath[layerPath] = ResolveChildrenParent(node, asset);
                        boundsByLayerPath[layerPath] = asset.bounds;
                    }

                    if (asset.HasTag("loop_scroll"))
                    {
                        Component loopScroll = FindLoopScrollComponent(node);
                        if (loopScroll != null && !string.IsNullOrEmpty(asset.id))
                        {
                            loopScrollByAssetId[asset.id] = loopScroll;
                        }

                        if (loopScroll != null && !string.IsNullOrEmpty(layerPath))
                        {
                            loopScrollByLayerPath[layerPath] = loopScroll;
                        }
                    }

                    if (asset.HasTag("template"))
                    {
                        BindTemplateToNearestLoopScroll(asset, node.transform as RectTransform, loopScrollByAssetId, loopScrollByLayerPath, assetsById);
                    }
                }

                DeleteStaleGeneratedNodes(existingIndex, usedGeneratedMarkers);
                if (updatingExistingPrefab)
                {
                    SetGeneratedNodeLayers(root, ResolveUiLayer());
                }
                else
                {
                    SetLayerRecursively(root, ResolveUiLayer());
                    ValidateNewRuntimePanelRoot(root);
                }

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                if (!updatingExistingPrefab)
                {
                    ValidateSavedRuntimePanelPrefab(prefabPath);
                }

                return prefabPath;
            }
            catch
            {
                if (!updatingExistingPrefab)
                {
                    DeleteNewPrefabIfExists(prefabPath);
                }

                throw;
            }
            finally
            {
                if (updatingExistingPrefab)
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }
        }

        public static SpriteImportSettingsResult ApplySpriteImportSettings(PsdUiDocument document, string jsonAssetPath, PsdPrefabGenerationOptions options)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            ValidateTags(document);
            ExportedSpriteNamePreparationResult namePreparation = PrepareExportedSpriteNames(document, jsonAssetPath, options);
            Dictionary<string, PsdUiAsset> requiredSprites = Preflight(document, options);
            int changedCount = PrepareSpritesForUi(requiredSprites);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return new SpriteImportSettingsResult(requiredSprites.Count, changedCount, namePreparation.RenamedCount);
        }

        public sealed class SpriteImportSettingsResult
        {
            public SpriteImportSettingsResult(int spriteCount, int changedCount, int renamedSpriteCount = 0)
            {
                SpriteCount = spriteCount;
                ChangedCount = changedCount;
                RenamedSpriteCount = renamedSpriteCount;
            }

            public int SpriteCount { get; }

            public int ChangedCount { get; }

            public int RenamedSpriteCount { get; }
        }

        private static void SyncRoot(GameObject root, string rootName, bool updatingExistingPrefab)
        {
            root.name = rootName;
            if (updatingExistingPrefab)
            {
                return;
            }

            RectTransform rect = root.GetComponent<RectTransform>() ?? root.AddComponent<RectTransform>();
            NormalizeRuntimePanelRoot(rect);
            SetLayerRecursively(root, ResolveUiLayer());
        }

        private static GameObject CreateRoot(string rootName)
        {
            GameObject root = new GameObject(rootName, typeof(RectTransform));
            RectTransform rect = root.GetComponent<RectTransform>();
            NormalizeRuntimePanelRoot(rect);
            SetLayerRecursively(root, ResolveUiLayer());

            return root;
        }

        private static GameObject CreateNode(PsdUiAsset asset, RectTransform parent, PsdUiBounds parentBounds, PsdPrefabGenerationOptions options)
        {
            GameObject node = new GameObject(SafeName(asset.name), typeof(RectTransform));
            RectTransform rect = node.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            SyncGeneratedNode(node, asset, parent, parentBounds, options);
            return node;
        }

        private static void NormalizeRuntimePanelRoot(RectTransform rect)
        {
            if (rect == null)
            {
                throw new ArgumentNullException(nameof(rect));
            }

            rect.localPosition = Vector3.zero;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.zero;
        }

        private static int ResolveUiLayer()
        {
            int uiLayer = LayerMask.NameToLayer(UiLayerName);
            if (uiLayer < 0 && !warnedMissingUiLayer)
            {
                warnedMissingUiLayer = true;
                Debug.LogWarning($"PSD Prefab Tool: Unity layer '{UiLayerName}' was not found. Generated prefab layer values were left unchanged.");
            }

            return uiLayer;
        }

        private static void SetLayerRecursively(GameObject root, int layer)
        {
            if (root == null || layer < 0)
            {
                return;
            }

            root.layer = layer;
            Transform transform = root.transform;
            for (int i = 0; i < transform.childCount; i++)
            {
                SetLayerRecursively(transform.GetChild(i).gameObject, layer);
            }
        }

        private static void SetGeneratedNodeLayers(GameObject root, int layer)
        {
            if (root == null || layer < 0)
            {
                return;
            }

            PsdGeneratedMarker[] markers = root.GetComponentsInChildren<PsdGeneratedMarker>(true);
            for (int i = 0; i < markers.Length; i++)
            {
                if (markers[i] != null)
                {
                    markers[i].gameObject.layer = layer;
                }
            }
        }

        private static void ValidateNewRuntimePanelRoot(GameObject root)
        {
            if (root == null)
            {
                throw new InvalidOperationException("PSD Prefab Tool: generated prefab root is null.");
            }

            RectTransform rect = root.GetComponent<RectTransform>();
            if (rect == null)
            {
                throw new InvalidOperationException($"PSD Prefab Tool: generated prefab '{root.name}' is missing RectTransform on root.");
            }

            if (!Approximately(rect.localScale, Vector3.one))
            {
                throw new InvalidOperationException($"PSD Prefab Tool: generated prefab '{root.name}' root scale must be (1,1,1), actual={rect.localScale}.");
            }

            if (!Approximately(rect.anchorMin, Vector2.zero)
                || !Approximately(rect.anchorMax, Vector2.one)
                || !Approximately(rect.pivot, new Vector2(0.5f, 0.5f))
                || !Approximately(rect.anchoredPosition, Vector2.zero)
                || !Approximately(rect.sizeDelta, Vector2.zero))
            {
                throw new InvalidOperationException($"PSD Prefab Tool: generated prefab '{root.name}' root RectTransform must stretch full screen.");
            }

            int uiLayer = ResolveUiLayer();
            if (uiLayer >= 0)
            {
                Transform wrongLayer = FindFirstWrongLayer(root.transform, uiLayer);
                if (wrongLayer != null)
                {
                    throw new InvalidOperationException($"PSD Prefab Tool: generated prefab '{root.name}' contains non-UI layer node: {GetTransformPath(wrongLayer)}.");
                }
            }

            if (root.GetComponent<Canvas>() != null
                || root.GetComponent<CanvasScaler>() != null
                || root.GetComponent<GraphicRaycaster>() != null)
            {
                throw new InvalidOperationException(
                    $"PSD Prefab Tool: newly generated runtime panel '{root.name}' must not contain Canvas, CanvasScaler, or GraphicRaycaster on root.");
            }
        }

        internal static void ValidateSavedRuntimePanelPrefab(string prefabPath)
        {
            GameObject savedRoot = null;
            try
            {
                savedRoot = PrefabUtility.LoadPrefabContents(prefabPath);
                if (savedRoot == null)
                {
                    throw new InvalidOperationException($"PSD Prefab Tool: failed to reload generated prefab '{prefabPath}' for validation.");
                }

                ValidateNewRuntimePanelRoot(savedRoot);
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException(
                    $"PSD Prefab Tool: saved runtime panel validation failed for '{prefabPath}'. The invalid new prefab will be removed. {exception.Message}",
                    exception);
            }
            finally
            {
                if (savedRoot != null)
                {
                    PrefabUtility.UnloadPrefabContents(savedRoot);
                }
            }
        }

        internal static void DeleteNewPrefabIfExists(string prefabPath)
        {
            if (string.IsNullOrWhiteSpace(prefabPath)
                || AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null)
            {
                return;
            }

            AssetDatabase.DeleteAsset(prefabPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static Transform FindFirstWrongLayer(Transform root, int expectedLayer)
        {
            if (root == null)
            {
                return null;
            }

            if (root.gameObject.layer != expectedLayer)
            {
                return root;
            }

            for (int i = 0; i < root.childCount; i++)
            {
                Transform wrong = FindFirstWrongLayer(root.GetChild(i), expectedLayer);
                if (wrong != null)
                {
                    return wrong;
                }
            }

            return null;
        }

        private static string GetTransformPath(Transform transform)
        {
            if (transform == null)
            {
                return string.Empty;
            }

            string path = transform.name;
            Transform current = transform.parent;
            while (current != null)
            {
                path = current.name + "/" + path;
                current = current.parent;
            }

            return path;
        }

        private static bool Approximately(Vector2 a, Vector2 b)
        {
            return Mathf.Approximately(a.x, b.x) && Mathf.Approximately(a.y, b.y);
        }

        private static bool Approximately(Vector3 a, Vector3 b)
        {
            return Mathf.Approximately(a.x, b.x)
                && Mathf.Approximately(a.y, b.y)
                && Mathf.Approximately(a.z, b.z);
        }

        private static GameObject FindOrCreateNode(
            PsdUiAsset asset,
            RectTransform parent,
            ExistingPrefabIndex existingIndex,
            HashSet<PsdGeneratedMarker> usedGeneratedMarkers)
        {
            PsdGeneratedMarker marker = existingIndex.Find(asset, usedGeneratedMarkers);
            if (marker != null)
            {
                usedGeneratedMarkers.Add(marker);
                return marker.gameObject;
            }

            Transform migrated = FindUniqueUnmarkedChild(parent, SafeName(asset.name));
            if (migrated != null)
            {
                return migrated.gameObject;
            }

            GameObject node = new GameObject(SafeName(asset.name), typeof(RectTransform));
            node.transform.SetParent(parent, false);
            return node;
        }

        private static void SyncGeneratedNode(GameObject node, PsdUiAsset asset, RectTransform parent, PsdUiBounds parentBounds, PsdPrefabGenerationOptions options)
        {
            PsdGeneratedMarker existingMarker = node.GetComponent<PsdGeneratedMarker>();
            string previousType = existingMarker != null ? existingMarker.generatedType : string.Empty;
            string[] previousTags = existingMarker != null ? existingMarker.generatedTags : null;
            string componentType = ResolveComponentType(asset);
            string generatedType = ResolveGeneratedComponentType(asset, options);

            RectTransform rect = node.GetComponent<RectTransform>() ?? node.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            node.name = SafeName(asset.name);
            ApplyRectTransform(rect, asset, parentBounds);
            RemoveStaleGeneratedComponents(node, previousType, previousTags, generatedType, asset.tags);
            SyncGeneratedComponents(node, asset, options, componentType);
            ApplyPostCreateTags(node, asset);
        }

        private static void SyncGeneratedComponents(GameObject node, PsdUiAsset asset, PsdPrefabGenerationOptions options, string componentType)
        {
            Image image = null;
            switch (componentType)
            {
                case "canvas":
                    if (node.GetComponent<Canvas>() == null)
                    {
                        node.AddComponent<Canvas>();
                    }

                    if (node.GetComponent<GraphicRaycaster>() == null)
                    {
                        node.AddComponent<GraphicRaycaster>();
                    }
                    break;
                case "button":
                    CreateButton(node, asset, options);
                    break;
                case "text":
                    CreateText(node, asset);
                    break;
                case "image":
                    image = CreateImage(node, asset, options, false, ShouldBindSpriteForImage(asset));
                    break;
                case "icon":
                    image = CreateImage(node, asset, options, false, true);
                    break;
                case "unknown":
                    if (!options.generateUnknownAsContainer)
                    {
                        image = CreateImage(node, asset, options, false, true);
                    }
                    break;
            }

            if (asset.HasTag("input"))
            {
                CreateInputField(node, asset, options);
            }

            if (asset.HasTag("scroll") || asset.HasTag("loop_scroll"))
            {
                CreateScrollRect(node, asset, asset.HasTag("loop_scroll"));
            }

            if (asset.HasTag("mask"))
            {
                CreateMask(node);
            }

            image ??= node.GetComponent<Image>();
            if (image != null)
            {
                ApplyImageTags(image, asset);
            }
        }

        private static void RemoveStaleGeneratedComponents(GameObject node, string previousType, string[] previousTags, string nextType, string[] nextTags)
        {
            GeneratedRequirements previous = GetGeneratedRequirements(previousType, previousTags);
            GeneratedRequirements next = GetGeneratedRequirements(nextType, nextTags);

            if (previous.button && !next.button)
            {
                RemoveComponent<Button>(node);
            }

            if (previous.text && !next.text)
            {
                RemoveComponent<TextMeshProUGUI>(node);
            }

            if (previous.input && !next.input)
            {
                RemoveComponent<TMP_InputField>(node);
                DestroyMarkedHelper(node.transform, "TextArea");
            }

            if (previous.scroll && !next.scroll)
            {
                RemoveComponent<ScrollRect>(node);
                DestroyMarkedHelper(node.transform, "Viewport");
            }

            if (previous.mask && !next.mask)
            {
                RemoveComponent<RectMask2D>(node);
            }

            if (previous.canvas && !next.canvas)
            {
                RemoveComponent<GraphicRaycaster>(node);
                RemoveComponent<Canvas>(node);
            }

            if (previous.loopScroll && !next.loopScroll)
            {
                Type loopScrollType = FindType("UI.LoopScrollView") ?? FindType("LoopScrollView");
                if (loopScrollType != null)
                {
                    Component loopScroll = node.GetComponent(loopScrollType);
                    if (loopScroll != null)
                    {
                        UnityEngine.Object.DestroyImmediate(loopScroll);
                    }
                }
            }

            if (previous.image && !next.image)
            {
                RemoveComponent<Image>(node);
            }
        }

        private static GeneratedRequirements GetGeneratedRequirements(string componentType, string[] tags)
        {
            GeneratedRequirements requirements = new GeneratedRequirements();
            string normalizedType = componentType ?? string.Empty;
            requirements.canvas = string.Equals(normalizedType, "canvas", StringComparison.OrdinalIgnoreCase);
            requirements.button = string.Equals(normalizedType, "button", StringComparison.OrdinalIgnoreCase);
            requirements.text = string.Equals(normalizedType, "text", StringComparison.OrdinalIgnoreCase);
            requirements.image = requirements.button
                || string.Equals(normalizedType, "image", StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalizedType, "icon", StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalizedType, "unknown", StringComparison.OrdinalIgnoreCase)
                || HasTag(tags, "input")
                || HasTag(tags, "scroll")
                || HasTag(tags, "loop_scroll");
            requirements.input = HasTag(tags, "input");
            requirements.scroll = HasTag(tags, "scroll") || HasTag(tags, "loop_scroll");
            requirements.loopScroll = HasTag(tags, "loop_scroll");
            requirements.mask = HasTag(tags, "mask");
            return requirements;
        }

        private static string ResolveGeneratedComponentType(PsdUiAsset asset, PsdPrefabGenerationOptions options)
        {
            string componentType = ResolveComponentType(asset);
            return string.Equals(componentType, "unknown", StringComparison.OrdinalIgnoreCase) && options.generateUnknownAsContainer
                ? "group"
                : componentType;
        }

        private static bool HasTag(string[] tags, string tag)
        {
            if (tags == null)
            {
                return false;
            }

            for (int i = 0; i < tags.Length; i++)
            {
                if (string.Equals(tags[i], tag, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static void RemoveComponent<T>(GameObject node) where T : Component
        {
            T component = node.GetComponent<T>();
            if (component != null)
            {
                UnityEngine.Object.DestroyImmediate(component);
            }
        }

        private static void DestroyMarkedHelper(Transform parent, string name)
        {
            Transform child = parent != null ? parent.Find(name) : null;
            if (child == null)
            {
                return;
            }

            PsdGeneratedMarker marker = child.GetComponent<PsdGeneratedMarker>();
            if (IsHelperMarker(marker))
            {
                DeleteGeneratedNodePreservingManualChildren(marker);
            }
        }

        private sealed class GeneratedRequirements
        {
            public bool canvas;
            public bool button;
            public bool text;
            public bool image;
            public bool input;
            public bool scroll;
            public bool loopScroll;
            public bool mask;
        }

        private static Dictionary<string, PsdUiAsset> BuildAssetsById(PsdUiDocument document)
        {
            Dictionary<string, PsdUiAsset> result = new Dictionary<string, PsdUiAsset>(StringComparer.OrdinalIgnoreCase);
            foreach (PsdUiAsset asset in document.assets)
            {
                if (asset == null || string.IsNullOrEmpty(asset.id) || result.ContainsKey(asset.id))
                {
                    continue;
                }

                result.Add(asset.id, asset);
            }

            return result;
        }

        private static List<PsdUiAsset> GetGenerationOrder(PsdUiDocument document)
        {
            List<PsdUiAsset> original = document.assets ?? new List<PsdUiAsset>();
            if (!HasExplicitHierarchy(original))
            {
                return original;
            }

            Dictionary<string, PsdUiAsset> byId = new Dictionary<string, PsdUiAsset>(StringComparer.OrdinalIgnoreCase);
            Dictionary<PsdUiAsset, int> originalIndex = new Dictionary<PsdUiAsset, int>();
            for (int i = 0; i < original.Count; i++)
            {
                PsdUiAsset asset = original[i];
                if (asset == null || ShouldSkip(asset))
                {
                    continue;
                }

                originalIndex[asset] = i;
                if (!string.IsNullOrEmpty(asset.id) && !byId.ContainsKey(asset.id))
                {
                    byId.Add(asset.id, asset);
                }
            }

            Dictionary<string, List<PsdUiAsset>> childrenByParent = new Dictionary<string, List<PsdUiAsset>>(StringComparer.OrdinalIgnoreCase);
            foreach (PsdUiAsset asset in original)
            {
                if (asset == null || ShouldSkip(asset))
                {
                    continue;
                }

                string parentKey = !string.IsNullOrEmpty(asset.parentId) && byId.ContainsKey(asset.parentId) && !string.Equals(asset.parentId, asset.id, StringComparison.OrdinalIgnoreCase)
                    ? asset.parentId
                    : string.Empty;
                if (!childrenByParent.TryGetValue(parentKey, out List<PsdUiAsset> children))
                {
                    children = new List<PsdUiAsset>();
                    childrenByParent.Add(parentKey, children);
                }

                children.Add(asset);
            }

            foreach (List<PsdUiAsset> siblings in childrenByParent.Values)
            {
                siblings.Sort((left, right) =>
                {
                    int orderCompare = left.order.CompareTo(right.order);
                    return orderCompare != 0 ? orderCompare : originalIndex[left].CompareTo(originalIndex[right]);
                });
            }

            List<PsdUiAsset> ordered = new List<PsdUiAsset>();
            HashSet<string> visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AppendHierarchyChildren(string.Empty, childrenByParent, ordered, visiting, visited);

            foreach (PsdUiAsset asset in original)
            {
                if (asset == null || ShouldSkip(asset) || string.IsNullOrEmpty(asset.id) || visited.Contains(asset.id))
                {
                    continue;
                }

                ordered.Add(asset);
            }

            return ordered;
        }

        private static bool HasExplicitHierarchy(List<PsdUiAsset> assets)
        {
            foreach (PsdUiAsset asset in assets)
            {
                if (asset == null)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(asset.parentId) || asset.order != 0 || !string.IsNullOrEmpty(asset.hierarchyKind))
                {
                    return true;
                }
            }

            return false;
        }

        private static void AppendHierarchyChildren(
            string parentId,
            Dictionary<string, List<PsdUiAsset>> childrenByParent,
            List<PsdUiAsset> ordered,
            HashSet<string> visiting,
            HashSet<string> visited)
        {
            if (!childrenByParent.TryGetValue(parentId ?? string.Empty, out List<PsdUiAsset> children))
            {
                return;
            }

            foreach (PsdUiAsset child in children)
            {
                if (child == null || string.IsNullOrEmpty(child.id) || visited.Contains(child.id) || visiting.Contains(child.id))
                {
                    continue;
                }

                visiting.Add(child.id);
                ordered.Add(child);
                AppendHierarchyChildren(child.id, childrenByParent, ordered, visiting, visited);
                visiting.Remove(child.id);
                visited.Add(child.id);
            }
        }

        private static void SetNextSibling(RectTransform rect, RectTransform parent, Dictionary<RectTransform, int> nextSiblingIndexByParent)
        {
            if (rect == null || parent == null)
            {
                return;
            }

            if (!nextSiblingIndexByParent.TryGetValue(parent, out int nextIndex))
            {
                nextIndex = 0;
            }

            rect.SetSiblingIndex(Mathf.Clamp(nextIndex, 0, parent.childCount - 1));
            nextSiblingIndexByParent[parent] = nextIndex + 1;
        }

        private static Transform FindUniqueUnmarkedChild(RectTransform parent, string name)
        {
            if (parent == null || string.IsNullOrEmpty(name))
            {
                return null;
            }

            Transform match = null;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (!string.Equals(child.name, name, StringComparison.OrdinalIgnoreCase)
                    || child.GetComponent<PsdGeneratedMarker>() != null)
                {
                    continue;
                }

                if (match != null)
                {
                    return null;
                }

                match = child;
            }

            return match;
        }

        private static void MarkGeneratedNode(GameObject node, PsdUiAsset asset, string componentType)
        {
            PsdGeneratedMarker marker = node.GetComponent<PsdGeneratedMarker>() ?? node.AddComponent<PsdGeneratedMarker>();
            marker.hideFlags = HideFlags.HideInInspector;
            marker.assetId = asset.id ?? string.Empty;
            marker.layerPath = GetAssetLayerPath(asset);
            marker.generatedType = componentType ?? string.Empty;
            marker.generatedTags = NormalizeTagsForMarker(asset.tags);
        }

        private static void MarkGeneratedHelper(GameObject node, PsdUiAsset asset, string helperPath)
        {
            PsdGeneratedMarker marker = node.GetComponent<PsdGeneratedMarker>() ?? node.AddComponent<PsdGeneratedMarker>();
            marker.hideFlags = HideFlags.HideInInspector;
            marker.assetId = asset != null ? asset.id ?? string.Empty : string.Empty;
            string ownerPath = GetAssetLayerPath(asset);
            marker.layerPath = string.IsNullOrEmpty(ownerPath) ? helperPath : ownerPath + "/" + helperPath;
            marker.generatedType = HelperGeneratedType;
            marker.generatedTags = NormalizeTagsForMarker(asset != null ? asset.tags : null);
        }

        private static string[] NormalizeTagsForMarker(string[] tags)
        {
            if (tags == null || tags.Length == 0)
            {
                return Array.Empty<string>();
            }

            List<string> normalized = new List<string>();
            for (int i = 0; i < tags.Length; i++)
            {
                string tag = NormalizeTag(tags[i]);
                if (!string.IsNullOrEmpty(tag))
                {
                    normalized.Add(tag);
                }
            }

            return normalized.ToArray();
        }

        private static bool IsHelperMarker(PsdGeneratedMarker marker)
        {
            return marker != null && string.Equals(marker.generatedType, HelperGeneratedType, StringComparison.OrdinalIgnoreCase);
        }

        private static void DeleteStaleGeneratedNodes(ExistingPrefabIndex existingIndex, HashSet<PsdGeneratedMarker> usedGeneratedMarkers)
        {
            foreach (PsdGeneratedMarker marker in existingIndex.GeneratedNodeMarkers)
            {
                if (marker == null || usedGeneratedMarkers.Contains(marker) || IsHelperMarker(marker))
                {
                    continue;
                }

                DeleteGeneratedNodePreservingManualChildren(marker);
            }
        }

        private static void DeleteGeneratedNodePreservingManualChildren(PsdGeneratedMarker marker)
        {
            Transform node = marker.transform;
            Transform parent = node.parent;
            int insertIndex = node.GetSiblingIndex();
            List<Transform> manualChildren = new List<Transform>();
            CollectManualChildrenToPreserve(node, manualChildren);

            for (int i = 0; i < manualChildren.Count; i++)
            {
                Transform child = manualChildren[i];
                child.SetParent(parent, false);
                if (parent != null)
                {
                    child.SetSiblingIndex(Mathf.Clamp(insertIndex + i, 0, parent.childCount - 1));
                }
            }

            UnityEngine.Object.DestroyImmediate(node.gameObject);
        }

        private static void CollectManualChildrenToPreserve(Transform generatedNode, List<Transform> manualChildren)
        {
            for (int i = 0; i < generatedNode.childCount; i++)
            {
                Transform child = generatedNode.GetChild(i);
                if (child.GetComponent<PsdGeneratedMarker>() == null)
                {
                    manualChildren.Add(child);
                    continue;
                }

                CollectManualChildrenToPreserve(child, manualChildren);
            }
        }

        private sealed class ExistingPrefabIndex
        {
            private readonly Dictionary<string, PsdGeneratedMarker> byAssetId = new Dictionary<string, PsdGeneratedMarker>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, PsdGeneratedMarker> byLayerPath = new Dictionary<string, PsdGeneratedMarker>(StringComparer.OrdinalIgnoreCase);

            public ExistingPrefabIndex(GameObject root)
            {
                GeneratedNodeMarkers = new List<PsdGeneratedMarker>();
                PsdGeneratedMarker[] markers = root.GetComponentsInChildren<PsdGeneratedMarker>(true);
                for (int i = 0; i < markers.Length; i++)
                {
                    PsdGeneratedMarker marker = markers[i];
                    if (marker == null || IsHelperMarker(marker))
                    {
                        continue;
                    }

                    GeneratedNodeMarkers.Add(marker);
                    AddUnique(byAssetId, marker.assetId, marker);
                    AddUnique(byLayerPath, marker.layerPath, marker);
                }
            }

            public List<PsdGeneratedMarker> GeneratedNodeMarkers { get; }

            public PsdGeneratedMarker Find(PsdUiAsset asset, HashSet<PsdGeneratedMarker> usedGeneratedMarkers)
            {
                PsdGeneratedMarker marker = FindByKey(byAssetId, asset.id, usedGeneratedMarkers);
                if (marker != null)
                {
                    return marker;
                }

                return FindByKey(byLayerPath, GetAssetLayerPath(asset), usedGeneratedMarkers);
            }

            private static PsdGeneratedMarker FindByKey(Dictionary<string, PsdGeneratedMarker> map, string key, HashSet<PsdGeneratedMarker> usedGeneratedMarkers)
            {
                if (string.IsNullOrEmpty(key) || !map.TryGetValue(key, out PsdGeneratedMarker marker))
                {
                    return null;
                }

                return marker != null && !usedGeneratedMarkers.Contains(marker) ? marker : null;
            }

            private static void AddUnique(Dictionary<string, PsdGeneratedMarker> map, string key, PsdGeneratedMarker marker)
            {
                if (string.IsNullOrEmpty(key))
                {
                    return;
                }

                if (map.ContainsKey(key))
                {
                    map[key] = null;
                    return;
                }

                map.Add(key, marker);
            }
        }

        private static void ApplyRectTransform(RectTransform rect, PsdUiAsset asset, PsdUiBounds parentBounds)
        {
            PsdUiBounds bounds = asset.bounds ?? new PsdUiBounds();
            if (string.IsNullOrWhiteSpace(asset?.anchor) && asset != null && asset.HasTag("anchor_stretch"))
            {
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(Mathf.Max(0, bounds.width), Mathf.Max(0, bounds.height));

                float parentCenterX = parentBounds.x + parentBounds.width * 0.5f;
                float parentCenterY = parentBounds.y + parentBounds.height * 0.5f;
                float assetCenterX = bounds.x + bounds.width * 0.5f;
                float assetCenterY = bounds.y + bounds.height * 0.5f;
                rect.anchoredPosition = new Vector2(assetCenterX - parentCenterX, -(assetCenterY - parentCenterY));
                return;
            }

            string normalizedAnchor = NormalizeAnchor(asset?.anchor);
            if (IsStretchAnchor(normalizedAnchor))
            {
                ApplyStretchRectTransform(rect, normalizedAnchor, bounds, parentBounds);
                return;
            }

            Vector2 anchor = ResolveAnchorVector(asset);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.sizeDelta = new Vector2(Mathf.Max(0, bounds.width), Mathf.Max(0, bounds.height));

            float parentAnchorX = parentBounds.x + parentBounds.width * anchor.x;
            float parentAnchorY = parentBounds.y + parentBounds.height * (1f - anchor.y);
            float assetPivotX = bounds.x + bounds.width * anchor.x;
            float assetPivotY = bounds.y + bounds.height * (1f - anchor.y);

            rect.anchoredPosition = new Vector2(assetPivotX - parentAnchorX, -(assetPivotY - parentAnchorY));
        }

        private static void ApplyStretchRectTransform(RectTransform rect, string anchorCode, PsdUiBounds bounds, PsdUiBounds parentBounds)
        {
            char horizontal = anchorCode.Length > 0 ? anchorCode[0] : 'm';
            char vertical = anchorCode.Length > 1 ? anchorCode[1] : 'm';
            bool stretchX = horizontal == 's';
            bool stretchY = vertical == 's';

            float pivotX = stretchX ? 0.5f : HorizontalAnchorValue(horizontal);
            float pivotY = stretchY ? 0.5f : VerticalAnchorValue(vertical);

            rect.anchorMin = new Vector2(stretchX ? 0f : pivotX, stretchY ? 0f : pivotY);
            rect.anchorMax = new Vector2(stretchX ? 1f : pivotX, stretchY ? 1f : pivotY);
            rect.pivot = new Vector2(pivotX, pivotY);

            float left = bounds.x - parentBounds.x;
            float right = (bounds.x + bounds.width) - (parentBounds.x + parentBounds.width);
            float top = bounds.y - parentBounds.y;
            float bottom = parentBounds.height - top - bounds.height;

            float sizeX = stretchX ? right - left : Mathf.Max(0, bounds.width);
            float sizeY = stretchY ? -top - bottom : Mathf.Max(0, bounds.height);
            float anchoredX = stretchX
                ? left + sizeX * pivotX
                : (bounds.x + bounds.width * pivotX) - (parentBounds.x + parentBounds.width * pivotX);
            float anchoredY = stretchY
                ? bottom + sizeY * pivotY
                : -((bounds.y + bounds.height * (1f - pivotY)) - (parentBounds.y + parentBounds.height * (1f - pivotY)));

            rect.sizeDelta = new Vector2(sizeX, sizeY);
            rect.anchoredPosition = new Vector2(anchoredX, anchoredY);
        }

        private static void CreateButton(GameObject node, PsdUiAsset asset, PsdPrefabGenerationOptions options)
        {
            Image image = CreateImage(node, asset, options, true, true);
            if (image.sprite == null)
            {
                image.color = new Color(1f, 1f, 1f, 0f);
                image.raycastTarget = true;
            }

            Button button = node.GetComponent<Button>() ?? node.AddComponent<Button>();
            button.targetGraphic = image;
        }

        private static Image CreateImage(GameObject node, PsdUiAsset asset, PsdPrefabGenerationOptions options, bool raycastTarget, bool bindSprite)
        {
            Image image = node.GetComponent<Image>() ?? node.AddComponent<Image>();
            image.raycastTarget = raycastTarget;
            image.sprite = null;
            image.type = Image.Type.Simple;
            image.preserveAspect = false;
            image.color = ApplyAssetOpacity(ToUnityColor(asset.imageTint), asset);

            if (bindSprite)
            {
                Sprite sprite = LoadSprite(asset, options);
                if (sprite != null)
                {
                    image.sprite = sprite;
                    image.type = Image.Type.Simple;
                    image.preserveAspect = false;
                }
            }

            return image;
        }

        private static void CreateText(GameObject node, PsdUiAsset asset)
        {
            TextMeshProUGUI text = node.GetComponent<TextMeshProUGUI>() ?? node.AddComponent<TextMeshProUGUI>();
            text.text = asset.text != null ? asset.text.value ?? string.Empty : string.Empty;
            text.raycastTarget = false;
            ApplyFontMapping(text, asset.text != null ? asset.text.fontFamily : string.Empty, GetAssetLabel(asset));

            if (asset.text != null)
            {
                if (asset.text.fontSize > 0)
                {
                    text.fontSize = asset.text.fontSize;
                }

                text.color = ApplyAssetOpacity(ToUnityColor(asset.text.color), asset);
                text.alignment = ToTextAlignment(asset.text.alignment);
            }

            ApplyGraphicRaycastTag(text, asset);
        }

        private static Sprite LoadSprite(PsdUiAsset asset, PsdPrefabGenerationOptions options)
        {
            string spritePath = ResolveSpriteAssetPath(asset, options);
            if (string.IsNullOrEmpty(spritePath))
            {
                return null;
            }

            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
            if (sprite == null)
            {
                Debug.LogWarning($"PSD Prefab Tool: Sprite not found for layer '{GetAssetLabel(asset)}' at '{spritePath}'.");
            }

            return sprite;
        }

        private static ExportedSpriteNamePreparationResult PrepareExportedSpriteNames(
            PsdUiDocument document,
            string jsonAssetPath,
            PsdPrefabGenerationOptions options)
        {
            if (document == null || document.assets == null || document.assets.Count == 0)
            {
                return ExportedSpriteNamePreparationResult.Empty;
            }

            Dictionary<string, HashSet<string>> usedFileNamesByFolder = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> reservedSpritePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int renamedCount = 0;

            foreach (PsdUiAsset asset in document.assets)
            {
                if (!ShouldPrepareExportedSpriteName(asset, options))
                {
                    continue;
                }

                string originalSpritePath = ResolveSpriteCandidateAssetPath(asset, options);
                string folderPath = NormalizeAssetDirectory(originalSpritePath);
                string spriteFileName = ResolveSpriteFileName(asset);
                if (string.IsNullOrEmpty(folderPath) || string.IsNullOrEmpty(spriteFileName))
                {
                    continue;
                }

                if (!usedFileNamesByFolder.TryGetValue(folderPath, out HashSet<string> usedFileNames))
                {
                    usedFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    usedFileNamesByFolder[folderPath] = usedFileNames;
                }

                if (usedFileNames.Add(spriteFileName))
                {
                    reservedSpritePaths.Add(originalSpritePath);
                    continue;
                }

                string newSpriteFileName = CreateUniqueSpriteFileName(spriteFileName, usedFileNames);
                usedFileNames.Add(newSpriteFileName);

                asset.exportName = Path.GetFileNameWithoutExtension(newSpriteFileName);
                string renamedSpritePath = ResolveSpriteCandidateAssetPath(asset, options);
                TryRenameExportedSpriteFile(originalSpritePath, renamedSpritePath, reservedSpritePaths);
                reservedSpritePaths.Add(renamedSpritePath);
                renamedCount++;

                Debug.Log($"PSD Prefab Tool: duplicate exported sprite name '{spriteFileName}' in '{folderPath}' was renamed to '{newSpriteFileName}' for '{GetAssetLabel(asset)}'.");
            }

            if (renamedCount > 0)
            {
                PsdJsonImporter.SaveDocument(jsonAssetPath, document);
                AssetDatabase.Refresh();
            }

            return new ExportedSpriteNamePreparationResult(renamedCount);
        }

        private static bool ShouldPrepareExportedSpriteName(PsdUiAsset asset, PsdPrefabGenerationOptions options)
        {
            return asset != null
                && !ShouldSkip(asset)
                && asset.exportable
                && ShouldBindSpriteDuringGeneration(asset, options);
        }

        private static string NormalizeAssetDirectory(string assetPath)
        {
            string normalizedPath = PsdJsonImporter.NormalizeAssetPath(assetPath ?? string.Empty);
            string folderPath = Path.GetDirectoryName(normalizedPath);
            return PsdJsonImporter.NormalizeAssetPath(folderPath ?? string.Empty).TrimEnd('/');
        }

        private static string CreateUniqueSpriteFileName(string spriteFileName, HashSet<string> usedFileNames)
        {
            string extension = Path.GetExtension(spriteFileName);
            if (string.IsNullOrEmpty(extension))
            {
                extension = ".png";
            }

            string baseName = Path.GetFileNameWithoutExtension(spriteFileName);
            if (string.IsNullOrEmpty(baseName))
            {
                baseName = "sprite";
            }

            int suffix = 1;
            string candidate;
            do
            {
                candidate = $"{baseName}_{suffix}{extension}";
                suffix++;
            }
            while (usedFileNames.Contains(candidate));

            return candidate;
        }

        private static bool TryRenameExportedSpriteFile(string originalSpritePath, string renamedSpritePath, HashSet<string> reservedSpritePaths)
        {
            string normalizedOriginalPath = PsdJsonImporter.NormalizeAssetPath(originalSpritePath ?? string.Empty);
            string normalizedRenamedPath = PsdJsonImporter.NormalizeAssetPath(renamedSpritePath ?? string.Empty);
            if (string.IsNullOrEmpty(normalizedOriginalPath)
                || string.IsNullOrEmpty(normalizedRenamedPath)
                || string.Equals(normalizedOriginalPath, normalizedRenamedPath, StringComparison.OrdinalIgnoreCase)
                || !PsdJsonImporter.IsAssetPathInsideProject(normalizedOriginalPath)
                || !PsdJsonImporter.IsAssetPathInsideProject(normalizedRenamedPath))
            {
                return false;
            }

            if (reservedSpritePaths != null && reservedSpritePaths.Contains(normalizedOriginalPath))
            {
                Debug.LogWarning($"PSD Prefab Tool: did not rename exported sprite file '{normalizedOriginalPath}' because it is already used by an earlier JSON asset. The renamed JSON entry will require '{normalizedRenamedPath}'.");
                return false;
            }

            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(normalizedOriginalPath) == null)
            {
                return false;
            }

            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(normalizedRenamedPath) != null)
            {
                Debug.LogWarning($"PSD Prefab Tool: did not rename exported sprite file '{normalizedOriginalPath}' because target already exists: '{normalizedRenamedPath}'.");
                return false;
            }

            string error = AssetDatabase.RenameAsset(normalizedOriginalPath, Path.GetFileNameWithoutExtension(normalizedRenamedPath));
            if (string.IsNullOrEmpty(error))
            {
                Debug.Log($"PSD Prefab Tool: renamed exported sprite file '{normalizedOriginalPath}' to '{normalizedRenamedPath}'.");
                return true;
            }

            Debug.LogWarning($"PSD Prefab Tool: failed to rename exported sprite file '{normalizedOriginalPath}' to '{normalizedRenamedPath}'. {error}");
            return false;
        }

        private sealed class ExportedSpriteNamePreparationResult
        {
            public static readonly ExportedSpriteNamePreparationResult Empty = new ExportedSpriteNamePreparationResult(0);

            public ExportedSpriteNamePreparationResult(int renamedCount)
            {
                RenamedCount = renamedCount;
            }

            public int RenamedCount { get; }
        }

        private static string ResolveSpriteAssetPath(PsdUiAsset asset, PsdPrefabGenerationOptions options)
        {
            string spriteFileName = ResolveSpriteFileName(asset);
            if (string.IsNullOrEmpty(spriteFileName))
            {
                return string.Empty;
            }

            string legacyCandidate = ResolveSpriteCandidateAssetPath(asset, options);
            if (!string.IsNullOrEmpty(legacyCandidate) && AssetDatabase.LoadAssetAtPath<Sprite>(legacyCandidate) != null)
            {
                return legacyCandidate;
            }

            return string.Empty;
        }

        private static string ResolveSpriteCandidateAssetPath(PsdUiAsset asset, PsdPrefabGenerationOptions options)
        {
            if (asset == null)
            {
                return string.Empty;
            }

            string exportPath = PsdJsonImporter.NormalizeAssetPath(asset.exportPath ?? string.Empty).Trim('/');
            string fileName = ResolveSpriteFileName(asset);
            if (string.IsNullOrEmpty(fileName))
            {
                return string.Empty;
            }

            string candidate = string.IsNullOrEmpty(exportPath) || exportPath == "."
                ? fileName
                : exportPath + "/" + fileName;

            if (!candidate.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            {
                string root = PsdJsonImporter.NormalizeAssetPath(options != null ? options.spriteRootFolder ?? "Assets" : "Assets").TrimEnd('/');
                candidate = root + "/" + candidate;
            }

            return candidate;
        }

        private static string ResolveSpriteFileName(PsdUiAsset asset)
        {
            if (asset == null || (string.IsNullOrEmpty(asset.exportName) && string.IsNullOrEmpty(asset.name)))
            {
                return string.Empty;
            }

            string spriteName = !string.IsNullOrEmpty(asset.exportName) ? asset.exportName : asset.name;
            return spriteName.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? spriteName : spriteName + ".png";
        }

        private static string BuildSpriteLookupDescription(PsdUiAsset asset, PsdPrefabGenerationOptions options)
        {
            string spriteFileName = ResolveSpriteFileName(asset);
            if (string.IsNullOrEmpty(spriteFileName))
            {
                return "empty sprite name";
            }

            List<string> candidates = new List<string>();
            string legacyCandidate = ResolveSpriteCandidateAssetPath(asset, options);
            if (!string.IsNullOrEmpty(legacyCandidate))
            {
                candidates.Add(legacyCandidate);
            }

            return string.Join(", ", candidates);
        }

        private static Dictionary<string, PsdUiAsset> Preflight(PsdUiDocument document, PsdPrefabGenerationOptions options)
        {
            List<string> errors = new List<string>();
            Dictionary<string, PsdUiAsset> spriteAssets = new Dictionary<string, PsdUiAsset>(StringComparer.OrdinalIgnoreCase);
            foreach (PsdUiAsset asset in document.assets)
            {
                if (asset == null || ShouldSkip(asset))
                {
                    continue;
                }

                if (IsZeroSizeButton(asset))
                {
                    Debug.LogWarning($"PSD Prefab Tool: button layer '{GetAssetLabel(asset)}' has zero width or height. It will not receive pointer events unless a valid target graphic is added later.");
                }

                bool shouldBindSprite = ShouldBindSpriteDuringGeneration(asset, options);
                if (!shouldBindSprite)
                {
                    continue;
                }

                string candidate = ResolveSpriteAssetPath(asset, options);
                bool assetExists = !string.IsNullOrEmpty(candidate);
                if (asset.exportable && !assetExists)
                {
                    errors.Add($"Missing exported sprite for layer '{GetAssetLabel(asset)}'. Searched: {BuildSpriteLookupDescription(asset, options)}.");
                    continue;
                }

                if (assetExists)
                {
                    spriteAssets[candidate] = asset;
                }
            }

            if (errors.Count > 0)
            {
                throw new InvalidDataException("PSD prefab preflight failed:\n" + string.Join("\n", errors));
            }

            return spriteAssets;
        }

        private static string GetAssetLabel(PsdUiAsset asset)
        {
            if (asset == null)
            {
                return string.Empty;
            }

            string layerPath = GetAssetLayerPath(asset);
            if (!string.IsNullOrEmpty(layerPath))
            {
                return layerPath;
            }

            if (!string.IsNullOrEmpty(asset.id))
            {
                return asset.id;
            }

            return asset.name ?? string.Empty;
        }

        private static string GetAssetLayerPath(PsdUiAsset asset)
        {
            if (asset == null)
            {
                return string.Empty;
            }

            if (!string.IsNullOrEmpty(asset.layerPath))
            {
                return asset.layerPath;
            }

            return asset.sourceLayerPath ?? string.Empty;
        }

        private static bool IsStructuralLayerPathOwner(PsdUiAsset asset)
        {
            if (asset == null)
            {
                return false;
            }

            string componentType = ResolveComponentType(asset);
            return asset.isContainer
                || string.Equals(componentType, "group", StringComparison.OrdinalIgnoreCase)
                || string.Equals(componentType, "canvas", StringComparison.OrdinalIgnoreCase)
                || asset.HasTag("input")
                || asset.HasTag("scroll")
                || asset.HasTag("loop_scroll")
                || asset.HasTag("mask")
                || asset.HasTag("template");
        }

        private static string JoinAssetIds(List<PsdUiAsset> assets)
        {
            List<string> ids = new List<string>();
            for (int i = 0; i < assets.Count; i++)
            {
                PsdUiAsset asset = assets[i];
                if (asset == null)
                {
                    continue;
                }

                ids.Add(!string.IsNullOrEmpty(asset.id) ? asset.id : asset.name);
            }

            return string.Join(", ", ids);
        }

        private static int PrepareSpritesForUi(Dictionary<string, PsdUiAsset> spriteAssets)
        {
            if (spriteAssets == null || spriteAssets.Count == 0)
            {
                return 0;
            }

            int changedCount = 0;
            bool startedAssetEditing = false;
            try
            {
                AssetDatabase.StartAssetEditing();
                startedAssetEditing = true;
                foreach (KeyValuePair<string, PsdUiAsset> spriteEntry in spriteAssets)
                {
                    string spritePath = spriteEntry.Key;
                    TextureImporter importer = AssetImporter.GetAtPath(spritePath) as TextureImporter;
                    if (importer == null)
                    {
                        continue;
                    }

                    bool changed = false;
                    if (importer.textureType != TextureImporterType.Sprite)
                    {
                        importer.textureType = TextureImporterType.Sprite;
                        changed = true;
                    }

                    if (importer.spriteImportMode != SpriteImportMode.Single)
                    {
                        importer.spriteImportMode = SpriteImportMode.Single;
                        changed = true;
                    }

                    if (!importer.alphaIsTransparency)
                    {
                        importer.alphaIsTransparency = true;
                        changed = true;
                    }

                    if (importer.mipmapEnabled)
                    {
                        importer.mipmapEnabled = false;
                        changed = true;
                    }

                    if (importer.npotScale != TextureImporterNPOTScale.None)
                    {
                        importer.npotScale = TextureImporterNPOTScale.None;
                        changed = true;
                    }

                    if (importer.wrapMode != TextureWrapMode.Clamp)
                    {
                        importer.wrapMode = TextureWrapMode.Clamp;
                        changed = true;
                    }

                    if (importer.filterMode != FilterMode.Bilinear)
                    {
                        importer.filterMode = FilterMode.Bilinear;
                        changed = true;
                    }

                    if (importer.textureCompression != TextureImporterCompression.Uncompressed)
                    {
                        importer.textureCompression = TextureImporterCompression.Uncompressed;
                        changed = true;
                    }

                    if (importer.isReadable)
                    {
                        importer.isReadable = false;
                        changed = true;
                    }

                    if (!importer.sRGBTexture)
                    {
                        importer.sRGBTexture = true;
                        changed = true;
                    }

                    Vector4 spriteBorder = ResolveSpriteBorder(spriteEntry.Value);
                    if (importer.spriteBorder != spriteBorder)
                    {
                        importer.spriteBorder = spriteBorder;
                        changed = true;
                    }

                    if (changed)
                    {
                        importer.SaveAndReimport();
                        changedCount++;
                    }
                }
            }
            finally
            {
                if (startedAssetEditing)
                {
                    AssetDatabase.StopAssetEditing();
                }
            }

            return changedCount;
        }

        private static Vector4 ResolveSpriteBorder(PsdUiAsset asset)
        {
            if (asset == null || asset.sliceBorder == null || !(asset.HasTag("slice") || asset.HasTag("sliced")))
            {
                return Vector4.zero;
            }

            return new Vector4(
                Mathf.Max(0f, asset.sliceBorder.left),
                Mathf.Max(0f, asset.sliceBorder.bottom),
                Mathf.Max(0f, asset.sliceBorder.right),
                Mathf.Max(0f, asset.sliceBorder.top));
        }

        private static RectTransform ResolveParent(
            PsdUiAsset asset,
            Dictionary<string, RectTransform> nodesByAssetId,
            Dictionary<string, RectTransform> nodesByLayerPath,
            RectTransform root)
        {
            if (!string.IsNullOrEmpty(asset.parentId) && nodesByAssetId.TryGetValue(asset.parentId, out RectTransform explicitParent))
            {
                return explicitParent;
            }

            string parentPath = GetParentLayerPath(GetAssetLayerPath(asset));
            while (!string.IsNullOrEmpty(parentPath))
            {
                if (nodesByLayerPath.TryGetValue(parentPath, out RectTransform parent))
                {
                    return parent;
                }

                parentPath = GetParentLayerPath(parentPath);
            }

            return root;
        }

        private static PsdUiBounds ResolveParentBounds(
            PsdUiAsset asset,
            Dictionary<string, PsdUiBounds> boundsByAssetId,
            Dictionary<string, PsdUiBounds> boundsByLayerPath,
            PsdUiDocument document)
        {
            if (!string.IsNullOrEmpty(asset.parentId) && boundsByAssetId.TryGetValue(asset.parentId, out PsdUiBounds explicitBounds) && explicitBounds != null)
            {
                return explicitBounds;
            }

            string parentPath = GetParentLayerPath(GetAssetLayerPath(asset));
            while (!string.IsNullOrEmpty(parentPath))
            {
                if (boundsByLayerPath.TryGetValue(parentPath, out PsdUiBounds bounds) && bounds != null)
                {
                    return bounds;
                }

                parentPath = GetParentLayerPath(parentPath);
            }

            return new PsdUiBounds
            {
                x = 0,
                y = 0,
                width = document.canvas.width,
                height = document.canvas.height
            };
        }

        private static string GetParentLayerPath(string layerPath)
        {
            if (string.IsNullOrEmpty(layerPath))
            {
                return string.Empty;
            }

            int index = layerPath.LastIndexOf('/');
            return index <= 0 ? string.Empty : layerPath.Substring(0, index);
        }

        private static string ResolveComponentType(PsdUiAsset asset)
        {
            string type = asset.type ?? string.Empty;
            if (string.Equals(type, "button", StringComparison.OrdinalIgnoreCase))
            {
                return "button";
            }

            if (string.Equals(type, "text", StringComparison.OrdinalIgnoreCase))
            {
                return "text";
            }

            if (string.Equals(type, "canvas", StringComparison.OrdinalIgnoreCase))
            {
                return "canvas";
            }

            if (string.Equals(type, "icon", StringComparison.OrdinalIgnoreCase))
            {
                return "icon";
            }

            if (string.Equals(type, "image", StringComparison.OrdinalIgnoreCase))
            {
                return "image";
            }

            if (asset.isContainer || string.Equals(type, "group", StringComparison.OrdinalIgnoreCase))
            {
                return "group";
            }

            return string.IsNullOrEmpty(type) ? "unknown" : type.ToLowerInvariant();
        }

        private static bool ShouldSkip(PsdUiAsset asset)
        {
            return asset.HasTag(IgnoreTag) || asset.HasTag(SkipTag);
        }

        private static Vector2 ResolveAnchorVector(PsdUiAsset asset)
        {
            string anchor = NormalizeAnchor(asset?.anchor);
            if (string.IsNullOrEmpty(anchor) && string.IsNullOrWhiteSpace(asset?.anchor))
            {
                anchor = ResolveLegacyAnchorTag(asset);
            }

            switch (anchor)
            {
                case "lt":
                    return new Vector2(0f, 1f);
                case "lm":
                    return new Vector2(0f, 0.5f);
                case "ld":
                    return new Vector2(0f, 0f);
                case "mt":
                    return new Vector2(0.5f, 1f);
                case "md":
                    return new Vector2(0.5f, 0f);
                case "rt":
                    return new Vector2(1f, 1f);
                case "rm":
                    return new Vector2(1f, 0.5f);
                case "rd":
                    return new Vector2(1f, 0f);
                default:
                    return new Vector2(0.5f, 0.5f);
            }
        }

        private static string NormalizeAnchor(string anchor)
        {
            if (string.IsNullOrWhiteSpace(anchor))
            {
                return string.Empty;
            }

            string value = anchor.Trim().ToLowerInvariant();
            switch (value)
            {
                case "lt":
                case "lm":
                case "ld":
                case "mt":
                case "mm":
                case "md":
                case "rt":
                case "rm":
                case "rd":
                case "st":
                case "sm":
                case "sd":
                case "ls":
                case "ms":
                case "rs":
                case "ss":
                    return value;
                default:
                    return string.Empty;
            }
        }

        private static bool IsStretchAnchor(string anchor)
        {
            return !string.IsNullOrEmpty(anchor)
                && anchor.Length == 2
                && (anchor[0] == 's' || anchor[1] == 's');
        }

        private static float HorizontalAnchorValue(char value)
        {
            switch (value)
            {
                case 'l':
                    return 0f;
                case 'r':
                    return 1f;
                default:
                    return 0.5f;
            }
        }

        private static float VerticalAnchorValue(char value)
        {
            switch (value)
            {
                case 't':
                    return 1f;
                case 'd':
                    return 0f;
                default:
                    return 0.5f;
            }
        }

        private static string ResolveLegacyAnchorTag(PsdUiAsset asset)
        {
            if (asset == null)
            {
                return "mm";
            }

            if (asset.HasTag("anchor_top_left") || asset.HasTag("pivot_top_left"))
            {
                return "lt";
            }

            if (asset.HasTag("anchor_top") || asset.HasTag("pivot_top"))
            {
                return "mt";
            }

            if (asset.HasTag("anchor_bottom_left"))
            {
                return "ld";
            }

            if (asset.HasTag("anchor_bottom"))
            {
                return "md";
            }

            return "mm";
        }

        private static bool ShouldBindSpriteForImage(PsdUiAsset asset)
        {
            string type = asset?.type ?? string.Empty;
            if (!string.Equals(type, "image", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return asset.exportable
                && !asset.HasTag("dynamic")
                && !asset.HasTag("runtime")
                && !asset.HasTag("runtime_sprite");
        }

        private static bool ShouldBindSpriteDuringGeneration(PsdUiAsset asset, PsdPrefabGenerationOptions options)
        {
            if (asset == null)
            {
                return false;
            }

            string componentType = ResolveComponentType(asset);
            switch (componentType)
            {
                case "button":
                case "icon":
                    return true;
                case "image":
                    return ShouldBindSpriteForImage(asset);
                case "unknown":
                    return options != null && !options.generateUnknownAsContainer;
                default:
                    return asset.HasTag("input") && ShouldBindSpriteForImage(asset);
            }
        }

        private static bool IsZeroSizeButton(PsdUiAsset asset)
        {
            if (asset == null || !string.Equals(asset.type, "button", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            PsdUiBounds bounds = asset.bounds;
            return bounds == null || bounds.width <= 0f || bounds.height <= 0f;
        }

        private static void ApplyPostCreateTags(GameObject node, PsdUiAsset asset)
        {
            node.SetActive(!(asset.HasTag("inactive") || asset.HasTag("template")));
        }

        private static void ApplyImageTags(Image image, PsdUiAsset asset)
        {
            if (asset.HasTag("slice") || asset.HasTag("sliced"))
            {
                image.type = Image.Type.Sliced;
            }

            ApplyGraphicRaycastTag(image, asset);
        }

        private static void ApplyGraphicRaycastTag(Graphic graphic, PsdUiAsset asset)
        {
            if (asset.HasTag("raycast"))
            {
                graphic.raycastTarget = true;
            }
            else if (asset.HasTag("no_raycast"))
            {
                graphic.raycastTarget = false;
            }
        }

        private static void CreateInputField(GameObject node, PsdUiAsset asset, PsdPrefabGenerationOptions options)
        {
            Image targetImage = node.GetComponent<Image>() ?? CreateImage(node, asset, options, true, ShouldBindSpriteForImage(asset));
            targetImage.raycastTarget = true;
            string fontFamily = asset.text != null ? asset.text.fontFamily : string.Empty;

            TMP_InputField inputField = node.GetComponent<TMP_InputField>() ?? node.AddComponent<TMP_InputField>();
            RectTransform root = node.GetComponent<RectTransform>();
            RectTransform textArea = EnsureChildRect(root, "TextArea");
            MarkGeneratedHelper(textArea.gameObject, asset, "TextArea");
            textArea.anchorMin = Vector2.zero;
            textArea.anchorMax = Vector2.one;
            textArea.offsetMin = new Vector2(10f, 4f);
            textArea.offsetMax = new Vector2(-10f, -4f);

            TextMeshProUGUI text = EnsureTextChild(textArea, "Text", string.Empty);
            MarkGeneratedHelper(text.gameObject, asset, "TextArea/Text");
            text.alignment = TextAlignmentOptions.Left;
            text.raycastTarget = false;
            ApplyFontMapping(text, fontFamily, GetAssetLabel(asset));
            Stretch(text.rectTransform);

            TextMeshProUGUI placeholder = EnsureTextChild(textArea, "Placeholder", asset.text != null ? asset.text.value : string.Empty);
            MarkGeneratedHelper(placeholder.gameObject, asset, "TextArea/Placeholder");
            placeholder.color = new Color(1f, 1f, 1f, 0.35f);
            placeholder.alignment = TextAlignmentOptions.Left;
            placeholder.raycastTarget = false;
            ApplyFontMapping(placeholder, fontFamily, GetAssetLabel(asset));
            Stretch(placeholder.rectTransform);

            inputField.targetGraphic = targetImage;
            inputField.textViewport = textArea;
            inputField.textComponent = text;
            inputField.placeholder = placeholder;
        }

        private static void CreateScrollRect(GameObject node, PsdUiAsset asset, bool loopScroll)
        {
            Image background = node.GetComponent<Image>();
            if (background == null)
            {
                background = node.AddComponent<Image>();
                background.color = new Color(1f, 1f, 1f, 0.01f);
            }

            background.raycastTarget = true;

            ScrollRect scrollRect = node.GetComponent<ScrollRect>() ?? node.AddComponent<ScrollRect>();
            RectTransform root = node.GetComponent<RectTransform>();
            RectTransform viewport = EnsureChildRect(root, "Viewport");
            MarkGeneratedHelper(viewport.gameObject, asset, "Viewport");
            Stretch(viewport);
            RectMask2D rectMask = viewport.GetComponent<RectMask2D>() ?? viewport.gameObject.AddComponent<RectMask2D>();
            rectMask.enabled = true;

            RectTransform content = EnsureChildRect(viewport, "Content");
            MarkGeneratedHelper(content.gameObject, asset, "Viewport/Content");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            scrollRect.viewport = viewport;
            scrollRect.content = content;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.inertia = false;

            if (loopScroll)
            {
                AddLoopScrollViewIfAvailable(node, scrollRect, content);
            }
        }

        private static void AddLoopScrollViewIfAvailable(GameObject node, ScrollRect scrollRect, RectTransform content)
        {
            Type loopScrollType = FindType("UI.LoopScrollView") ?? FindType("LoopScrollView");
            if (loopScrollType == null || node.GetComponent(loopScrollType) != null)
            {
                if (loopScrollType == null)
                {
                    Debug.LogWarning($"PSD Prefab Tool: loop_scroll tag found on '{node.name}', but UI.LoopScrollView type was not found. Generated a normal ScrollRect instead.");
                }

                return;
            }

            Component loopScroll = node.AddComponent(loopScrollType);
            SetSerializedObjectReference(loopScroll, "configuredScrollRect", scrollRect);
            SetSerializedObjectReference(loopScroll, "configuredContent", content);
            RectTransform item = content.Find("Item") as RectTransform;
            if (item != null)
            {
                SetSerializedObjectReference(loopScroll, "itemTemplate", item);
            }
        }

        private static Component FindLoopScrollComponent(GameObject node)
        {
            Type loopScrollType = FindType("UI.LoopScrollView") ?? FindType("LoopScrollView");
            return loopScrollType != null ? node.GetComponent(loopScrollType) : null;
        }

        private static RectTransform ResolveChildrenParent(GameObject node, PsdUiAsset asset)
        {
            if (asset.HasTag("scroll") || asset.HasTag("loop_scroll"))
            {
                RectTransform content = node.transform.Find("Viewport/Content") as RectTransform;
                if (content != null)
                {
                    return content;
                }
            }

            return node.transform as RectTransform;
        }

        private static void BindTemplateToNearestLoopScroll(
            PsdUiAsset asset,
            RectTransform template,
            Dictionary<string, Component> loopScrollByAssetId,
            Dictionary<string, Component> loopScrollByLayerPath,
            Dictionary<string, PsdUiAsset> assetsById)
        {
            if (template == null || asset == null)
            {
                return;
            }

            string parentId = asset.parentId;
            while (!string.IsNullOrEmpty(parentId))
            {
                if (loopScrollByAssetId.TryGetValue(parentId, out Component loopScroll) && loopScroll != null)
                {
                    SetSerializedObjectReference(loopScroll, "itemTemplate", template);
                    return;
                }

                parentId = assetsById.TryGetValue(parentId, out PsdUiAsset parent) ? parent.parentId : string.Empty;
            }

            string parentPath = GetParentLayerPath(GetAssetLayerPath(asset));
            while (!string.IsNullOrEmpty(parentPath))
            {
                if (loopScrollByLayerPath.TryGetValue(parentPath, out Component loopScroll) && loopScroll != null)
                {
                    SetSerializedObjectReference(loopScroll, "itemTemplate", template);
                    return;
                }

                parentPath = GetParentLayerPath(parentPath);
            }
        }

        private static Type FindType(string fullName)
        {
            foreach (System.Reflection.Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName);
                if (type != null)
                {
                    return type;
                }
            }

            return null;
        }

        private static void SetSerializedObjectReference(Component component, string propertyName, UnityEngine.Object value)
        {
            SerializedObject serializedObject = new SerializedObject(component);
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            if (property != null)
            {
                property.objectReferenceValue = value;
                serializedObject.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void CreateMask(GameObject node)
        {
            if (node.GetComponent<RectMask2D>() == null)
            {
                node.AddComponent<RectMask2D>();
            }
        }

        private static RectTransform EnsureChildRect(RectTransform parent, string name)
        {
            Transform existing = parent.Find(name);
            if (existing != null)
            {
                return existing as RectTransform ?? existing.gameObject.AddComponent<RectTransform>();
            }

            GameObject child = new GameObject(name, typeof(RectTransform));
            RectTransform rect = child.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static TextMeshProUGUI EnsureTextChild(RectTransform parent, string name, string value)
        {
            RectTransform rect = EnsureChildRect(parent, name);
            TextMeshProUGUI text = rect.GetComponent<TextMeshProUGUI>() ?? rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.text = value ?? string.Empty;
            return text;
        }

        private static void ApplyFontMapping(TextMeshProUGUI text, string fontFamily, string assetLabel)
        {
            TMP_FontAsset fontAsset = ResolveFontAsset(fontFamily, assetLabel);
            if (fontAsset != null)
            {
                text.font = fontAsset;
            }
        }

        private static TMP_FontAsset ResolveFontAsset(string fontFamily, string assetLabel)
        {
            string targetPath = ResolveFontAssetPath(fontFamily);
            TMP_FontAsset fontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(targetPath);
            if (fontAsset == null)
            {
                throw new FileNotFoundException(
                    $"PSD Prefab Tool: Required TMP font asset was not found for '{assetLabel}'.",
                    targetPath);
            }

            return fontAsset;
        }

        internal static string ResolveFontAssetPath(string fontFamily)
        {
            return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(DefaultFontAssetPath) != null
                ? DefaultFontAssetPath
                : LegacyFontAssetPath;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.zero;
        }

        private static void ValidateTags(PsdUiDocument document)
        {
            foreach (PsdUiAsset asset in document.assets)
            {
                if (asset?.tags == null)
                {
                    continue;
                }

                foreach (string rawTag in asset.tags)
                {
                    string tag = NormalizeTag(rawTag);
                    if (string.IsNullOrEmpty(tag))
                    {
                        continue;
                    }

                    if (TypeEchoTags.Contains(tag))
                    {
                        Debug.LogWarning($"PSD Prefab Tool: tag '{tag}' on '{GetAssetLabel(asset)}' duplicates JSON type data and is ignored. Use asset.type instead.");
                        continue;
                    }

                    if (IsStructuredTag(tag))
                    {
                        continue;
                    }

                    if (!KnownTags.Contains(tag))
                    {
                        Debug.LogWarning($"PSD Prefab Tool: unknown tag '{tag}' on '{GetAssetLabel(asset)}'. It will not affect prefab generation.");
                    }
                }
            }
        }

        private static bool IsStructuredTag(string tag)
        {
            return tag.StartsWith("bind:", StringComparison.OrdinalIgnoreCase) || tag.StartsWith("field:", StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeTag(string tag)
        {
            return string.IsNullOrWhiteSpace(tag) ? string.Empty : tag.Trim();
        }

        private static Color ToUnityColor(PsdUiColor color)
        {
            if (color == null)
            {
                return Color.white;
            }

            return new Color(NormalizeColorChannel(color.r), NormalizeColorChannel(color.g), NormalizeColorChannel(color.b), NormalizeColorChannel(color.a));
        }

        private static Color ApplyAssetOpacity(Color color, PsdUiAsset asset)
        {
            color.a *= ResolveAssetOpacity(asset);
            return color;
        }

        private static float ResolveAssetOpacity(PsdUiAsset asset)
        {
            if (asset == null || float.IsNaN(asset.opacity) || float.IsInfinity(asset.opacity))
            {
                return 1f;
            }

            return Mathf.Clamp01(asset.opacity);
        }

        private static float NormalizeColorChannel(float value)
        {
            return value > 1f ? Mathf.Clamp01(value / 255f) : Mathf.Clamp01(value);
        }

        private static TextAlignmentOptions ToTextAlignment(string alignment)
        {
            if (string.IsNullOrEmpty(alignment))
            {
                return TextAlignmentOptions.Center;
            }

            string value = alignment.ToLowerInvariant();
            if (value.Contains("left"))
            {
                return TextAlignmentOptions.Left;
            }

            if (value.Contains("right"))
            {
                return TextAlignmentOptions.Right;
            }

            if (value.Contains("justify"))
            {
                return TextAlignmentOptions.Justified;
            }

            return TextAlignmentOptions.Center;
        }

        public static string NormalizePrefabName(string prefabName)
        {
            return string.IsNullOrWhiteSpace(prefabName)
                ? string.Empty
                : SafeName(prefabName.Trim());
        }

        private static string GetPrefabName(PsdUiDocument document, string jsonAssetPath, string prefabName)
        {
            string overrideName = NormalizePrefabName(prefabName);
            if (!string.IsNullOrEmpty(overrideName))
            {
                return overrideName;
            }

            string sourceName = !string.IsNullOrEmpty(document.psd) ? Path.GetFileNameWithoutExtension(document.psd) : Path.GetFileNameWithoutExtension(jsonAssetPath);
            return SafeName(sourceName);
        }

        private static string SafeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "GeneratedPrefab";
            }

            foreach (char invalid in Path.GetInvalidFileNameChars())
            {
                value = value.Replace(invalid, '_');
            }

            return value;
        }

        private static string MakePrefabPath(string outputFolder, string rootName)
        {
            string folder = PsdJsonImporter.NormalizeAssetPath(outputFolder).TrimEnd('/');
            return $"{folder}/{rootName}.prefab";
        }

        private static void EnsureAssetFolder(string folderPath)
        {
            string normalized = PsdJsonImporter.NormalizeAssetPath(folderPath).Trim('/');
            if (string.IsNullOrEmpty(normalized) || !PsdJsonImporter.IsAssetPathInsideProject(normalized))
            {
                throw new InvalidOperationException("Output folder must be inside the Unity Assets folder.");
            }

            string[] parts = normalized.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }
    }
}
