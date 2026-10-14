using System;
using UnityEngine;

namespace MiniGameKit.Core
{
    /// <summary>
    /// Owns resources created for one runtime lifetime and releases them in reverse order.
    /// Registering after disposal releases the resource synchronously. Null Unity objects and
    /// null disposables are ignored; release failures are propagated and are never retried.
    /// </summary>
    public interface IRuntimeResourceScope : IDisposable
    {
        /// <summary>
        /// Registers a Unity object created by this scope.
        /// </summary>
        TResource Own<TResource>(TResource resource) where TResource : UnityEngine.Object;

        /// <summary>
        /// Registers a resource with an explicit release action. The resource value may be null.
        /// </summary>
        TResource Own<TResource>(TResource resource, Action<TResource> release);

        /// <summary>
        /// Registers a disposable resource and returns it for fluent construction. Null is ignored.
        /// </summary>
        TResource OwnDisposable<TResource>(TResource resource) where TResource : IDisposable;

        /// <summary>
        /// Registers a release action as an owned disposable token.
        /// </summary>
        IDisposable Own(Action release);
    }

}
