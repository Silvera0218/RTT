using System;

namespace MiniGameKit.Core
{
    /// <summary>
    /// Represents one reference-counted ownership claim on a resource.
    /// The resource must not be used after this lease is disposed.
    /// </summary>
    public interface IResourceLease<out TResource> : IDisposable
    {
        /// <summary>
        /// Gets the shared resource while this lease is alive.
        /// </summary>
        TResource Resource { get; }
    }
}
