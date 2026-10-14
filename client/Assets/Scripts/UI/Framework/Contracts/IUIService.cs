using System;
using UnityEngine;

namespace MiniGameKit.UI
{
    /// <summary>
    /// Defines the fixed bottom-to-top ordering of UI presentation layers.
    /// </summary>
    public enum UILayer
    {
        Bottom,
        Main,
        Hud,
        Popup,
        Toast,
        Top
    }

    /// <summary>
    /// Owns one mounted UI transform until disposal destroys its GameObject.
    /// </summary>
    public interface IUIViewHandle : IDisposable
    {
        /// <summary>
        /// Gets the mounted view while its handle is alive.
        /// </summary>
        Transform ViewTransform { get; }
    }

    /// <summary>
    /// Provides validated UI layers and mounts configured views into them.
    /// </summary>
    public interface IUIService : IDisposable
    {
        /// <summary>
        /// Gets the validated scene-owned root used for UI mounting.
        /// </summary>
        UIRoot UIRoot { get; }

        /// <summary>
        /// Gets a presentation layer from the validated root.
        /// </summary>
        RectTransform GetLayer(UILayer layer);

        /// <summary>
        /// Mounts a view using the layer configured for its view identity.
        /// </summary>
        IUIViewHandle Mount(Transform view, UIViewKey viewKey);
    }
}
