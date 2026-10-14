using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

namespace MiniGameKit.Core
{
    /// <summary>
    /// Shares resources by key and releases each resource after its final lease is disposed.
    /// This main-thread utility rejects same-key factory reentry and disposal from a factory.
    /// Disposing the cache releases all entries immediately, even while leases remain active;
    /// release failures are propagated once and are not retried.
    /// </summary>
    public sealed class RefCountedCache<TKey, TResource> : IDisposable
    {
        private readonly Dictionary<TKey, Entry> entries = new Dictionary<TKey, Entry>();
        private readonly Action<TResource> release;
        private bool disposed;

        /// <summary>
        /// Creates a cache using the supplied final-release action.
        /// </summary>
        public RefCountedCache(Action<TResource> release)
        {
            this.release = release ?? throw new ArgumentNullException(nameof(release));
        }

        /// <summary>
        /// Gets the number of currently cached keys.
        /// </summary>
        public int Count => entries.Count;

        /// <summary>
        /// Acquires a lease, creating the resource only when the key is absent.
        /// </summary>
        public IResourceLease<TResource> Acquire(TKey key, Func<TResource> factory)
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(RefCountedCache<TKey, TResource>));
            if (key == null)
                throw new ArgumentNullException(nameof(key));
            if (factory == null)
                throw new ArgumentNullException(nameof(factory));

            if (entries.TryGetValue(key, out Entry existing))
            {
                if (existing.IsCreating)
                {
                    throw new InvalidOperationException(
                        "A resource factory cannot acquire the same key while it is being created.");
                }

                existing.ReferenceCount++;
                return new Lease(this, key, existing.Resource);
            }

            var entry = new Entry();
            entries.Add(key, entry);
            TResource resource;
            try
            {
                resource = factory();
                if (ReferenceEquals(resource, null))
                    throw new InvalidOperationException("The resource factory returned null.");
            }
            catch
            {
                entries.Remove(key);
                throw;
            }

            entry.Commit(resource);
            return new Lease(this, key, resource);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (disposed)
                return;

            foreach (Entry entry in entries.Values)
            {
                if (entry.IsCreating)
                    throw new InvalidOperationException("The cache cannot be disposed by a resource factory.");
            }

            disposed = true;
            ExceptionDispatchInfo firstFailure = null;
            foreach (Entry entry in entries.Values)
            {
                try
                {
                    release(entry.Resource);
                }
                catch (Exception exception)
                {
                    if (firstFailure == null)
                        firstFailure = ExceptionDispatchInfo.Capture(exception);
                }
            }

            entries.Clear();
            if (firstFailure != null)
                firstFailure.Throw();
        }

        private void Release(TKey key, TResource resource)
        {
            if (disposed || !entries.TryGetValue(key, out Entry entry))
                return;
            if (!ReferenceEquals(entry.Resource, resource))
                return;

            entry.ReferenceCount--;
            if (entry.ReferenceCount > 0)
                return;

            entries.Remove(key);
            release(entry.Resource);
        }

        private sealed class Entry
        {
            public Entry()
            {
                ReferenceCount = 1;
                IsCreating = true;
            }

            public TResource Resource { get; private set; }
            public int ReferenceCount { get; set; }
            public bool IsCreating { get; private set; }

            public void Commit(TResource resource)
            {
                Resource = resource;
                IsCreating = false;
            }
        }

        private sealed class Lease : IResourceLease<TResource>
        {
            private RefCountedCache<TKey, TResource> owner;
            private readonly TKey key;

            public Lease(RefCountedCache<TKey, TResource> owner, TKey key, TResource resource)
            {
                this.owner = owner;
                this.key = key;
                Resource = resource;
            }

            public TResource Resource { get; }

            public void Dispose()
            {
                RefCountedCache<TKey, TResource> currentOwner = owner;
                if (currentOwner == null)
                    return;

                owner = null;
                currentOwner.Release(key, Resource);
            }
        }
    }
}
