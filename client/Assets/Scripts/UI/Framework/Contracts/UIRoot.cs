using System;
using System.Collections.Generic;
using UnityEngine;

namespace MiniGameKit.UI
{
    /// <summary>
    /// Scene-owned UI mount point whose direct children define the fixed UI layer contract.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UIRoot : MonoBehaviour
    {
        [SerializeField] private RectTransform bottom = null;
        [SerializeField] private RectTransform main = null;
        [SerializeField] private RectTransform hud = null;
        [SerializeField] private RectTransform popup = null;
        [SerializeField] private RectTransform toast = null;
        [SerializeField] private RectTransform top = null;

        /// <summary>
        /// Returns the validated layer transform for a UI layer.
        /// </summary>
        public RectTransform GetLayer(UILayer layer)
        {
            switch (layer)
            {
                case UILayer.Bottom:
                    return bottom;
                case UILayer.Main:
                    return main;
                case UILayer.Hud:
                    return hud;
                case UILayer.Popup:
                    return popup;
                case UILayer.Toast:
                    return toast;
                case UILayer.Top:
                    return top;
                default:
                    throw new ArgumentOutOfRangeException(nameof(layer), layer, "Unknown UI layer.");
            }
        }

        /// <summary>
        /// Validates the six direct layers without creating or repairing scene objects.
        /// </summary>
        public void ValidateForStartup()
        {
            ValidateDirectChildCount();
            RectTransform[] layers = GetLayers();
            ValidateUniqueReferences(layers);
            for (int index = 0; index < layers.Length; index++)
            {
                ValidateLayer(layers[index], (UILayer)index, index);
            }
        }

        private RectTransform[] GetLayers()
        {
            return new[] { bottom, main, hud, popup, toast, top };
        }

        private void ValidateDirectChildCount()
        {
            if (transform.childCount != 6)
            {
                throw new InvalidOperationException("UIRoot must have exactly six direct layer children.");
            }
        }

        private static void ValidateUniqueReferences(RectTransform[] layers)
        {
            var uniqueLayers = new HashSet<RectTransform>();
            for (int index = 0; index < layers.Length; index++)
            {
                RectTransform rectTransform = layers[index];
                UILayer layer = (UILayer)index;
                if (rectTransform == null)
                {
                    throw new InvalidOperationException(
                        "UIRoot is missing the " + layer + " layer reference.");
                }

                if (!uniqueLayers.Add(rectTransform))
                {
                    throw new InvalidOperationException("UIRoot layer references must be unique: " + layer + ".");
                }
            }
        }

        private void ValidateLayer(RectTransform rectTransform, UILayer layer, int index)
        {
            if (rectTransform.parent != transform)
            {
                throw new InvalidOperationException("UIRoot layer " + layer + " must be a direct child of UIRoot.");
            }

            if (rectTransform.name != layer.ToString())
            {
                throw new InvalidOperationException("UIRoot layer " + layer + " must be named " + layer + ".");
            }

            if (rectTransform.GetSiblingIndex() != index)
            {
                throw new InvalidOperationException("UIRoot layer " + layer + " must have sibling index " + index + ".");
            }

            if (rectTransform.anchorMin != Vector2.zero || rectTransform.anchorMax != Vector2.one
                || rectTransform.offsetMin != Vector2.zero || rectTransform.offsetMax != Vector2.zero)
            {
                throw new InvalidOperationException("UIRoot layer " + layer + " must use full-screen Stretch anchors.");
            }
        }
    }
}
