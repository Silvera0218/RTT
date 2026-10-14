using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using UnityEngine;

namespace MiniGameKit.Core
{
    /// <summary>
    /// Default main-thread runtime resource owner. Resources are released in reverse registration
    /// order. Registering after disposal performs immediate synchronous release.
    /// </summary>
    public sealed class RuntimeResourceScope : IRuntimeResourceScope
    {
        private readonly List<IDisposable> resources = new List<IDisposable>();
        private bool disposed;

        /// <inheritdoc />
        public TResource Own<TResource>(TResource resource) where TResource : UnityEngine.Object
        {
            if (resource == null)
                return null;

            return Own(resource, DestroyUnityObject);
        }

        /// <inheritdoc />
        public TResource Own<TResource>(TResource resource, Action<TResource> release)
        {
            if (release == null)
                throw new ArgumentNullException(nameof(release));

            OwnDisposable(new ActionDisposable(() => release(resource)));
            return resource;
        }

        /// <inheritdoc />
        public TResource OwnDisposable<TResource>(TResource resource) where TResource : IDisposable
        {
            if (resource == null)
                return default;

            if (disposed)
                resource.Dispose();
            else
                resources.Add(resource);
            return resource;
        }

        /// <inheritdoc />
        public IDisposable Own(Action release)
        {
            return OwnDisposable(new ActionDisposable(release));
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (disposed)
                return;

            disposed = true;
            ExceptionDispatchInfo firstFailure = null;
            for (int index = resources.Count - 1; index >= 0; index--)
            {
                try
                {
                    resources[index].Dispose();
                }
                catch (Exception exception)
                {
                    if (firstFailure == null)
                        firstFailure = ExceptionDispatchInfo.Capture(exception);
                }
            }

            resources.Clear();
            if (firstFailure != null)
                firstFailure.Throw();
        }

        private static void DestroyUnityObject<TResource>(TResource resource)
            where TResource : UnityEngine.Object
        {
            if (resource == null)
                return;

            if (UnityEngine.Application.isPlaying)
                UnityEngine.Object.Destroy(resource);
            else
                UnityEngine.Object.DestroyImmediate(resource);
        }
    }
}
