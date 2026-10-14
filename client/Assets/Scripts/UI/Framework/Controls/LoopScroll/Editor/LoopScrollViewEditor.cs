#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MiniGameKit.UI.Controls.Editor
{
    [CustomEditor(typeof(LoopScrollView))]
    public sealed class LoopScrollViewEditor : UnityEditor.Editor
    {
        private static readonly System.Reflection.MethodInfo ForceRebuildLayoutMethod = ResolveForceRebuildLayoutMethod();

        private SerializedProperty _configuredScrollRect;
        private SerializedProperty _configuredContent;
        private SerializedProperty _itemTemplate;
        private SerializedProperty _itemSize;
        private SerializedProperty _estimatedItemSize;
        private SerializedProperty _spacing;
        private SerializedProperty _paddingStart;
        private SerializedProperty _paddingEnd;
        private SerializedProperty _layoutMode;
        private SerializedProperty _direction;
        private SerializedProperty _verticalCrossAxisSizeMode;
        private SerializedProperty _verticalCrossAxisAlignment;
        private SerializedProperty _gridConstraintMode;
        private SerializedProperty _gridConstraintCount;
        private SerializedProperty _gridCellSize;
        private SerializedProperty _gridSpacingCrossAxis;
        private SerializedProperty _gridPaddingCrossAxisStart;
        private SerializedProperty _gridPaddingCrossAxisEnd;
        private SerializedProperty _expandContentSize;
        private SerializedProperty _autoMeasureItemSize;
        private SerializedProperty _forceImmediateLayoutRebuild;
        private SerializedProperty _autoStickToBottom;
        private SerializedProperty _autoStickToBottomThreshold;
        private SerializedProperty _bufferCount;
        private SerializedProperty _preloadCount;
        private SerializedProperty _emptyState;

        [InitializeOnLoadMethod]
        private static void InitializePreviewRefresh()
        {
            PreviewRefreshScheduler.Schedule();
        }

        private void OnEnable()
        {
            _configuredScrollRect = serializedObject.FindProperty("configuredScrollRect");
            _configuredContent = serializedObject.FindProperty("configuredContent");
            _itemTemplate = serializedObject.FindProperty("itemTemplate");
            _itemSize = serializedObject.FindProperty("itemSize");
            _estimatedItemSize = serializedObject.FindProperty("estimatedItemSize");
            _spacing = serializedObject.FindProperty("spacing");
            _paddingStart = serializedObject.FindProperty("paddingStart");
            _paddingEnd = serializedObject.FindProperty("paddingEnd");
            _layoutMode = serializedObject.FindProperty("layoutMode");
            _direction = serializedObject.FindProperty("direction");
            _verticalCrossAxisSizeMode = serializedObject.FindProperty("verticalCrossAxisSizeMode");
            _verticalCrossAxisAlignment = serializedObject.FindProperty("verticalCrossAxisAlignment");
            _gridConstraintMode = serializedObject.FindProperty("gridConstraintMode");
            _gridConstraintCount = serializedObject.FindProperty("gridConstraintCount");
            _gridCellSize = serializedObject.FindProperty("gridCellSize");
            _gridSpacingCrossAxis = serializedObject.FindProperty("gridSpacingCrossAxis");
            _gridPaddingCrossAxisStart = serializedObject.FindProperty("gridPaddingCrossAxisStart");
            _gridPaddingCrossAxisEnd = serializedObject.FindProperty("gridPaddingCrossAxisEnd");
            _expandContentSize = serializedObject.FindProperty("expandContentSize");
            _autoMeasureItemSize = serializedObject.FindProperty("autoMeasureItemSize");
            _forceImmediateLayoutRebuild = serializedObject.FindProperty("forceImmediateLayoutRebuild");
            _autoStickToBottom = serializedObject.FindProperty("autoStickToBottom");
            _autoStickToBottomThreshold = serializedObject.FindProperty("autoStickToBottomThreshold");
            _bufferCount = serializedObject.FindProperty("bufferCount");
            _preloadCount = serializedObject.FindProperty("preloadCount");
            _emptyState = serializedObject.FindProperty("emptyState");
            PreviewRefreshScheduler.Schedule();
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            EditorGUILayout.PropertyField(_configuredScrollRect);
            EditorGUILayout.PropertyField(_configuredContent);
            EditorGUILayout.PropertyField(_itemTemplate);

            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(_layoutMode);
            EditorGUILayout.PropertyField(_direction);

            bool isGrid = (LoopScrollLayoutMode)_layoutMode.enumValueIndex == LoopScrollLayoutMode.Grid;
            bool isVertical = (LoopScrollDirection)_direction.enumValueIndex == LoopScrollDirection.Vertical;

            if (isGrid)
            {
                EditorGUILayout.PropertyField(_spacing, new GUIContent("Main Axis Spacing"));
                EditorGUILayout.PropertyField(_paddingStart, new GUIContent("Main Axis Padding Start"));
                EditorGUILayout.PropertyField(_paddingEnd, new GUIContent("Main Axis Padding End"));
                EditorGUILayout.PropertyField(_gridConstraintMode);
                EditorGUILayout.PropertyField(_gridConstraintCount);
                EditorGUILayout.PropertyField(_gridCellSize);
                EditorGUILayout.PropertyField(_gridSpacingCrossAxis);
                EditorGUILayout.PropertyField(_gridPaddingCrossAxisStart);
                EditorGUILayout.PropertyField(_gridPaddingCrossAxisEnd);
                EditorGUILayout.PropertyField(_expandContentSize);
                EditorGUILayout.PropertyField(_forceImmediateLayoutRebuild);

                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.PropertyField(_autoMeasureItemSize);
                }

                EditorGUILayout.HelpBox("Grid mode only supports fixed-size cells. autoMeasureItemSize is disabled.", MessageType.Info);
            }
            else
            {
                EditorGUILayout.PropertyField(_itemSize);
                EditorGUILayout.PropertyField(_estimatedItemSize);
                EditorGUILayout.PropertyField(_spacing);
                EditorGUILayout.PropertyField(_paddingStart);
                EditorGUILayout.PropertyField(_paddingEnd);
                EditorGUILayout.PropertyField(_expandContentSize);
                EditorGUILayout.PropertyField(_autoMeasureItemSize);
                EditorGUILayout.PropertyField(_forceImmediateLayoutRebuild);

                if (isVertical)
                {
                    EditorGUILayout.PropertyField(_verticalCrossAxisSizeMode);
                    EditorGUILayout.PropertyField(_verticalCrossAxisAlignment);
                }
            }

            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(_autoStickToBottom);
            if (_autoStickToBottom.boolValue)
            {
                EditorGUILayout.PropertyField(_autoStickToBottomThreshold);
            }

            EditorGUILayout.PropertyField(_bufferCount);
            EditorGUILayout.PropertyField(_preloadCount);
            EditorGUILayout.PropertyField(_emptyState);

            if (serializedObject.ApplyModifiedProperties())
            {
                PreviewRefreshScheduler.Schedule();
            }
        }

        private readonly struct RectLayout
        {
            public RectLayout(
                RectTransform target,
                Vector2 anchorMin,
                Vector2 anchorMax,
                Vector2 pivot,
                Vector2 sizeDelta,
                Vector2 anchoredPosition)
            {
                Target = target;
                AnchorMin = anchorMin;
                AnchorMax = anchorMax;
                Pivot = pivot;
                SizeDelta = sizeDelta;
                AnchoredPosition = anchoredPosition;
            }

            public RectTransform Target { get; }
            public Vector2 AnchorMin { get; }
            public Vector2 AnchorMax { get; }
            public Vector2 Pivot { get; }
            public Vector2 SizeDelta { get; }
            public Vector2 AnchoredPosition { get; }
        }

        private readonly struct PreviewSettings
        {
            public PreviewSettings(SerializedObject serializedView)
            {
                Component scrollRect = serializedView.FindProperty("configuredScrollRect").objectReferenceValue as Component;
                Viewport = ResolveViewport(scrollRect);
                Content = serializedView.FindProperty("configuredContent").objectReferenceValue as RectTransform;
                Template = serializedView.FindProperty("itemTemplate").objectReferenceValue as RectTransform;
                ItemSize = Mathf.Max(1f, ResolveItemSize(serializedView.FindProperty("itemSize").floatValue, Template, serializedView.FindProperty("direction").enumValueIndex));
                Spacing = Mathf.Max(0f, serializedView.FindProperty("spacing").floatValue);
                PaddingStart = Mathf.Max(0f, serializedView.FindProperty("paddingStart").floatValue);
                PaddingEnd = Mathf.Max(0f, serializedView.FindProperty("paddingEnd").floatValue);
                LayoutMode = (LoopScrollLayoutMode)serializedView.FindProperty("layoutMode").enumValueIndex;
                Direction = (LoopScrollDirection)serializedView.FindProperty("direction").enumValueIndex;
                VerticalCrossAxisSizeMode = (VerticalCrossAxisSizeMode)serializedView.FindProperty("verticalCrossAxisSizeMode").enumValueIndex;
                VerticalCrossAxisAlignment = (LoopScrollCrossAxisAlignment)serializedView.FindProperty("verticalCrossAxisAlignment").enumValueIndex;
                GridConstraintCount = Mathf.Max(1, serializedView.FindProperty("gridConstraintCount").intValue);
                Vector2 serializedGridCellSize = serializedView.FindProperty("gridCellSize").vector2Value;
                GridCellSize = new Vector2(Mathf.Max(1f, serializedGridCellSize.x), Mathf.Max(1f, serializedGridCellSize.y));
                GridSpacingCrossAxis = Mathf.Max(0f, serializedView.FindProperty("gridSpacingCrossAxis").floatValue);
                GridPaddingCrossAxisStart = Mathf.Max(0f, serializedView.FindProperty("gridPaddingCrossAxisStart").floatValue);
                GridPaddingCrossAxisEnd = Mathf.Max(0f, serializedView.FindProperty("gridPaddingCrossAxisEnd").floatValue);
                ExpandContentSize = serializedView.FindProperty("expandContentSize").boolValue;
                AutoMeasureItemSize = LayoutMode != LoopScrollLayoutMode.Grid && serializedView.FindProperty("autoMeasureItemSize").boolValue;
                ForceImmediateLayoutRebuild = serializedView.FindProperty("forceImmediateLayoutRebuild").boolValue;
            }

            public RectTransform Content { get; }
            public RectTransform Template { get; }
            public RectTransform Viewport { get; }
            public float ItemSize { get; }
            public float Spacing { get; }
            public float PaddingStart { get; }
            public float PaddingEnd { get; }
            public LoopScrollLayoutMode LayoutMode { get; }
            public LoopScrollDirection Direction { get; }
            public VerticalCrossAxisSizeMode VerticalCrossAxisSizeMode { get; }
            public LoopScrollCrossAxisAlignment VerticalCrossAxisAlignment { get; }
            public int GridConstraintCount { get; }
            public Vector2 GridCellSize { get; }
            public float GridSpacingCrossAxis { get; }
            public float GridPaddingCrossAxisStart { get; }
            public float GridPaddingCrossAxisEnd { get; }
            public bool ExpandContentSize { get; }
            public bool AutoMeasureItemSize { get; }
            public bool ForceImmediateLayoutRebuild { get; }

            public bool IsGrid => LayoutMode == LoopScrollLayoutMode.Grid;
            public bool IsVertical => Direction == LoopScrollDirection.Vertical;

            private static RectTransform ResolveViewport(Component scrollRect)
            {
                if (scrollRect == null)
                {
                    return null;
                }

                SerializedObject serializedScrollRect = new SerializedObject(scrollRect);
                SerializedProperty viewport = serializedScrollRect.FindProperty("m_Viewport");
                return viewport != null ? viewport.objectReferenceValue as RectTransform : null;
            }

            private static float ResolveItemSize(float configuredItemSize, RectTransform template, int directionValue)
            {
                if (configuredItemSize > 0f)
                {
                    return configuredItemSize;
                }

                if (template == null)
                {
                    return 100f;
                }

                return (LoopScrollDirection)directionValue == LoopScrollDirection.Vertical
                    ? template.rect.height
                    : template.rect.width;
            }
        }

        [InitializeOnLoad]
        private static class PreviewRefreshScheduler
        {
            private static bool _refreshQueued;

            static PreviewRefreshScheduler()
            {
                EditorApplication.hierarchyChanged += Schedule;
                Undo.undoRedoPerformed += Schedule;
                Undo.postprocessModifications += OnPostprocessModifications;
                Schedule();
            }

            public static void Schedule()
            {
                if (_refreshQueued || Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    return;
                }

                _refreshQueued = true;
                EditorApplication.delayCall += RefreshAll;
            }

            private static UndoPropertyModification[] OnPostprocessModifications(UndoPropertyModification[] modifications)
            {
                Schedule();
                return modifications;
            }

            private static void RefreshAll()
            {
                EditorApplication.delayCall -= RefreshAll;
                _refreshQueued = false;

                if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                {
                    return;
                }

                LoopScrollView[] views = Resources.FindObjectsOfTypeAll<LoopScrollView>();
                for (int i = 0; i < views.Length; i++)
                {
                    LoopScrollView view = views[i];
                    if (view == null
                        || !view.isActiveAndEnabled
                        || EditorUtility.IsPersistent(view)
                        || !view.gameObject.scene.IsValid())
                    {
                        continue;
                    }

                    RefreshPreview(view);
                }
            }
        }

        private static void RefreshPreview(LoopScrollView view)
        {
            SerializedObject serializedView = new SerializedObject(view);
            serializedView.UpdateIfRequiredOrScript();
            PreviewSettings settings = new PreviewSettings(serializedView);
            if (settings.Content == null
                || settings.Viewport == null
                || HasUnsupportedContentLayout(settings.Content))
            {
                return;
            }

            List<RectTransform> items = CollectPreviewItems(settings.Content, settings.Template);
            List<RectLayout> changes = new List<RectLayout>(items.Count + 1);

            AddContentLayout(settings, items, changes);
            if (settings.IsGrid)
            {
                AddGridItemLayouts(settings, items, changes);
            }
            else
            {
                AddLinearItemLayouts(settings, items, changes);
            }

            ApplyLayouts(changes);
        }

        private static List<RectTransform> CollectPreviewItems(RectTransform content, RectTransform template)
        {
            List<RectTransform> items = new List<RectTransform>(content.childCount);
            for (int i = 0; i < content.childCount; i++)
            {
                RectTransform child = content.GetChild(i) as RectTransform;
                if (child == null || child == template || !child.gameObject.activeSelf)
                {
                    continue;
                }

                items.Add(child);
            }

            return items;
        }

        private static void AddContentLayout(PreviewSettings settings, List<RectTransform> items, List<RectLayout> changes)
        {
            Vector2 anchorMin;
            Vector2 anchorMax;
            Vector2 pivot;
            Vector2 sizeDelta;

            if (settings.IsGrid)
            {
                anchorMin = new Vector2(0f, 1f);
                anchorMax = new Vector2(0f, 1f);
                pivot = new Vector2(0f, 1f);

                int groupCount = Mathf.CeilToInt(items.Count / (float)settings.GridConstraintCount);
                float mainAxisSize = settings.PaddingStart + settings.PaddingEnd;
                if (groupCount > 0)
                {
                    mainAxisSize += (groupCount * GetGridMainAxisCellSize(settings))
                                    + (Mathf.Max(0, groupCount - 1) * settings.Spacing);
                }

                mainAxisSize = ResolveExpandedMainAxisSize(settings, mainAxisSize);
                float crossAxisSize = settings.GridPaddingCrossAxisStart
                                      + settings.GridPaddingCrossAxisEnd
                                      + (settings.GridConstraintCount * GetGridCrossAxisCellSize(settings))
                                      + (Mathf.Max(0, settings.GridConstraintCount - 1) * settings.GridSpacingCrossAxis);
                sizeDelta = settings.IsVertical
                    ? new Vector2(Mathf.Max(1f, crossAxisSize), mainAxisSize)
                    : new Vector2(mainAxisSize, Mathf.Max(1f, crossAxisSize));
            }
            else if (settings.IsVertical)
            {
                anchorMin = new Vector2(0f, 1f);
                anchorMax = new Vector2(1f, 1f);
                pivot = new Vector2(0.5f, 1f);
                sizeDelta = new Vector2(settings.Content.sizeDelta.x, CalculateLinearMainAxisSize(settings, items));
            }
            else
            {
                anchorMin = new Vector2(0f, 0.5f);
                anchorMax = new Vector2(0f, 0.5f);
                pivot = new Vector2(0f, 0.5f);
                sizeDelta = new Vector2(CalculateLinearMainAxisSize(settings, items), ResolveCrossSize(settings));
            }

            AddLayoutIfChanged(
                changes,
                new RectLayout(settings.Content, anchorMin, anchorMax, pivot, sizeDelta, Vector2.zero));
        }

        private static float CalculateLinearMainAxisSize(PreviewSettings settings, List<RectTransform> items)
        {
            float totalSize = settings.PaddingStart + settings.PaddingEnd;
            for (int i = 0; i < items.Count; i++)
            {
                totalSize += GetPreviewItemSize(settings, items[i]);
                if (i < items.Count - 1)
                {
                    totalSize += settings.Spacing;
                }
            }

            return ResolveExpandedMainAxisSize(settings, totalSize);
        }

        private static float ResolveExpandedMainAxisSize(PreviewSettings settings, float totalSize)
        {
            if (settings.ExpandContentSize)
            {
                float viewportSize = settings.IsVertical ? settings.Viewport.rect.height : settings.Viewport.rect.width;
                totalSize = Mathf.Max(totalSize, viewportSize + 1f);
            }

            return Mathf.Max(1f, totalSize);
        }

        private static void AddLinearItemLayouts(PreviewSettings settings, List<RectTransform> items, List<RectLayout> changes)
        {
            float offset = settings.PaddingStart;
            float crossSize = ResolveCrossSize(settings);
            for (int i = 0; i < items.Count; i++)
            {
                RectTransform item = items[i];
                float itemSize = GetPreviewItemSize(settings, item);
                RectLayout layout;
                if (settings.IsVertical)
                {
                    if (settings.VerticalCrossAxisSizeMode == VerticalCrossAxisSizeMode.StretchToContent)
                    {
                        layout = new RectLayout(
                            item,
                            new Vector2(0f, 1f),
                            new Vector2(1f, 1f),
                            new Vector2(0.5f, 1f),
                            new Vector2(0f, itemSize),
                            new Vector2(0f, -offset));
                    }
                    else
                    {
                        Vector2 anchor = GetVerticalAlignmentAnchor(settings.VerticalCrossAxisAlignment);
                        float width = item.rect.width > 0.1f ? item.rect.width : crossSize;
                        layout = new RectLayout(
                            item,
                            anchor,
                            anchor,
                            anchor,
                            new Vector2(Mathf.Max(1f, width), itemSize),
                            new Vector2(0f, -offset));
                    }
                }
                else
                {
                    layout = new RectLayout(
                        item,
                        new Vector2(0f, 0.5f),
                        new Vector2(0f, 0.5f),
                        new Vector2(0f, 0.5f),
                        new Vector2(itemSize, crossSize),
                        new Vector2(offset, 0f));
                }

                AddLayoutIfChanged(changes, layout);
                offset += itemSize + settings.Spacing;
            }
        }

        private static void AddGridItemLayouts(PreviewSettings settings, List<RectTransform> items, List<RectLayout> changes)
        {
            for (int i = 0; i < items.Count; i++)
            {
                int groupIndex = i / settings.GridConstraintCount;
                int slotIndex = i % settings.GridConstraintCount;
                float mainAxisOffset = settings.PaddingStart
                                       + (groupIndex * (GetGridMainAxisCellSize(settings) + settings.Spacing));
                float crossAxisOffset = settings.GridPaddingCrossAxisStart
                                        + (slotIndex * (GetGridCrossAxisCellSize(settings) + settings.GridSpacingCrossAxis));
                Vector2 anchoredPosition = settings.IsVertical
                    ? new Vector2(crossAxisOffset, -mainAxisOffset)
                    : new Vector2(mainAxisOffset, -crossAxisOffset);

                AddLayoutIfChanged(
                    changes,
                    new RectLayout(
                        items[i],
                        new Vector2(0f, 1f),
                        new Vector2(0f, 1f),
                        new Vector2(0f, 1f),
                        settings.GridCellSize,
                        anchoredPosition));
            }
        }

        private static float GetPreviewItemSize(PreviewSettings settings, RectTransform item)
        {
            if (!settings.AutoMeasureItemSize || item == null)
            {
                return settings.ItemSize;
            }

            if (settings.ForceImmediateLayoutRebuild)
            {
                ForceRebuildLayoutImmediate(item);
            }

            float measuredSize = settings.IsVertical ? item.rect.height : item.rect.width;
            return Mathf.Max(1f, measuredSize);
        }

        private static float ResolveCrossSize(PreviewSettings settings)
        {
            if (settings.Template != null)
            {
                float templateSize = settings.IsVertical ? settings.Template.rect.width : settings.Template.rect.height;
                if (templateSize > 0f)
                {
                    return templateSize;
                }
            }

            float viewportSize = settings.IsVertical ? settings.Viewport.rect.width : settings.Viewport.rect.height;
            return Mathf.Max(1f, viewportSize);
        }

        private static float GetGridMainAxisCellSize(PreviewSettings settings)
        {
            return settings.IsVertical ? settings.GridCellSize.y : settings.GridCellSize.x;
        }

        private static float GetGridCrossAxisCellSize(PreviewSettings settings)
        {
            return settings.IsVertical ? settings.GridCellSize.x : settings.GridCellSize.y;
        }

        private static Vector2 GetVerticalAlignmentAnchor(LoopScrollCrossAxisAlignment alignment)
        {
            switch (alignment)
            {
                case LoopScrollCrossAxisAlignment.Left:
                    return new Vector2(0f, 1f);
                case LoopScrollCrossAxisAlignment.Right:
                    return new Vector2(1f, 1f);
                default:
                    return new Vector2(0.5f, 1f);
            }
        }

        private static bool HasUnsupportedContentLayout(RectTransform content)
        {
            Component[] components = content.GetComponents<Component>();
            for (int i = 0; i < components.Length; i++)
            {
                System.Type type = components[i] != null ? components[i].GetType() : null;
                while (type != null)
                {
                    if (type.FullName == "UnityEngine.UI.LayoutGroup"
                        || type.FullName == "UnityEngine.UI.ContentSizeFitter")
                    {
                        return true;
                    }

                    type = type.BaseType;
                }
            }

            return false;
        }

        private static void ForceRebuildLayoutImmediate(RectTransform item)
        {
            ForceRebuildLayoutMethod?.Invoke(null, new object[] { item });
            Canvas.ForceUpdateCanvases();
        }

        private static System.Reflection.MethodInfo ResolveForceRebuildLayoutMethod()
        {
            System.Type layoutRebuilderType = System.Type.GetType("UnityEngine.UI.LayoutRebuilder, UnityEngine.UI");
            return layoutRebuilderType?.GetMethod(
                "ForceRebuildLayoutImmediate",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static,
                null,
                new[] { typeof(RectTransform) },
                null);
        }

        private static void AddLayoutIfChanged(List<RectLayout> changes, RectLayout layout)
        {
            RectTransform target = layout.Target;
            if (target == null
                || (Approximately(target.anchorMin, layout.AnchorMin)
                    && Approximately(target.anchorMax, layout.AnchorMax)
                    && Approximately(target.pivot, layout.Pivot)
                    && Approximately(target.sizeDelta, layout.SizeDelta)
                    && Approximately(target.anchoredPosition, layout.AnchoredPosition)))
            {
                return;
            }

            changes.Add(layout);
        }

        private static void ApplyLayouts(List<RectLayout> changes)
        {
            if (changes.Count == 0)
            {
                return;
            }

            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Refresh Loop Scroll Preview");
            Object[] targets = new Object[changes.Count];
            for (int i = 0; i < changes.Count; i++)
            {
                targets[i] = changes[i].Target;
            }

            Undo.RecordObjects(targets, "Refresh Loop Scroll Preview");
            for (int i = 0; i < changes.Count; i++)
            {
                RectLayout layout = changes[i];
                RectTransform target = layout.Target;
                target.anchorMin = layout.AnchorMin;
                target.anchorMax = layout.AnchorMax;
                target.pivot = layout.Pivot;
                target.sizeDelta = layout.SizeDelta;
                target.anchoredPosition = layout.AnchoredPosition;
                EditorUtility.SetDirty(target);

                if (PrefabUtility.IsPartOfPrefabInstance(target))
                {
                    PrefabUtility.RecordPrefabInstancePropertyModifications(target);
                }
            }

            Undo.CollapseUndoOperations(undoGroup);
        }

        private static bool Approximately(Vector2 left, Vector2 right)
        {
            return (left - right).sqrMagnitude <= 0.0001f;
        }
    }
}
#endif
