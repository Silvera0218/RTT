using System;
using MiniGameKit.Core;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit.UI
{
    /// <summary>
    /// Applies display-safe offsets only to explicitly authored content targets. Backgrounds stay full screen.
    /// The UI service binds the shared device service after mounting the view.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class UISafeAreaAdapter : MonoBehaviour
    {
        [Serializable]
        private sealed class TargetBinding
        {
            [SerializeField] private RectTransform target = null;
            // Influence anchors describe safe-area attachment without changing the prefab's actual anchors.
            // Equal values translate a fixed-size group; a 0..1 span insets a stretch content container.
            [SerializeField] private Vector2 safeAnchorMin = new Vector2(0.5f, 0.5f);
            [SerializeField] private Vector2 safeAnchorMax = new Vector2(0.5f, 0.5f);
            [SerializeField] private bool avoidMenuButton = false;

            public RectTransform Target => target;
            public Vector2 SafeAnchorMin => safeAnchorMin;
            public Vector2 SafeAnchorMax => safeAnchorMax;
            public bool AvoidMenuButton => avoidMenuButton;
        }

        private struct TargetState
        {
            public RectTransform Parent;
            public Vector2 OffsetMin;
            public Vector2 OffsetMax;
        }

        [SerializeField] private TargetBinding[] targets = Array.Empty<TargetBinding>();
        [SerializeField, Min(0f)] private float menuButtonPadding = 12f;
        private TargetState[] originalStates;
        private RectTransform displayRoot;
        private IDeviceService deviceService;
        private bool applying;

        /// <summary>Binds metrics once the view has been mounted; captures authored offsets only once.</summary>
        public void Bind(IDeviceService service)
        {
            if (service == null) throw new ArgumentNullException(nameof(service));
            if (originalStates == null) CaptureTargets();
            deviceService = service;
            ApplyNow();
        }

        private void CaptureTargets()
        {
            ValidateBindings();
            displayRoot = (RectTransform)transform;
            var states = new TargetState[targets.Length];
            for (int index = 0; index < targets.Length; index++)
            {
                RectTransform target = targets[index].Target;
                states[index] = new TargetState
                {
                    Parent = (RectTransform)target.parent,
                    OffsetMin = target.offsetMin,
                    OffsetMax = target.offsetMax
                };
            }
            originalStates = states;
        }

        /// <summary>校验序列化契约，供运行时和构建审计共同使用；不修改布局。</summary>
        public void ValidateBindings()
        {
            var root = (RectTransform)transform;
            if (float.IsNaN(menuButtonPadding) || float.IsInfinity(menuButtonPadding) || menuButtonPadding < 0f)
                throw new InvalidOperationException(name + " has invalid menu-button padding.");
            if (targets == null || targets.Length == 0)
                throw new InvalidOperationException(name + " safe-area adapter has no serialized targets.");
            for (int index = 0; index < targets.Length; index++)
            {
                RectTransform target = targets[index]?.Target;
                if (target == null || target == root || !target.IsChildOf(root))
                    throw new InvalidOperationException(name + " has an invalid safe-area target at index " + index + ".");
                Vector2 min = targets[index].SafeAnchorMin;
                Vector2 max = targets[index].SafeAnchorMax;
                if (!ValidAnchor(min) || !ValidAnchor(max) || min.x > max.x || min.y > max.y)
                    throw new InvalidOperationException(name + " has invalid safe-area anchors: " + target.name + ".");
                var fitter = target.GetComponent<AspectRatioFitter>();
                var sizeFitter = target.GetComponent<ContentSizeFitter>();
                var parentLayout = target.parent.GetComponent<LayoutGroup>();
                if ((fitter != null && fitter.enabled && fitter.aspectMode != AspectRatioFitter.AspectMode.None)
                    || (sizeFitter != null && sizeFitter.enabled
                        && (sizeFitter.horizontalFit != ContentSizeFitter.FitMode.Unconstrained
                            || sizeFitter.verticalFit != ContentSizeFitter.FitMode.Unconstrained))
                    || (parentLayout != null && parentLayout.enabled))
                    throw new InvalidOperationException(name + " safe-area target is controlled by another layout component: " + target.name + ".");
                for (int previous = 0; previous < index; previous++)
                {
                    RectTransform other = targets[previous].Target;
                    if (target == other || target.IsChildOf(other) || other.IsChildOf(target))
                        throw new InvalidOperationException(name + " safe-area targets overlap: " + target.name + ".");
                }
            }
        }

        private static bool ValidAnchor(Vector2 anchor)
            => anchor.x >= 0f && anchor.x <= 1f && anchor.y >= 0f && anchor.y <= 1f;

        private void OnEnable() => ApplyNow();
        private void LateUpdate() => Apply(false);
        private void OnRectTransformDimensionsChange() => Apply(false);
        private void OnApplicationFocus(bool focused) { if (focused) ApplyNow(); }
        private void OnApplicationPause(bool paused) { if (!paused) ApplyNow(); }

        /// <summary>Refreshes platform metrics and reapplies from the original layout, never from previous offsets.</summary>
        public void ApplyNow() => Apply(true);

        private void Apply(bool forceRefresh)
        {
            if (applying || deviceService == null || !isActiveAndEnabled || originalStates == null)
                return;
            Vector2 size = displayRoot.rect.size;
            if (size.x <= 0f || size.y <= 0f) return;

            applying = true;
            try
            {
                SafeAreaInsets insets = deviceService.GetSafeArea(forceRefresh);
                for (int index = 0; index < targets.Length; index++)
                {
                    TargetBinding binding = targets[index];
                    TargetState original = originalStates[index];
                    if (binding.Target == null || original.Parent == null) continue;
                    Vector2 minDelta = insets.GetOffset(size, binding.SafeAnchorMin, binding.AvoidMenuButton, menuButtonPadding);
                    Vector2 maxDelta = insets.GetOffset(size, binding.SafeAnchorMax, binding.AvoidMenuButton, menuButtonPadding);
                    // Convert through the display root, even when an intermediate container uses AspectRatioFitter.
                    Vector2 localMin = original.Parent.InverseTransformVector(displayRoot.TransformVector(minDelta));
                    Vector2 localMax = original.Parent.InverseTransformVector(displayRoot.TransformVector(maxDelta));
                    SetOffsets(binding.Target, original.OffsetMin + localMin, original.OffsetMax + localMax);
                }
            }
            finally
            {
                applying = false;
            }
        }

        private void OnDisable()
        {
            if (originalStates == null) return;
            applying = true;
            try
            {
                for (int index = 0; index < targets.Length; index++)
                    if (targets[index].Target != null)
                        SetOffsets(targets[index].Target, originalStates[index].OffsetMin, originalStates[index].OffsetMax);
            }
            finally
            {
                applying = false;
            }
        }

        private static void SetOffsets(RectTransform target, Vector2 min, Vector2 max)
        {
            if (target.offsetMin != min) target.offsetMin = min;
            if (target.offsetMax != max) target.offsetMax = max;
        }
    }
}
