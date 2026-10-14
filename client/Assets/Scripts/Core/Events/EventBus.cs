using System;
using System.Collections.Generic;
using MiniGameKit.Core;

namespace MiniGameKit.Core
{
    public sealed class EventBus : IEventBus
    {
        private readonly Dictionary<Type, EventSubscriptions> subscriptions = new Dictionary<Type, EventSubscriptions>();
        private bool isDisposed;

        public IDisposable Subscribe<TEvent>(Action<TEvent> handler)
        {
            ThrowIfDisposed();
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            Type eventType = typeof(TEvent);
            if (!subscriptions.TryGetValue(eventType, out EventSubscriptions handlers))
            {
                handlers = new EventSubscriptions();
                subscriptions.Add(eventType, handlers);
            }

            var subscription = new Subscription<TEvent>(this, handlers, handler, handlers.AdvanceVersion());
            handlers.Entries.Add(subscription);
            return subscription;
        }

        public void Publish<TEvent>(TEvent value)
        {
            ThrowIfDisposed();
            if (!subscriptions.TryGetValue(typeof(TEvent), out EventSubscriptions handlers) || handlers.Entries.Count == 0)
            {
                return;
            }

            long publishedVersion = handlers.Version;
            int startingCount = handlers.Entries.Count;
            handlers.PublishDepth++;
            try
            {
                for (int i = 0; i < startingCount; i++)
                {
                    var subscription = (Subscription<TEvent>)handlers.Entries[i];
                    if (subscription.IsVisibleAt(publishedVersion))
                    {
                        subscription.Handler(value);
                    }
                }
            }
            finally
            {
                handlers.PublishDepth--;
                if (handlers.PublishDepth == 0 && handlers.NeedsCompaction)
                {
                    handlers.CompactRemovedEntries();
                }
            }
        }

        public void Dispose()
        {
            if (isDisposed)
            {
                return;
            }

            isDisposed = true;
            foreach (EventSubscriptions handlers in subscriptions.Values)
            {
                for (int i = 0; i < handlers.Entries.Count; i++)
                {
                    handlers.Entries[i].DetachOwner();
                }
            }

            subscriptions.Clear();
        }

        private void Unsubscribe(EventSubscriptions handlers, ISubscription subscription)
        {
            if (isDisposed)
            {
                return;
            }

            subscription.MarkRemoved(handlers.AdvanceVersion());
            if (handlers.PublishDepth > 0)
            {
                handlers.NeedsCompaction = true;
                return;
            }

            handlers.Entries.Remove(subscription);
        }

        private void ThrowIfDisposed()
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException(nameof(EventBus));
            }
        }

        private interface ISubscription
        {
            bool IsRemoved { get; }

            void DetachOwner();

            void MarkRemoved(long version);
        }

        private sealed class EventSubscriptions
        {
            public readonly List<ISubscription> Entries = new List<ISubscription>();

            public bool NeedsCompaction { get; set; }

            public int PublishDepth { get; set; }

            public long Version { get; private set; }

            public long AdvanceVersion()
            {
                Version++;
                return Version;
            }

            public void CompactRemovedEntries()
            {
                int writeIndex = 0;
                for (int readIndex = 0; readIndex < Entries.Count; readIndex++)
                {
                    ISubscription subscription = Entries[readIndex];
                    if (subscription.IsRemoved)
                    {
                        continue;
                    }

                    if (writeIndex != readIndex)
                    {
                        Entries[writeIndex] = subscription;
                    }

                    writeIndex++;
                }

                if (writeIndex < Entries.Count)
                {
                    Entries.RemoveRange(writeIndex, Entries.Count - writeIndex);
                }

                NeedsCompaction = false;
            }
        }

        private sealed class Subscription<TEvent> : IDisposable, ISubscription
        {
            private EventBus owner;
            private readonly EventSubscriptions eventSubscriptions;
            private readonly long addedVersion;
            private long removedVersion;

            public Subscription(
                EventBus owner,
                EventSubscriptions eventSubscriptions,
                Action<TEvent> handler,
                long addedVersion)
            {
                this.owner = owner;
                this.eventSubscriptions = eventSubscriptions;
                this.addedVersion = addedVersion;
                Handler = handler;
            }

            public Action<TEvent> Handler { get; }

            public bool IsRemoved => removedVersion != 0;

            public void Dispose()
            {
                EventBus currentOwner = owner;
                if (currentOwner == null)
                {
                    return;
                }

                owner = null;
                currentOwner.Unsubscribe(eventSubscriptions, this);
            }

            public void DetachOwner()
            {
                owner = null;
            }

            public bool IsVisibleAt(long version)
            {
                return addedVersion <= version && (removedVersion == 0 || removedVersion > version);
            }

            public void MarkRemoved(long version)
            {
                removedVersion = version;
            }
        }
    }
}
