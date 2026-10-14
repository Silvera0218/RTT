using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace MiniGameKit.UI
{
    /// <summary>
    /// Allows a loaded view to release its bindings before destruction.
    /// </summary>
    public interface IUIViewLifecycle
    {
        /// <summary>
        /// Releases view-owned bindings before its Unity object is destroyed.
        /// </summary>
        void Unbind();
    }

    /// <summary>
    /// Owns a loaded view, its mount, and its underlying asset handle.
    /// </summary>
    public interface ILoadedUIViewHandle<out TView> : IDisposable
        where TView : Component
    {
        /// <summary>
        /// Gets the loaded view while its handle is alive.
        /// </summary>
        TView View { get; }
    }

    /// <summary>
    /// Loads UI prefabs from configuration and mounts them by view identity.
    /// </summary>
    public interface IUIViewLoader : IDisposable
    {
        /// <summary>
        /// Loads and mounts the prefab configured for a view identity.
        /// </summary>
        Task<ILoadedUIViewHandle<TView>> LoadAsync<TView>(
            UIViewKey viewKey,
            CancellationToken cancellationToken)
            where TView : Component;
    }
}
