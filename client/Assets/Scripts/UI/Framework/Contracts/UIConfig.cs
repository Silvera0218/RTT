using System;
using System.Collections.Generic;
using MiniGameKit.Core;
using UnityEngine;

namespace MiniGameKit.UI
{
    /// <summary>
    /// Owns the authoritative mapping from configured UI keys to prefab addresses and layers.
    /// </summary>
    [CreateAssetMenu(menuName = "MiniGameKit/UIConfig", fileName = "UIConfig")]
    public sealed class UIConfig : ScriptableObject
    {
        [SerializeField] private UIConfigItem[] items = Array.Empty<UIConfigItem>();

        private Dictionary<UIViewKey, UIConfigItem> entries;

        /// <summary>
        /// Gets the validated configuration for a view identity.
        /// </summary>
        public UIConfigItem Get(UIViewKey viewKey)
        {
            ValidateViewKey(viewKey);
            EnsureCache();
            if (!entries.TryGetValue(viewKey, out UIConfigItem item))
            {
                throw new InvalidOperationException("UIConfig is missing UI view key: " + viewKey + ".");
            }

            return item;
        }

        /// <summary>
        /// Validates that each configured key is unique and maps to a valid asset address and layer.
        /// </summary>
        public void ValidateForStartup()
        {
            entries = BuildEntries();
        }

        private void OnEnable()
        {
            entries = null;
        }

        private void OnValidate()
        {
            entries = null;
        }

        private void EnsureCache()
        {
            if (entries == null)
            {
                entries = BuildEntries();
            }
        }

        private Dictionary<UIViewKey, UIConfigItem> BuildEntries()
        {
            var result = new Dictionary<UIViewKey, UIConfigItem>();
            if (items == null)
            {
                throw new InvalidOperationException("UIConfig items must not be null.");
            }

            for (int index = 0; index < items.Length; index++)
            {
                UIConfigItem item = items[index];
                if (item == null)
                {
                    throw new InvalidOperationException("UIConfig contains a null item at index " + index + ".");
                }

                ValidateViewKey(item.ViewKey);
                ValidateLayer(item.Layer, item.ViewKey);
                ValidateAddress(item.Address);
                if (result.ContainsKey(item.ViewKey))
                {
                    throw new InvalidOperationException("UIConfig contains duplicate UI view key: " + item.ViewKey + ".");
                }

                result.Add(item.ViewKey, item);
            }

            return result;
        }

        private static void ValidateAddress(string address)
        {
            AssetAddress.Validate(address);
        }

        private static void ValidateViewKey(UIViewKey viewKey)
        {
            try
            {
                viewKey.Validate(nameof(viewKey));
            }
            catch (ArgumentException exception)
            {
                throw new InvalidOperationException("UIConfig contains an invalid UI view key.", exception);
            }
        }

        private static void ValidateLayer(UILayer layer, UIViewKey viewKey)
        {
            if (!Enum.IsDefined(typeof(UILayer), layer))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(layer), layer, "UIConfig contains an undefined UILayer for " + viewKey + ".");
            }
        }
    }
}
