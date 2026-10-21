using System;

namespace MiniGameKit.UI
{
    /// <summary>
    /// Serialized mapping from a view identity to its source address and UI layer.
    /// </summary>
    [Serializable]
    public sealed class UIConfigItem
    {
        /// <summary>
        /// Creates a configuration item for a stable view key.
        /// </summary>
        public UIConfigItem(UIViewKey viewKey, string address, UILayer layer)
        {
            viewKey.Validate(nameof(viewKey));
            this.viewKey = viewKey;
            this.address = address;
            this.layer = layer;
        }

        /// <summary>Gets the configured view key.</summary>
        public UIViewKey ViewKey => viewKey;

        /// <summary>Gets the canonical view address; built-in views use it only as an identity.</summary>
        public string Address => address;

        /// <summary>Gets the presentation layer for the view.</summary>
        public UILayer Layer => layer;
        /// <summary>Whether the view is authored on the application root instead of loaded remotely.</summary>
        public bool IsBuiltIn => isBuiltIn;

        [UnityEngine.SerializeField] private UIViewKey viewKey;
        [UnityEngine.SerializeField] private string address;
        [UnityEngine.SerializeField] private UILayer layer;
        [UnityEngine.SerializeField] private bool isBuiltIn;
    }
}
