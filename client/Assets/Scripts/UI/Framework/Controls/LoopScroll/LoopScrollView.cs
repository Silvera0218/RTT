using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit.UI.Controls
{
    public sealed class LoopScrollView : MonoBehaviour
    {
        private const float DefaultSmoothScrollDuration = 0.2f;

        private enum CachedItemSizeSource
        {
            Estimated,
            Provider,
            Measured
        }

        private readonly struct ScrollAnchor
        {
            public ScrollAnchor(int index, float offsetInItem)
            {
                Index = index;
                OffsetInItem = offsetInItem;
                IsValid = true;
            }

            public int Index { get; }
            public float OffsetInItem { get; }
            public bool IsValid { get; }
        }

        [Serializable]
        private sealed class RootBinderAdapter : ILoopScrollAdapter
        {
            private Action<RectTransform, int> _bindItem;
            private Action<RectTransform> _recycleItem;

            public RootBinderAdapter(int count, Action<RectTransform, int> bindItem, Action<RectTransform> recycleItem)
            {
                Count = Mathf.Max(0, count);
                _bindItem = bindItem;
                _recycleItem = recycleItem;
            }

            public int Count { get; private set; }
            public Type DataType => typeof(int);

            public void Bind(ScrollCellBase cell, int index)
            {
                _bindItem?.Invoke(cell != null ? cell.RectTransform : null, index);
            }

            public void Unbind(ScrollCellBase cell)
            {
                _recycleItem?.Invoke(cell != null ? cell.RectTransform : null);
            }

            public void InsertObject(int index, object data)
            {
                Count++;
            }

            public void RemoveAt(int index)
            {
                Count = Mathf.Max(0, Count - 1);
            }

            public void Clear()
            {
                Count = 0;
            }
        }

        private interface ILoopScrollAdapter
        {
            int Count { get; }
            Type DataType { get; }
            void Bind(ScrollCellBase cell, int index);
            void Unbind(ScrollCellBase cell);
            void InsertObject(int index, object data);
            void RemoveAt(int index);
            void Clear();
        }

        private sealed class LoopScrollAdapter<T> : ILoopScrollAdapter
        {
            private readonly IDataProvider<T> _provider;
            private readonly ICellBinder<T> _binder;

            public LoopScrollAdapter(IDataProvider<T> provider, ICellBinder<T> binder)
            {
                _provider = provider;
                _binder = binder;
            }

            public int Count => _provider != null ? _provider.Count : 0;
            public Type DataType => typeof(T);

            public void Bind(ScrollCellBase cell, int index)
            {
                _binder?.Bind(cell, index, _provider.GetItem(index));
            }

            public void Unbind(ScrollCellBase cell)
            {
                _binder?.Unbind(cell);
            }

            public void InsertObject(int index, object data)
            {
                if (!(data is T typed))
                {
                    throw new InvalidOperationException($"LoopScrollView expected data type {typeof(T).Name} but got {data?.GetType().Name ?? "null"}.");
                }

                _provider.Insert(index, typed);
            }

            public void RemoveAt(int index)
            {
                _provider.RemoveAt(index);
            }

            public void Clear()
            {
                _provider.Clear();
            }
        }

        private readonly Dictionary<int, ScrollCellBase> _visibleCells = new Dictionary<int, ScrollCellBase>();
        private readonly List<int> _indexBuffer = new List<int>();

        [Header("基础引用")]
        [SerializeField] private ScrollRect configuredScrollRect;
        [SerializeField] private RectTransform configuredContent;
        [SerializeField] private RectTransform itemTemplate;

        [Header("布局配置")]
        [SerializeField] private float itemSize = 100f;
        [SerializeField] private float estimatedItemSize = 100f;
        [SerializeField] private float spacing;
        [SerializeField] private float paddingStart;
        [SerializeField] private float paddingEnd;
        [SerializeField] private LoopScrollLayoutMode layoutMode = LoopScrollLayoutMode.Linear;
        [SerializeField] private LoopScrollDirection direction = LoopScrollDirection.Vertical;
        [SerializeField] private VerticalCrossAxisSizeMode verticalCrossAxisSizeMode = VerticalCrossAxisSizeMode.KeepSelfWidth;
        [SerializeField] private LoopScrollCrossAxisAlignment verticalCrossAxisAlignment = LoopScrollCrossAxisAlignment.Center;
        [SerializeField] private LoopScrollGridConstraintMode gridConstraintMode = LoopScrollGridConstraintMode.FixedColumnCount;
        [SerializeField] private int gridConstraintCount = 1;
        [SerializeField] private Vector2 gridCellSize = new Vector2(100f, 100f);
        [SerializeField] private float gridSpacingCrossAxis;
        [SerializeField] private float gridPaddingCrossAxisStart;
        [SerializeField] private float gridPaddingCrossAxisEnd;
        [SerializeField] private bool expandContentSize = true;
        [SerializeField] private bool autoMeasureItemSize;
        [SerializeField] private bool forceImmediateLayoutRebuild = true;

        [Header("自动吸附到底部")]
        [Tooltip("是否启用自动吸附到底部。默认关闭，需要列表使用方主动配置；仅对纵向列表生效。")]
        [SerializeField] private bool autoStickToBottom;
        [Tooltip("底部判定阈值。纵向列表的 ScrollRect.verticalNormalizedPosition 小于等于该值时，认为当前接近底部。")]
        [SerializeField] private float autoStickToBottomThreshold = 0.1f;

        [Header("复用配置")]
        [SerializeField] private int bufferCount = 2;
        [SerializeField] private int preloadCount = 4;

        [Header("空列表")]
        [SerializeField] private GameObject emptyState;

        private ScrollRect _scrollRect;
        private RectTransform _viewport;
        private RectTransform _content;
        private RectTransform _template;
        private RecyclePool _pool;
        private Func<RectTransform, ScrollCellBase> _cellFactory;
        private Func<int, float> _itemSizeProvider;
        private ILoopScrollAdapter _adapter;
        private Coroutine _scrollRoutine;
        private GameObject _emptyState;
        private float _itemSize;
        private float _estimatedItemSize;
        private float _crossSize;
        private float _spacing;
        private float _paddingStart;
        private float _paddingEnd;
        private int _bufferCount;
        private LoopScrollLayoutMode _layoutMode;
        private VerticalCrossAxisSizeMode _verticalCrossAxisSizeMode;
        private LoopScrollCrossAxisAlignment _verticalCrossAxisAlignment;
        private LoopScrollGridConstraintMode _gridConstraintMode;
        private int _gridConstraintCount;
        private Vector2 _gridCellSize;
        private float _gridSpacingCrossAxis;
        private float _gridPaddingCrossAxisStart;
        private float _gridPaddingCrossAxisEnd;
        private bool _expandContentSize;
        private bool _autoMeasureItemSize;
        private bool _forceImmediateLayoutRebuild;
        private bool _autoStickToBottom;
        private float _autoStickToBottomThreshold;
        private bool _initialized;
        private bool _autoMeasureTemplateWarningLogged;
        private bool _unsupportedContentLayoutWarningLogged;
        private readonly List<float> _itemSizes = new List<float>();
        private readonly List<CachedItemSizeSource> _itemSizeSources = new List<CachedItemSizeSource>();
        private readonly List<float> _itemOffsets = new List<float>();
        private readonly List<float> _groupOffsets = new List<float>();
        private float _measuredItemSizeTotal;
        private int _measuredItemSizeCount;

        public LoopScrollDirection Direction { get; private set; } = LoopScrollDirection.Vertical;
        public LoopScrollLayoutMode LayoutMode { get; private set; } = LoopScrollLayoutMode.Linear;

        public bool IsGridLayout => LayoutMode == LoopScrollLayoutMode.Grid;

        private void Reset()
        {
            AutoAssignReferences();
        }

        private void Awake()
        {
            EnsureConfigured();
        }


        public void EnsureConfigured()
        {
            if (_initialized)
            {
                return;
            }

            AutoAssignReferences();
            SanitizeSerializedLayoutSettings();
            if (configuredScrollRect == null)
            {
                return;
            }

            RectTransform resolvedContent = configuredContent != null ? configuredContent : configuredScrollRect.content;
            if (resolvedContent == null)
            {
                return;
            }

            RectTransform resolvedTemplate = itemTemplate != null ? itemTemplate
                : !UnityEngine.Application.isPlaying ? FindTemplateFallback() : null;
            if (resolvedTemplate == null)
            {
                if (UnityEngine.Application.isPlaying)
                    throw new InvalidOperationException("LoopScrollView requires a serialized itemTemplate: " + name);
                if (autoMeasureItemSize)
                {
                    LogAutoMeasureTemplateWarning("autoMeasureItemSize is enabled but itemTemplate is missing. LoopScrollView cannot derive an initial variable item size from layout.");
                }

                return;
            }

            itemTemplate = resolvedTemplate;
            _template = resolvedTemplate;
            Initialize(
                configuredScrollRect,
                resolvedContent,
                parent => TemplateRootCell.CreateFromTemplate(parent, itemTemplate),
                ResolveItemSize(resolvedTemplate),
                spacing,
                paddingStart,
                paddingEnd,
                bufferCount,
                emptyState,
                preloadCount,
                layoutMode,
                direction,
                verticalCrossAxisSizeMode,
                verticalCrossAxisAlignment,
                gridConstraintMode,
                gridConstraintCount,
                gridCellSize,
                gridSpacingCrossAxis,
                gridPaddingCrossAxisStart,
                gridPaddingCrossAxisEnd,
                expandContentSize,
                estimatedItemSize,
                autoMeasureItemSize,
                forceImmediateLayoutRebuild);

            itemTemplate.gameObject.SetActive(false);
            _autoStickToBottom = autoStickToBottom;
            _autoStickToBottomThreshold = Mathf.Clamp01(autoStickToBottomThreshold);
        }

        public void Initialize(
            ScrollRect scrollRect,
            RectTransform content,
            Func<RectTransform, ScrollCellBase> cellFactory,
            float itemSize,
            float spacing = 0f,
            float paddingStart = 0f,
            float paddingEnd = 0f,
            int bufferCount = 2,
            GameObject emptyState = null,
            int preloadCount = 4,
            LoopScrollLayoutMode layoutMode = LoopScrollLayoutMode.Linear,
            LoopScrollDirection direction = LoopScrollDirection.Vertical,
            VerticalCrossAxisSizeMode verticalCrossAxisSizeMode = VerticalCrossAxisSizeMode.KeepSelfWidth,
            LoopScrollCrossAxisAlignment verticalCrossAxisAlignment = LoopScrollCrossAxisAlignment.Center,
            LoopScrollGridConstraintMode gridConstraintMode = LoopScrollGridConstraintMode.FixedColumnCount,
            int gridConstraintCount = 1,
            Vector2? gridCellSize = null,
            float gridSpacingCrossAxis = 0f,
            float gridPaddingCrossAxisStart = 0f,
            float gridPaddingCrossAxisEnd = 0f,
            bool expandContentSize = true,
            float estimatedItemSize = 0f,
            bool autoMeasureItemSize = false,
            bool forceImmediateLayoutRebuild = true)
        {
            Vector2 resolvedGridCellSize = gridCellSize ?? new Vector2(100f, 100f);
            configuredScrollRect = scrollRect;
            configuredContent = content;
            this.itemSize = itemSize;
            this.estimatedItemSize = estimatedItemSize;
            this.spacing = spacing;
            this.paddingStart = paddingStart;
            this.paddingEnd = paddingEnd;
            this.bufferCount = bufferCount;
            this.preloadCount = preloadCount;
            this.layoutMode = layoutMode;
            this.direction = direction;
            this.verticalCrossAxisSizeMode = verticalCrossAxisSizeMode;
            this.verticalCrossAxisAlignment = verticalCrossAxisAlignment;
            this.gridConstraintMode = gridConstraintMode;
            this.gridConstraintCount = gridConstraintCount;
            this.gridCellSize = resolvedGridCellSize;
            this.gridSpacingCrossAxis = gridSpacingCrossAxis;
            this.gridPaddingCrossAxisStart = gridPaddingCrossAxisStart;
            this.gridPaddingCrossAxisEnd = gridPaddingCrossAxisEnd;
            this.expandContentSize = expandContentSize;
            this.emptyState = emptyState;
            this.autoMeasureItemSize = autoMeasureItemSize;
            this.forceImmediateLayoutRebuild = forceImmediateLayoutRebuild;
            SanitizeSerializedLayoutSettings();

            _scrollRect = scrollRect ?? throw new ArgumentNullException(nameof(scrollRect));
            _viewport = scrollRect.viewport != null ? scrollRect.viewport : throw new InvalidOperationException("LoopScrollView requires ScrollRect.viewport.");
            _content = content ?? throw new ArgumentNullException(nameof(content));
            _cellFactory = cellFactory ?? throw new ArgumentNullException(nameof(cellFactory));
            bool resolvedAutoMeasureItemSize = layoutMode == LoopScrollLayoutMode.Grid ? false : autoMeasureItemSize;
            _forceImmediateLayoutRebuild = forceImmediateLayoutRebuild;
            _itemSize = Mathf.Max(1f, itemSize);
            _estimatedItemSize = ResolveInitialItemSize(_template, direction, resolvedAutoMeasureItemSize, _itemSize, estimatedItemSize);
            _crossSize = ResolveCrossSize(_template, direction, _viewport);
            _spacing = Mathf.Max(0f, spacing);
            _paddingStart = Mathf.Max(0f, paddingStart);
            _paddingEnd = Mathf.Max(0f, paddingEnd);
            _bufferCount = Mathf.Max(0, bufferCount);
            _layoutMode = layoutMode;
            _verticalCrossAxisSizeMode = verticalCrossAxisSizeMode;
            _verticalCrossAxisAlignment = verticalCrossAxisAlignment;
            _gridConstraintMode = gridConstraintMode;
            _gridConstraintCount = Mathf.Max(1, gridConstraintCount);
            _gridCellSize = new Vector2(
                Mathf.Max(1f, resolvedGridCellSize.x),
                Mathf.Max(1f, resolvedGridCellSize.y));
            _gridSpacingCrossAxis = Mathf.Max(0f, gridSpacingCrossAxis);
            _gridPaddingCrossAxisStart = Mathf.Max(0f, gridPaddingCrossAxisStart);
            _gridPaddingCrossAxisEnd = Mathf.Max(0f, gridPaddingCrossAxisEnd);
            _emptyState = emptyState;
            LayoutMode = _layoutMode;
            Direction = direction;
            _expandContentSize = expandContentSize;
            _autoMeasureItemSize = resolvedAutoMeasureItemSize;
            _autoStickToBottom = autoStickToBottom;
            _autoStickToBottomThreshold = Mathf.Clamp01(autoStickToBottomThreshold);

            _pool = new RecyclePool(_content, _cellFactory, Mathf.Max(0, preloadCount));
            WarnIfContentHasUnsupportedLayout();
            ConfigureContent();

            _scrollRect.content = _content;
            _scrollRect.onValueChanged.RemoveListener(OnScrollValueChanged);
            _scrollRect.onValueChanged.AddListener(OnScrollValueChanged);
            _initialized = true;

            ResetSizeCache();
            UpdateContentSize();
            UpdateEmptyState();
            UpdateVisible();
        }

        public void SetItemSizeProvider(Func<int, float> provider)
        {
            EnsureConfigured();
            _itemSizeProvider = provider;
            if (!_initialized)
            {
                return;
            }

            bool shouldStickToBottom = CaptureShouldStickToBottom();
            ScrollAnchor anchor = CaptureScrollAnchor();
            ResetSizeCache();
            UpdateContentSize();
            RestoreScrollAnchor(anchor, keepPosition: true);
            UpdateVisible(true);
            ApplyStickToBottomIfNeeded(shouldStickToBottom);
        }

        public void SetItemCount(
            int count,
            Action<RectTransform, int> bindItem,
            Action<RectTransform> recycleItem = null,
            bool keepPosition = true,
            Func<int, float> itemSizeProvider = null)
        {
            EnsureConfigured();
            bool shouldStickToBottom = CaptureShouldStickToBottom();
            _itemSizeProvider = itemSizeProvider;
            _adapter = new RootBinderAdapter(count, bindItem, recycleItem);
            ResetSizeCache();
            UpdateContentSize();
            AdjustScrollForDataChange(keepPosition);
            UpdateEmptyState();
            UpdateVisible(true);
            ApplyStickToBottomIfNeeded(shouldStickToBottom);
        }

        public void SetData<T>(
            List<T> data,
            ICellBinder<T> binder,
            bool keepPosition = true,
            Func<int, T, float> itemSizeProvider = null)
        {
            ListDataProvider<T> provider = new ListDataProvider<T>();
            provider.SetData(data);
            SetDataProvider(provider, binder, keepPosition, itemSizeProvider);
        }

        public void SetDataProvider<T>(
            IDataProvider<T> provider,
            ICellBinder<T> binder,
            bool keepPosition = true,
            Func<int, T, float> itemSizeProvider = null)
        {
            EnsureInitialized();
            bool shouldStickToBottom = CaptureShouldStickToBottom();
            _itemSizeProvider = itemSizeProvider != null && provider != null
                ? index =>
                {
                    if (index < 0 || index >= provider.Count)
                    {
                        return 0f;
                    }

                    return itemSizeProvider(index, provider.GetItem(index));
                }
                : null;
            _adapter = new LoopScrollAdapter<T>(provider, binder);
            ResetSizeCache();
            UpdateContentSize();
            AdjustScrollForDataChange(keepPosition);
            UpdateEmptyState();
            UpdateVisible(true);
            ApplyStickToBottomIfNeeded(shouldStickToBottom);
        }

        public void SetAutoStickToBottom(bool enabled, float threshold = 0.1f)
        {
            autoStickToBottom = enabled;
            autoStickToBottomThreshold = Mathf.Clamp01(threshold);
            _autoStickToBottom = autoStickToBottom;
            _autoStickToBottomThreshold = autoStickToBottomThreshold;
        }

        public void SetVerticalCrossAxisLayout(
            VerticalCrossAxisSizeMode sizeMode,
            LoopScrollCrossAxisAlignment alignment)
        {
            verticalCrossAxisSizeMode = sizeMode;
            verticalCrossAxisAlignment = alignment;

            if (!_initialized)
            {
                return;
            }

            _verticalCrossAxisSizeMode = sizeMode;
            _verticalCrossAxisAlignment = alignment;
            UpdateVisible(true);
        }

        public bool IsNearBottom(float threshold = -1f)
        {
            EnsureInitialized();
            if (Direction != LoopScrollDirection.Vertical || _scrollRect == null)
            {
                return false;
            }

            if (GetItemCount() <= 0 || GetMaxScrollOffset() <= 0f)
            {
                return true;
            }

            float resolvedThreshold = threshold >= 0f ? Mathf.Clamp01(threshold) : _autoStickToBottomThreshold;
            return _scrollRect.verticalNormalizedPosition <= resolvedThreshold;
        }

        public void StickToBottomIfNear(float threshold = -1f, bool immediate = true)
        {
            EnsureInitialized();
            bool shouldStickToBottom = IsNearBottom(threshold);
            if (!shouldStickToBottom)
            {
                return;
            }

            StickToBottomNow(immediate);
        }

        internal void StickToBottomNow(bool immediate = true)
        {
            EnsureInitialized();
            if (Direction != LoopScrollDirection.Vertical || GetItemCount() <= 0)
            {
                return;
            }

            ForceRebuildContentLayout();
            UpdateContentSize();

            if (!immediate)
            {
                ScrollToBottom(false);
                return;
            }

            SetBottomScrollOffset();
            UpdateVisible(true);
            ForceRebuildContentLayout();
            UpdateContentSize();
            SetBottomScrollOffset();
            UpdateVisible(true);
        }

        public void RefreshAll()
        {
            EnsureInitialized();
            bool shouldStickToBottom = CaptureShouldStickToBottom();
            ResetSizeCache();
            UpdateContentSize();
            ClampScrollOffset();
            UpdateEmptyState();
            UpdateVisible(true);
            ApplyStickToBottomIfNeeded(shouldStickToBottom);
        }

        public void RefreshItem(int index)
        {
            EnsureInitialized();
            if (_adapter == null || !_visibleCells.TryGetValue(index, out ScrollCellBase cell))
            {
                return;
            }

            _adapter.Bind(cell, index);
            ScrollAnchor anchor = CaptureScrollAnchor();
            ApplyPostBindCellLayout(index, cell, anchor, out bool layoutChanged);
            if (layoutChanged)
            {
                ApplySizeChangeCompensation(anchor, keepPosition: true);
                UpdateVisible();
            }
        }

        public void RefreshItemSize(int index, bool keepPosition = true)
        {
            NotifyItemSizeChanged(index, keepPosition);
        }

        public void NotifyItemSizeChanged(int index, bool keepPosition = true)
        {
            EnsureInitialized();
            if (_adapter == null || index < 0 || index >= GetItemCount())
            {
                return;
            }

            if (IsGridLayout)
            {
                RefreshItem(index);
                return;
            }

            bool shouldStickToBottom = CaptureShouldStickToBottom();
            ScrollAnchor anchor = CaptureScrollAnchor();
            if (_visibleCells.TryGetValue(index, out ScrollCellBase visibleCell) && visibleCell != null)
            {
                ApplyPostBindCellLayout(index, visibleCell, anchor, out bool layoutChanged);
                if (layoutChanged)
                {
                    ApplySizeChangeCompensation(anchor, keepPosition);
                }
            }
            else
            {
                float size = ResolveInitialItemSizeForIndex(index, out CachedItemSizeSource source);
                if (SetCachedItemSize(index, size, source))
                {
                    ApplySizeChangeCompensation(anchor, keepPosition);
                }
            }

            UpdateVisible();
            ApplyStickToBottomIfNeeded(shouldStickToBottom);
        }

        public void NotifyItemSizeChanged(int index, float newSize, bool keepPosition = true)
        {
            EnsureInitialized();
            if (_adapter == null || index < 0 || index >= GetItemCount())
            {
                return;
            }

            if (IsGridLayout)
            {
                RefreshItem(index);
                return;
            }

            bool shouldStickToBottom = CaptureShouldStickToBottom();
            ScrollAnchor anchor = CaptureScrollAnchor();
            if (SetCachedItemSize(index, newSize, CachedItemSizeSource.Measured))
            {
                ApplySizeChangeCompensation(anchor, keepPosition);
            }

            UpdateVisible();
            ApplyStickToBottomIfNeeded(shouldStickToBottom);
        }

        public void RefreshVisibleItemSizes(bool keepPosition = true)
        {
            EnsureInitialized();
            bool shouldStickToBottom = CaptureShouldStickToBottom();
            ScrollAnchor anchor = CaptureScrollAnchor();
            bool changed = false;
            foreach (KeyValuePair<int, ScrollCellBase> pair in _visibleCells)
            {
                ApplyPostBindCellLayout(pair.Key, pair.Value, anchor, out bool itemChanged);
                if (itemChanged)
                {
                    changed = true;
                }
            }

            if (changed)
            {
                ApplySizeChangeCompensation(anchor, keepPosition);

                UpdateVisible();
                ApplyStickToBottomIfNeeded(shouldStickToBottom);
            }
        }

        public void ScrollToIndex(int index, bool immediate)
        {
            EnsureInitialized();
            int count = GetItemCount();
            if (count <= 0)
            {
                return;
            }

            int clampedIndex = Mathf.Clamp(index, 0, count - 1);
            float offset = IsGridLayout
                ? GetGroupStartOffset(GetItemGroupIndex(clampedIndex))
                : GetItemStartOffset(clampedIndex);
            offset = Mathf.Clamp(offset, 0f, GetMaxScrollOffset());

            if (_scrollRoutine != null)
            {
                StopCoroutine(_scrollRoutine);
                _scrollRoutine = null;
            }

            if (immediate)
            {
                SetScrollOffset(offset);
                UpdateVisible();
                return;
            }

            _scrollRoutine = StartCoroutine(SmoothScroll(offset, DefaultSmoothScrollDuration));
        }

        public void ScrollToBottom(bool immediate = false)
        {
            ScrollToBottom(immediate, DefaultSmoothScrollDuration);
        }

        public void ScrollToBottom(bool immediate, float duration)
        {
            EnsureInitialized();
            if (GetItemCount() <= 0)
            {
                return;
            }

            float offset = GetMaxScrollOffset();

            if (_scrollRoutine != null)
            {
                StopCoroutine(_scrollRoutine);
                _scrollRoutine = null;
            }

            if (immediate || duration <= 0f)
            {
                SetScrollOffset(offset);
                UpdateVisible();
                return;
            }

            _scrollRoutine = StartCoroutine(SmoothScroll(offset, duration));
        }

        public void InsertItem<T>(int index, T data)
        {
            EnsureInitialized();
            EnsureAdapterType(typeof(T));

            bool shouldStickToBottom = CaptureShouldStickToBottom();
            float oldOffset = GetScrollOffset();
            LoopScrollVisibleRange oldRange = CalculateVisibleRange();
            int clampedIndex = Mathf.Clamp(index, 0, GetItemCount());
            _adapter.InsertObject(clampedIndex, data);
            float insertedSize = ResolveInitialItemSizeForIndex(clampedIndex, out CachedItemSizeSource source);
            InsertCachedItemSize(clampedIndex, insertedSize, source);
            UpdateContentSize();
            KeepPositionAfterInsertOrRemove(clampedIndex, oldOffset, inserted: true, GetCachedItemSize(clampedIndex), oldRange.StartIndex);
            UpdateEmptyState();
            UpdateVisible(true);
            ApplyStickToBottomIfNeeded(shouldStickToBottom);
        }

        public void RemoveItem(int index)
        {
            EnsureInitialized();
            int count = GetItemCount();
            if (_adapter == null || count <= 0 || index < 0 || index >= count)
            {
                return;
            }

            bool shouldStickToBottom = CaptureShouldStickToBottom();
            float oldOffset = GetScrollOffset();
            LoopScrollVisibleRange oldRange = CalculateVisibleRange();
            float removedSize = GetCachedItemSize(index);
            _adapter.RemoveAt(index);
            RemoveCachedItemSize(index);
            UpdateContentSize();
            KeepPositionAfterInsertOrRemove(index, oldOffset, inserted: false, removedSize, oldRange.StartIndex);
            UpdateEmptyState();
            UpdateVisible(true);
            ApplyStickToBottomIfNeeded(shouldStickToBottom);
        }

        public void Clear()
        {
            EnsureInitialized();
            if (_adapter != null)
            {
                _adapter.Clear();
            }

            if (_scrollRoutine != null)
            {
                StopCoroutine(_scrollRoutine);
                _scrollRoutine = null;
            }

            RecycleAllVisible();
            _itemSizes.Clear();
            _itemSizeSources.Clear();
            _itemOffsets.Clear();
            _measuredItemSizeTotal = 0f;
            _measuredItemSizeCount = 0;
            UpdateContentSize();
            SetScrollOffset(0f);
            UpdateEmptyState();
        }

        private void OnDestroy()
        {

            if (_scrollRect != null)
            {
                _scrollRect.onValueChanged.RemoveListener(OnScrollValueChanged);
            }

            _pool?.Clear();
        }

        private void OnScrollValueChanged(Vector2 value)
        {
            if (_initialized)
            {
                UpdateVisible();
            }
        }

        private void UpdateVisible(bool forceRebind = false)
        {
            if (!_initialized)
            {
                return;
            }

            LoopScrollVisibleRange range = CalculateVisibleRange();
            if (!range.IsValid)
            {
                RecycleAllVisible();
                return;
            }

            _indexBuffer.Clear();
            foreach (KeyValuePair<int, ScrollCellBase> pair in _visibleCells)
            {
                if (pair.Key < range.StartIndex || pair.Key > range.EndIndex)
                {
                    _indexBuffer.Add(pair.Key);
                }
            }

            for (int i = 0; i < _indexBuffer.Count; i++)
            {
                int recycleIndex = _indexBuffer[i];
                ScrollCellBase cell = _visibleCells[recycleIndex];
                _visibleCells.Remove(recycleIndex);
                RecycleCell(cell);
            }

            bool layoutChanged = false;
            ScrollAnchor anchor = CaptureScrollAnchor();
            for (int index = range.StartIndex; index <= range.EndIndex; index++)
            {
                if (!_visibleCells.TryGetValue(index, out ScrollCellBase cell))
                {
                    cell = _pool.Get();
                    cell.SetLoopScrollContext(this, index);
                    _adapter?.Bind(cell, index);
                    _visibleCells[index] = cell;
                    ApplyPostBindCellLayout(index, cell, anchor, out bool changed);
                    if (changed)
                    {
                        layoutChanged = true;
                    }
                }
                else if (forceRebind)
                {
                    cell.SetLoopScrollContext(this, index);
                    _adapter?.Bind(cell, index);
                    ApplyPostBindCellLayout(index, cell, anchor, out bool changed);
                    if (changed)
                    {
                        layoutChanged = true;
                    }
                }
                else
                {
                    PositionCell(cell.RectTransform, index);
                }
            }

            if (layoutChanged)
            {
                ApplySizeChangeCompensation(anchor, keepPosition: true);
                UpdateVisible();
            }
        }

        private LoopScrollVisibleRange CalculateVisibleRange()
        {
            int count = GetItemCount();
            if (count <= 0)
            {
                return new LoopScrollVisibleRange(0, -1);
            }

            if (IsGridLayout)
            {
                float gridViewSize = GetViewportSize();
                float gridOffset = Mathf.Max(0f, GetScrollOffset());
                int startGroup = FindFirstVisibleGroup(gridOffset) - _bufferCount;
                int endGroup = FindLastVisibleGroup(gridOffset + gridViewSize) + _bufferCount;
                int groupCount = GetGroupCount();
                startGroup = Mathf.Clamp(startGroup, 0, Mathf.Max(0, groupCount - 1));
                endGroup = Mathf.Clamp(endGroup, 0, Mathf.Max(0, groupCount - 1));
                if (endGroup < startGroup)
                {
                    endGroup = startGroup;
                }

                int itemsPerGroup = GetGridConstraintCount();
                int gridStartIndex = Mathf.Clamp(startGroup * itemsPerGroup, 0, count - 1);
                int gridEndIndex = Mathf.Clamp(((endGroup + 1) * itemsPerGroup) - 1, 0, count - 1);
                return new LoopScrollVisibleRange(gridStartIndex, gridEndIndex);
            }

            float viewSize = GetViewportSize();
            float offset = Mathf.Max(0f, GetScrollOffset());
            int startIndex = FindFirstVisibleIndex(offset) - _bufferCount;
            int endIndex = FindLastVisibleIndex(offset + viewSize) + _bufferCount;
            startIndex = Mathf.Clamp(startIndex, 0, count - 1);
            endIndex = Mathf.Clamp(endIndex, 0, count - 1);
            if (endIndex < startIndex)
            {
                endIndex = startIndex;
            }

            return new LoopScrollVisibleRange(startIndex, endIndex);
        }

        private void PositionCell(RectTransform rectTransform, int index)
        {
            if (IsGridLayout)
            {
                PositionGridCell(rectTransform, index);
                return;
            }

            if (Direction == LoopScrollDirection.Vertical)
            {
                PositionVerticalCell(rectTransform, index);
            }
            else
            {
                // 横向列表固定交叉轴尺寸，并在 viewport 内按 Y 轴居中，避免 Content/Item 高度被拉伸为 0。
                rectTransform.anchorMin = new Vector2(0f, 0.5f);
                rectTransform.anchorMax = new Vector2(0f, 0.5f);
                rectTransform.pivot = new Vector2(0f, 0.5f);
                rectTransform.sizeDelta = new Vector2(GetCachedItemSize(index), _crossSize);
                rectTransform.anchoredPosition = new Vector2(GetItemStartOffset(index), 0f);
            }
        }

        private void UpdateContentSize()
        {
            if (_content == null)
            {
                return;
            }

            if (IsGridLayout)
            {
                float gridTotalSize = _paddingStart + _paddingEnd;
                int groupCount = GetGroupCount();
                if (groupCount > 0)
                {
                    EnsureSizeCache();
                    gridTotalSize += _groupOffsets[groupCount] - _spacing;
                }

                if (_expandContentSize)
                {
                    gridTotalSize = Mathf.Max(gridTotalSize, GetViewportSize() + 1f);
                }

                gridTotalSize = Mathf.Max(1f, gridTotalSize);
                float crossSize = Mathf.Max(1f, GetGridContentCrossAxisSize());
                if (Direction == LoopScrollDirection.Vertical)
                {
                    _content.sizeDelta = new Vector2(crossSize, gridTotalSize);
                }
                else
                {
                    _content.sizeDelta = new Vector2(gridTotalSize, crossSize);
                }

                return;
            }

            float totalSize = _paddingStart + _paddingEnd;
            int count = GetItemCount();
            if (count > 0)
            {
                EnsureSizeCache();
                totalSize += _itemOffsets[count] - _spacing;
            }

            if (_expandContentSize)
            {
                totalSize = Mathf.Max(totalSize, GetViewportSize() + 1f);
            }

            totalSize = Mathf.Max(1f, totalSize);
            if (Direction == LoopScrollDirection.Vertical)
            {
                _content.sizeDelta = new Vector2(_content.sizeDelta.x, totalSize);
            }
            else
            {
                _content.sizeDelta = new Vector2(totalSize, _crossSize);
            }
        }

        private void UpdateEmptyState()
        {
            if (_emptyState != null)
            {
                _emptyState.SetActive(GetItemCount() == 0);
            }
        }

        private void ConfigureContent()
        {
            if (IsGridLayout)
            {
                _content.anchorMin = new Vector2(0f, 1f);
                _content.anchorMax = new Vector2(0f, 1f);
                _content.pivot = new Vector2(0f, 1f);
                _content.anchoredPosition = Vector2.zero;
                return;
            }

            if (Direction == LoopScrollDirection.Vertical)
            {
                _content.anchorMin = new Vector2(0f, 1f);
                _content.anchorMax = new Vector2(1f, 1f);
                _content.pivot = new Vector2(0.5f, 1f);
            }
            else
            {
                _content.anchorMin = new Vector2(0f, 0.5f);
                _content.anchorMax = new Vector2(0f, 0.5f);
                _content.pivot = new Vector2(0f, 0.5f);
                _content.sizeDelta = new Vector2(_content.sizeDelta.x, _crossSize);
            }

            _content.anchoredPosition = Vector2.zero;
        }

        private void RecycleAllVisible()
        {
            foreach (KeyValuePair<int, ScrollCellBase> pair in _visibleCells)
            {
                RecycleCell(pair.Value);
            }

            _visibleCells.Clear();
        }

        private void RecycleCell(ScrollCellBase cell)
        {
            if (cell == null)
            {
                return;
            }

            _adapter?.Unbind(cell);
            _pool.Release(cell);
        }

        private int GetItemCount()
        {
            return _adapter != null ? _adapter.Count : 0;
        }

        private float GetStride()
        {
            return GetInitialItemSize() + _spacing;
        }

        private float GetViewportSize()
        {
            return Direction == LoopScrollDirection.Vertical ? _viewport.rect.height : _viewport.rect.width;
        }

        private float GetContentSize()
        {
            return Direction == LoopScrollDirection.Vertical ? _content.sizeDelta.y : _content.sizeDelta.x;
        }

        private float GetMaxScrollOffset()
        {
            return Mathf.Max(0f, GetContentSize() - GetViewportSize());
        }

        private float GetScrollOffset()
        {
            return Direction == LoopScrollDirection.Vertical ? _content.anchoredPosition.y : -_content.anchoredPosition.x;
        }

        private void SetScrollOffset(float offset)
        {
            float clamped = Mathf.Clamp(offset, 0f, GetMaxScrollOffset());
            if (Direction == LoopScrollDirection.Vertical)
            {
                _content.anchoredPosition = new Vector2(_content.anchoredPosition.x, clamped);
                _scrollRect.verticalNormalizedPosition = GetMaxScrollOffset() <= 0f ? 1f : 1f - clamped / GetMaxScrollOffset();
            }
            else
            {
                _content.anchoredPosition = new Vector2(-clamped, _content.anchoredPosition.y);
                _scrollRect.horizontalNormalizedPosition = GetMaxScrollOffset() <= 0f ? 0f : clamped / GetMaxScrollOffset();
            }
        }

        private void ClampScrollOffset()
        {
            SetScrollOffset(GetScrollOffset());
        }

        private bool CaptureShouldStickToBottom()
        {
            if (!_autoStickToBottom || Direction != LoopScrollDirection.Vertical || _scrollRect == null)
            {
                return false;
            }

            return IsNearBottom(_autoStickToBottomThreshold);
        }

        private ScrollAnchor CaptureScrollAnchor()
        {
            if (!_initialized || IsGridLayout || GetItemCount() <= 0)
            {
                return default;
            }

            float offset = Mathf.Max(0f, GetScrollOffset());
            int index = Mathf.Clamp(FindFirstVisibleIndex(offset), 0, Mathf.Max(0, GetItemCount() - 1));
            float itemStart = GetItemStartOffset(index);
            return new ScrollAnchor(index, offset - itemStart);
        }

        private void RestoreScrollAnchor(ScrollAnchor anchor, bool keepPosition)
        {
            if (!keepPosition || !anchor.IsValid || IsGridLayout || GetItemCount() <= 0)
            {
                ClampScrollOffset();
                return;
            }

            int index = Mathf.Clamp(anchor.Index, 0, Mathf.Max(0, GetItemCount() - 1));
            float nextOffset = GetItemStartOffset(index) + anchor.OffsetInItem;
            SetScrollOffset(nextOffset);
        }

        private void ApplyStickToBottomIfNeeded(bool shouldStickToBottom)
        {
            if (!shouldStickToBottom || Direction != LoopScrollDirection.Vertical || GetItemCount() <= 0)
            {
                return;
            }

            StickToBottomNow(true);
        }

        private void SetBottomScrollOffset()
        {
            SetScrollOffset(GetMaxScrollOffset());
            if (_scrollRect != null)
            {
                _scrollRect.velocity = Vector2.zero;
                _scrollRect.verticalNormalizedPosition = 0f;
            }
        }

        private void ForceRebuildContentLayout()
        {
            if (_content != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
            }

            Canvas.ForceUpdateCanvases();
        }

        private float GetItemStartOffset(int index)
        {
            if (IsGridLayout)
            {
                return GetGroupStartOffset(GetItemGroupIndex(index));
            }

            EnsureSizeCache();
            if (index <= 0)
            {
                return _paddingStart;
            }

            return _paddingStart + _itemOffsets[Mathf.Clamp(index, 0, _itemOffsets.Count - 1)];
        }

        private void AdjustScrollForDataChange(bool keepPosition)
        {
            if (!keepPosition)
            {
                SetScrollOffset(0f);
                return;
            }

            ClampScrollOffset();
        }

        private void KeepPositionAfterInsertOrRemove(int index, float oldOffset, bool inserted, float itemSizeDelta, int oldVisibleStartIndex)
        {
            if (IsGridLayout)
            {
                KeepGridPositionAfterInsertOrRemove(index, oldOffset, inserted, oldVisibleStartIndex);
                return;
            }

            LoopScrollVisibleRange range = CalculateVisibleRange();
            if (!range.IsValid)
            {
                SetScrollOffset(0f);
                return;
            }

            float nextOffset = oldOffset;
            if (index <= range.StartIndex)
            {
                nextOffset += inserted ? itemSizeDelta + _spacing : -(itemSizeDelta + _spacing);
            }

            SetScrollOffset(nextOffset);
        }

        private IEnumerator SmoothScroll(float targetOffset, float duration)
        {
            float startOffset = GetScrollOffset();
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                SetScrollOffset(Mathf.Lerp(startOffset, targetOffset, t));
                UpdateVisible();
                yield return null;
            }

            SetScrollOffset(targetOffset);
            UpdateVisible();
            _scrollRoutine = null;
        }

        private void SanitizeSerializedLayoutSettings()
        {
            gridConstraintCount = Mathf.Max(1, gridConstraintCount);
            gridCellSize.x = Mathf.Max(1f, gridCellSize.x);
            gridCellSize.y = Mathf.Max(1f, gridCellSize.y);
            gridSpacingCrossAxis = Mathf.Max(0f, gridSpacingCrossAxis);
            gridPaddingCrossAxisStart = Mathf.Max(0f, gridPaddingCrossAxisStart);
            gridPaddingCrossAxisEnd = Mathf.Max(0f, gridPaddingCrossAxisEnd);

            if (layoutMode == LoopScrollLayoutMode.Grid && autoMeasureItemSize)
            {
                autoMeasureItemSize = false;
            }
        }

        private float ResolveInitialItemSize(
            RectTransform template,
            LoopScrollDirection resolvedDirection,
            bool resolvedAutoMeasureItemSize,
            float fixedItemSize,
            float serializedEstimatedItemSize)
        {
            if (!resolvedAutoMeasureItemSize)
            {
                return Mathf.Max(1f, fixedItemSize);
            }

            float templateSize = MeasureTemplateMainAxisSize(template, resolvedDirection);
            if (templateSize > 1f)
            {
                return templateSize;
            }

            LogAutoMeasureTemplateWarning(
                $"autoMeasureItemSize is enabled but itemTemplate has an invalid measured main-axis size ({templateSize:0.###}). Falling back to estimatedItemSize/itemSize.");
            if (serializedEstimatedItemSize > 0f)
            {
                return Mathf.Max(1f, serializedEstimatedItemSize);
            }

            return Mathf.Max(1f, fixedItemSize);
        }

        private float MeasureTemplateMainAxisSize(RectTransform template, LoopScrollDirection resolvedDirection)
        {
            if (template == null)
            {
                LogAutoMeasureTemplateWarning("autoMeasureItemSize is enabled but itemTemplate is missing. Falling back to estimatedItemSize/itemSize.");
                return 0f;
            }

            if (_forceImmediateLayoutRebuild)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(template);
                Canvas.ForceUpdateCanvases();
            }

            float measured = resolvedDirection == LoopScrollDirection.Vertical ? template.rect.height : template.rect.width;
            return Mathf.Max(0f, measured);
        }

        private void WarnIfContentHasUnsupportedLayout()
        {
            if (_content == null || !HasUnsupportedContentLayout(_content) || _unsupportedContentLayoutWarningLogged)
            {
                return;
            }

            Debug.LogWarning("[LoopScrollView] Content should not contain LayoutGroup or ContentSizeFitter. LoopScrollView owns content size and cell positioning.", _content);
            _unsupportedContentLayoutWarningLogged = true;
        }

        private void LogAutoMeasureTemplateWarning(string message)
        {
            if (_autoMeasureTemplateWarningLogged)
            {
                return;
            }

            Debug.LogWarning($"[LoopScrollView] {message}", this);
            _autoMeasureTemplateWarningLogged = true;
        }

        private static bool HasUnsupportedContentLayout(RectTransform content)
        {
            return content != null
                   && (content.GetComponent<LayoutGroup>() != null
                       || content.GetComponent<ContentSizeFitter>() != null);
        }

        private void AutoAssignReferences()
        {
            if (configuredScrollRect == null)
            {
                configuredScrollRect = GetComponent<ScrollRect>();
            }

            if (configuredContent == null && configuredScrollRect != null)
            {
                configuredContent = configuredScrollRect.content;
            }

            if (itemTemplate == null && !UnityEngine.Application.isPlaying)
            {
                itemTemplate = FindTemplateFallback();
            }

            if (configuredScrollRect != null && configuredScrollRect.viewport != null)
            {
                Image viewportImage = configuredScrollRect.viewport.GetComponent<Image>();
                if (viewportImage == null && UnityEngine.Application.isPlaying)
                {
                    throw new InvalidOperationException("LoopScrollView viewport requires a serialized Image: " + name);
                }

                if (viewportImage != null)
                {
                    viewportImage.raycastTarget = true;
                    if (viewportImage.color.a <= 0f)
                    {
                        Color color = viewportImage.color;
                        color.a = 0.001f;
                        viewportImage.color = color;
                    }
                }
            }
        }

        private RectTransform FindTemplateFallback()
        {
            if (configuredContent == null && configuredScrollRect != null)
            {
                configuredContent = configuredScrollRect.content;
            }

            if (configuredContent != null)
            {
                for (int i = 0; i < configuredContent.childCount; i++)
                {
                    RectTransform child = configuredContent.GetChild(i) as RectTransform;
                    if (child != null && !child.gameObject.activeSelf)
                    {
                        return child;
                    }
                }
            }

            if (configuredScrollRect != null && configuredScrollRect.transform.parent != null)
            {
                Transform parent = configuredScrollRect.transform.parent;
                for (int i = 0; i < parent.childCount; i++)
                {
                    RectTransform sibling = parent.GetChild(i) as RectTransform;
                    if (sibling == null || sibling == configuredScrollRect.transform)
                    {
                        continue;
                    }

                    if (string.Equals(sibling.name, "Item", StringComparison.OrdinalIgnoreCase))
                    {
                        return sibling;
                    }
                }
            }

            return null;
        }

        private float ResolveItemSize(RectTransform template)
        {
            if (itemSize > 0f)
            {
                return itemSize;
            }

            if (template == null)
            {
                return 100f;
            }

            return Direction == LoopScrollDirection.Vertical ? Mathf.Max(1f, template.rect.height) : Mathf.Max(1f, template.rect.width);
        }

        private static float ResolveCrossSize(RectTransform template, LoopScrollDirection direction, RectTransform viewport)
        {
            if (direction == LoopScrollDirection.Vertical)
            {
                if (template != null && template.rect.width > 0f)
                {
                    return template.rect.width;
                }

                return viewport != null ? Mathf.Max(1f, viewport.rect.width) : 1f;
            }

            if (template != null && template.rect.height > 0f)
            {
                return template.rect.height;
            }

            return viewport != null ? Mathf.Max(1f, viewport.rect.height) : 1f;
        }

        private bool UseVerticalSelfWidth()
        {
            return !IsGridLayout
                   && Direction == LoopScrollDirection.Vertical
                   && _verticalCrossAxisSizeMode == VerticalCrossAxisSizeMode.KeepSelfWidth;
        }

        private void ApplyPostBindCellLayout(int index, ScrollCellBase cell, ScrollAnchor anchor, out bool layoutChanged)
        {
            layoutChanged = false;
            if (cell == null)
            {
                return;
            }

            if (IsGridLayout)
            {
                PositionCell(cell.RectTransform, index);
                RebuildCellLayoutIfNeeded(cell.RectTransform);
                return;
            }

            RebuildCellLayoutIfNeeded(cell.RectTransform);
            if (TryMeasureCell(index, cell, out bool sizeChanged) && sizeChanged)
            {
                layoutChanged = true;
            }

            PositionCell(cell.RectTransform, index);
        }

        private void RebuildCellLayoutIfNeeded(RectTransform rectTransform)
        {
            if (!_forceImmediateLayoutRebuild || rectTransform == null)
            {
                return;
            }

            if (!IsGridLayout && !_autoMeasureItemSize && !UseVerticalSelfWidth())
            {
                return;
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(rectTransform);
            Canvas.ForceUpdateCanvases();
        }

        private void EnsureInitialized()
        {
            if (!_initialized)
            {
                throw new InvalidOperationException("LoopScrollView is not initialized.");
            }
        }

        private void EnsureAdapterType(Type type)
        {
            if (_adapter == null)
            {
                throw new InvalidOperationException("LoopScrollView has no data adapter.");
            }

            if (_adapter.DataType != type)
            {
                throw new InvalidOperationException($"LoopScrollView current adapter type is {_adapter.DataType.Name}, not {type.Name}.");
            }
        }

        private bool TryMeasureCell(int index, ScrollCellBase cell, out bool changed)
        {
            changed = false;
            if (IsGridLayout || !_autoMeasureItemSize || cell == null || index < 0 || index >= GetItemCount())
            {
                return false;
            }

            float measured = Mathf.Max(1f, cell.GetMeasuredSize(Direction));
            float previous = GetCachedItemSize(index);
            if (Mathf.Abs(previous - measured) <= 0.1f)
            {
                return true;
            }

            changed = SetCachedItemSize(index, measured, CachedItemSizeSource.Measured);
            return true;
        }

        private void ApplySizeChangeCompensation(ScrollAnchor anchor, bool keepPosition)
        {
            UpdateContentSize();
            if (!keepPosition)
            {
                ClampScrollOffset();
                return;
            }

            RestoreScrollAnchor(anchor, keepPosition: true);
        }

        private void ResetSizeCache()
        {
            _itemSizes.Clear();
            _itemSizeSources.Clear();
            _itemOffsets.Clear();
            _groupOffsets.Clear();
            _measuredItemSizeTotal = 0f;
            _measuredItemSizeCount = 0;
            EnsureSizeCache();
        }

        private void EnsureSizeCache()
        {
            int count = GetItemCount();
            if (IsGridLayout)
            {
                float size = GetInitialItemSize();
                if (_itemSizes.Count != count)
                {
                    _itemSizes.Clear();
                    for (int i = 0; i < count; i++)
                    {
                        _itemSizes.Add(size);
                    }
                }

                int groupCount = GetGroupCount();
                if (_groupOffsets.Count != groupCount + 1)
                {
                    _groupOffsets.Clear();
                    _groupOffsets.Add(0f);
                    for (int i = 0; i < groupCount; i++)
                    {
                        _groupOffsets.Add(_groupOffsets[i] + size + _spacing);
                    }
                }

                return;
            }

            if (_itemSizes.Count != count || _itemSizeSources.Count != count)
            {
                if (_itemSizes.Count > count)
                {
                    RemoveCachedItemSizeRange(count, _itemSizes.Count - count);
                }

                if (_itemSizeSources.Count > _itemSizes.Count)
                {
                    _itemSizeSources.RemoveRange(_itemSizes.Count, _itemSizeSources.Count - _itemSizes.Count);
                }

                while (_itemSizeSources.Count < _itemSizes.Count)
                {
                    _itemSizeSources.Add(CachedItemSizeSource.Estimated);
                }

                if (_itemSizes.Count < count)
                {
                    while (_itemSizes.Count < count)
                    {
                        float size = ResolveInitialItemSizeForIndex(_itemSizes.Count, out CachedItemSizeSource source);
                        _itemSizes.Add(size);
                        _itemSizeSources.Add(source);
                    }
                }
            }

            if (_itemOffsets.Count != count + 1)
            {
                _itemOffsets.Clear();
                _itemOffsets.Add(0f);
                for (int i = 0; i < count; i++)
                {
                    _itemOffsets.Add(_itemOffsets[i] + _itemSizes[i] + _spacing);
                }
            }
        }

        private void InsertCachedItemSize(int index, float size, CachedItemSizeSource source)
        {
            if (IsGridLayout)
            {
                ResetSizeCache();
                return;
            }

            int clampedIndex = Mathf.Clamp(index, 0, _itemSizes.Count);
            _itemSizes.Insert(clampedIndex, Mathf.Max(1f, size));
            _itemSizeSources.Insert(clampedIndex, source);
            AddMeasuredSizeIfNeeded(source, Mathf.Max(1f, size));
            RebuildOffsets();
        }

        private void RemoveCachedItemSize(int index)
        {
            if (IsGridLayout)
            {
                ResetSizeCache();
                return;
            }

            if (index < 0 || index >= _itemSizes.Count)
            {
                return;
            }

            RemoveMeasuredSizeIfNeeded(_itemSizeSources[index], _itemSizes[index]);
            _itemSizes.RemoveAt(index);
            _itemSizeSources.RemoveAt(index);
            RebuildOffsets();
        }

        private void RemoveCachedItemSizeRange(int index, int count)
        {
            if (count <= 0 || index < 0 || index >= _itemSizes.Count)
            {
                return;
            }

            int resolvedCount = Mathf.Min(count, _itemSizes.Count - index);
            for (int i = index; i < index + resolvedCount; i++)
            {
                CachedItemSizeSource source = i < _itemSizeSources.Count
                    ? _itemSizeSources[i]
                    : CachedItemSizeSource.Estimated;
                RemoveMeasuredSizeIfNeeded(source, _itemSizes[i]);
            }

            _itemSizes.RemoveRange(index, resolvedCount);
            if (index < _itemSizeSources.Count)
            {
                _itemSizeSources.RemoveRange(index, Mathf.Min(resolvedCount, _itemSizeSources.Count - index));
            }
        }

        private bool SetCachedItemSize(int index, float size, CachedItemSizeSource source)
        {
            if (IsGridLayout)
            {
                return false;
            }

            EnsureSizeCache();
            if (index < 0 || index >= _itemSizes.Count)
            {
                return false;
            }

            float resolvedSize = Mathf.Max(1f, size);
            float previousSize = _itemSizes[index];
            CachedItemSizeSource previousSource = index < _itemSizeSources.Count
                ? _itemSizeSources[index]
                : CachedItemSizeSource.Estimated;
            if (Mathf.Abs(previousSize - resolvedSize) <= 0.1f && previousSource == source)
            {
                return false;
            }

            RemoveMeasuredSizeIfNeeded(previousSource, previousSize);
            _itemSizes[index] = resolvedSize;
            if (index < _itemSizeSources.Count)
            {
                _itemSizeSources[index] = source;
            }
            else
            {
                _itemSizeSources.Add(source);
            }

            AddMeasuredSizeIfNeeded(source, resolvedSize);
            RebuildOffsets();
            RefreshEstimatedItemSizesFromAverage();
            return true;
        }

        private void AddMeasuredSizeIfNeeded(CachedItemSizeSource source, float size)
        {
            if (source != CachedItemSizeSource.Measured)
            {
                return;
            }

            _measuredItemSizeTotal += Mathf.Max(1f, size);
            _measuredItemSizeCount++;
        }

        private void RemoveMeasuredSizeIfNeeded(CachedItemSizeSource source, float size)
        {
            if (source != CachedItemSizeSource.Measured)
            {
                return;
            }

            _measuredItemSizeTotal = Mathf.Max(0f, _measuredItemSizeTotal - Mathf.Max(1f, size));
            _measuredItemSizeCount = Mathf.Max(0, _measuredItemSizeCount - 1);
        }

        private void RefreshEstimatedItemSizesFromAverage()
        {
            if (_measuredItemSizeCount <= 0)
            {
                return;
            }

            float average = Mathf.Max(1f, _measuredItemSizeTotal / _measuredItemSizeCount);
            bool changed = false;
            for (int i = 0; i < _itemSizes.Count; i++)
            {
                if (i >= _itemSizeSources.Count || _itemSizeSources[i] != CachedItemSizeSource.Estimated)
                {
                    continue;
                }

                if (Mathf.Abs(_itemSizes[i] - average) <= 0.1f)
                {
                    continue;
                }

                _itemSizes[i] = average;
                changed = true;
            }

            if (changed)
            {
                RebuildOffsets();
            }
        }

        private float GetCachedItemSize(int index)
        {
            if (IsGridLayout)
            {
                return GetInitialItemSize();
            }

            EnsureSizeCache();
            if (index < 0 || index >= _itemSizes.Count)
            {
                return GetInitialItemSize();
            }

            return _itemSizes[index];
        }

        private float ResolveInitialItemSizeForIndex(int index, out CachedItemSizeSource source)
        {
            if (!IsGridLayout && TryGetProvidedItemSize(index, out float providedSize))
            {
                source = CachedItemSizeSource.Provider;
                return providedSize;
            }

            source = CachedItemSizeSource.Estimated;
            return GetFallbackEstimatedItemSize();
        }

        private float GetFallbackEstimatedItemSize()
        {
            if (_measuredItemSizeCount > 0)
            {
                return Mathf.Max(1f, _measuredItemSizeTotal / _measuredItemSizeCount);
            }

            return _autoMeasureItemSize ? _estimatedItemSize : _itemSize;
        }

        private bool TryGetProvidedItemSize(int index, out float size)
        {
            size = 0f;
            if (_itemSizeProvider == null || index < 0)
            {
                return false;
            }

            float provided;
            try
            {
                provided = _itemSizeProvider(index);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[LoopScrollView] itemSizeProvider failed at index {index}: {exception.Message}", this);
                return false;
            }

            if (float.IsNaN(provided) || float.IsInfinity(provided) || provided <= 0f)
            {
                return false;
            }

            size = Mathf.Max(1f, provided);
            return true;
        }

        private float GetInitialItemSize()
        {
            if (IsGridLayout)
            {
                return GetGridMainAxisCellSize();
            }

            return GetFallbackEstimatedItemSize();
        }

        private float GetGridMainAxisCellSize()
        {
            return Direction == LoopScrollDirection.Vertical ? _gridCellSize.y : _gridCellSize.x;
        }

        private float GetGridCrossAxisCellSize()
        {
            return Direction == LoopScrollDirection.Vertical ? _gridCellSize.x : _gridCellSize.y;
        }

        private int GetGridConstraintCount()
        {
            return Mathf.Max(1, _gridConstraintCount);
        }

        private int GetGroupCount()
        {
            int count = GetItemCount();
            if (!IsGridLayout || count <= 0)
            {
                return count;
            }

            int itemsPerGroup = GetGridConstraintCount();
            return Mathf.CeilToInt(count / (float)itemsPerGroup);
        }

        private int GetItemGroupIndex(int index)
        {
            if (!IsGridLayout)
            {
                return Mathf.Max(0, index);
            }

            return Mathf.Max(0, index) / GetGridConstraintCount();
        }

        private int GetItemSlotIndex(int index)
        {
            if (!IsGridLayout)
            {
                return 0;
            }

            return Mathf.Max(0, index) % GetGridConstraintCount();
        }

        private float GetGroupStartOffset(int groupIndex)
        {
            EnsureSizeCache();
            if (!IsGridLayout)
            {
                return GetItemStartOffset(groupIndex);
            }

            if (groupIndex <= 0)
            {
                return _paddingStart;
            }

            return _paddingStart + _groupOffsets[Mathf.Clamp(groupIndex, 0, _groupOffsets.Count - 1)];
        }

        private float GetGroupEndOffset(int groupIndex)
        {
            return GetGroupStartOffset(groupIndex) + GetGridMainAxisCellSize();
        }

        private float GetGridContentCrossAxisSize()
        {
            int itemCountOnCrossAxis = GetGridConstraintCount();
            return _gridPaddingCrossAxisStart
                   + _gridPaddingCrossAxisEnd
                   + (itemCountOnCrossAxis * GetGridCrossAxisCellSize())
                   + (Mathf.Max(0, itemCountOnCrossAxis - 1) * _gridSpacingCrossAxis);
        }

        private void PositionVerticalCell(RectTransform rectTransform, int index)
        {
            if (rectTransform == null)
            {
                return;
            }

            if (!UseVerticalSelfWidth())
            {
                rectTransform.anchorMin = new Vector2(0f, 1f);
                rectTransform.anchorMax = new Vector2(1f, 1f);
                rectTransform.pivot = new Vector2(0.5f, 1f);
                rectTransform.sizeDelta = new Vector2(0f, GetCachedItemSize(index));
                rectTransform.anchoredPosition = new Vector2(0f, -GetItemStartOffset(index));
                return;
            }

            Vector2 anchor = GetVerticalAlignmentAnchor();
            rectTransform.anchorMin = anchor;
            rectTransform.anchorMax = anchor;
            rectTransform.pivot = anchor;
            rectTransform.sizeDelta = new Vector2(GetCurrentCellWidth(rectTransform), GetCachedItemSize(index));
            rectTransform.anchoredPosition = new Vector2(0f, -GetItemStartOffset(index));
        }

        private void PositionGridCell(RectTransform rectTransform, int index)
        {
            if (rectTransform == null)
            {
                return;
            }

            int groupIndex = GetItemGroupIndex(index);
            int slotIndex = GetItemSlotIndex(index);
            float mainAxisOffset = GetGroupStartOffset(groupIndex);
            float crossAxisOffset = _gridPaddingCrossAxisStart + (slotIndex * (GetGridCrossAxisCellSize() + _gridSpacingCrossAxis));

            rectTransform.anchorMin = new Vector2(0f, 1f);
            rectTransform.anchorMax = new Vector2(0f, 1f);
            rectTransform.pivot = new Vector2(0f, 1f);
            rectTransform.sizeDelta = _gridCellSize;
            rectTransform.anchoredPosition = Direction == LoopScrollDirection.Vertical
                ? new Vector2(crossAxisOffset, -mainAxisOffset)
                : new Vector2(mainAxisOffset, -crossAxisOffset);
        }

        private Vector2 GetVerticalAlignmentAnchor()
        {
            switch (_verticalCrossAxisAlignment)
            {
                case LoopScrollCrossAxisAlignment.Left:
                    return new Vector2(0f, 1f);
                case LoopScrollCrossAxisAlignment.Right:
                    return new Vector2(1f, 1f);
                default:
                    return new Vector2(0.5f, 1f);
            }
        }

        private float GetCurrentCellWidth(RectTransform rectTransform)
        {
            if (rectTransform == null)
            {
                return Mathf.Max(1f, _crossSize);
            }

            float width = rectTransform.rect.width;
            if (width > 0.1f)
            {
                return width;
            }

            return Mathf.Max(1f, _crossSize);
        }

        private void RebuildOffsets()
        {
            if (IsGridLayout)
            {
                ResetSizeCache();
                return;
            }

            _itemOffsets.Clear();
            _itemOffsets.Add(0f);
            for (int i = 0; i < _itemSizes.Count; i++)
            {
                _itemOffsets.Add(_itemOffsets[i] + _itemSizes[i] + _spacing);
            }
        }

        private float GetItemEndOffset(int index)
        {
            return GetItemStartOffset(index) + GetCachedItemSize(index);
        }

        private int FindFirstVisibleIndex(float offset)
        {
            if (IsGridLayout)
            {
                int firstGroup = FindFirstVisibleGroup(offset);
                return Mathf.Clamp(firstGroup * GetGridConstraintCount(), 0, Mathf.Max(0, GetItemCount() - 1));
            }

            int count = GetItemCount();
            if (count <= 0)
            {
                return 0;
            }

            int low = 0;
            int high = count - 1;
            int result = count - 1;
            while (low <= high)
            {
                int mid = low + ((high - low) / 2);
                if (GetItemEndOffset(mid) > offset)
                {
                    result = mid;
                    high = mid - 1;
                }
                else
                {
                    low = mid + 1;
                }
            }

            return result;
        }

        private int FindLastVisibleIndex(float viewEnd)
        {
            if (IsGridLayout)
            {
                int lastGroup = FindLastVisibleGroup(viewEnd);
                return Mathf.Clamp(((lastGroup + 1) * GetGridConstraintCount()) - 1, 0, Mathf.Max(0, GetItemCount() - 1));
            }

            int count = GetItemCount();
            if (count <= 0)
            {
                return -1;
            }

            int low = 0;
            int high = count - 1;
            int result = 0;
            while (low <= high)
            {
                int mid = low + ((high - low) / 2);
                if (GetItemStartOffset(mid) < viewEnd)
                {
                    result = mid;
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }

            return result;
        }

        private int FindFirstVisibleGroup(float offset)
        {
            int count = GetGroupCount();
            if (count <= 0)
            {
                return 0;
            }

            int low = 0;
            int high = count - 1;
            int result = count - 1;
            while (low <= high)
            {
                int mid = low + ((high - low) / 2);
                if (GetGroupEndOffset(mid) > offset)
                {
                    result = mid;
                    high = mid - 1;
                }
                else
                {
                    low = mid + 1;
                }
            }

            return result;
        }

        private int FindLastVisibleGroup(float viewEnd)
        {
            int count = GetGroupCount();
            if (count <= 0)
            {
                return -1;
            }

            int low = 0;
            int high = count - 1;
            int result = 0;
            while (low <= high)
            {
                int mid = low + ((high - low) / 2);
                if (GetGroupStartOffset(mid) < viewEnd)
                {
                    result = mid;
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }

            return result;
        }

        private void KeepGridPositionAfterInsertOrRemove(int index, float oldOffset, bool inserted, int oldVisibleStartIndex)
        {
            if (oldVisibleStartIndex < 0)
            {
                SetScrollOffset(0f);
                return;
            }

            int itemsPerGroup = GetGridConstraintCount();
            int oldGroup = Mathf.Max(0, oldVisibleStartIndex / itemsPerGroup);
            int newGroup = oldGroup;

            if (inserted)
            {
                if (index <= oldVisibleStartIndex)
                {
                    newGroup = (oldVisibleStartIndex + 1) / itemsPerGroup;
                }
            }
            else if (index < oldVisibleStartIndex)
            {
                newGroup = Mathf.Max(0, (oldVisibleStartIndex - 1) / itemsPerGroup);
            }

            float delta = (newGroup - oldGroup) * (GetGridMainAxisCellSize() + _spacing);
            SetScrollOffset(oldOffset + delta);
        }

    }
}

