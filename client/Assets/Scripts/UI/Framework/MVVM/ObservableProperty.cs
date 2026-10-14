using System;
using System.Collections.Generic;

namespace MiniGameKit.UI
{
    /// <summary>
    /// Stores a value and notifies subscribed observers when that value changes.
    /// </summary>
    public sealed class ObservableProperty<T>
    {
        private readonly List<Subscription> observers = new List<Subscription>();
        private T value;
        private long subscriptionVersion;
        private int notificationDepth;
        private bool needsCompaction;

        public ObservableProperty(T initialValue = default)
        {
            value = initialValue;
        }

        /// <summary>
        /// Gets or sets the current value. Setting a different value notifies active observers.
        /// </summary>
        public T Value
        {
            get => value;
            set
            {
                if (EqualityComparer<T>.Default.Equals(this.value, value))
                {
                    return;
                }

                this.value = value;
                long publishedVersion = subscriptionVersion;
                int startingCount = observers.Count;
                notificationDepth++;
                try
                {
                    for (int i = 0; i < startingCount; i++)
                    {
                        Subscription subscription = observers[i];
                        if (subscription.IsVisibleAt(publishedVersion))
                        {
                            subscription.Observer(value);
                        }
                    }
                }
                finally
                {
                    notificationDepth--;
                    if (notificationDepth == 0 && needsCompaction)
                    {
                        CompactRemovedObservers();
                    }
                }
            }
        }

        /// <summary>
        /// Subscribes an observer and, by default, immediately pushes the current value.
        /// If that immediate observer call throws, the subscription is revoked before the exception is rethrown.
        /// </summary>
        public IDisposable Subscribe(Action<T> observer, bool emitCurrentValue = true)
        {
            if (observer == null)
            {
                throw new ArgumentNullException(nameof(observer));
            }

            var subscription = new Subscription(
                this,
                observer,
                AdvanceSubscriptionVersion());
            observers.Add(subscription);
            if (emitCurrentValue)
            {
                try
                {
                    observer(value);
                }
                catch
                {
                    subscription.Dispose();
                    throw;
                }
            }

            return subscription;
        }

        private long AdvanceSubscriptionVersion()
        {
            subscriptionVersion++;
            return subscriptionVersion;
        }

        private void Unsubscribe(Subscription subscription)
        {
            if (!subscription.TryMarkRemoved(AdvanceSubscriptionVersion()))
            {
                return;
            }

            if (notificationDepth > 0)
            {
                // 当前通知保持开始时的订阅快照语义，物理移除延迟到最外层通知结束。
                needsCompaction = true;
                return;
            }

            observers.Remove(subscription);
            subscription.Detach();
        }

        private void CompactRemovedObservers()
        {
            for (int index = observers.Count - 1; index >= 0; index--)
            {
                Subscription subscription = observers[index];
                if (!subscription.IsRemoved)
                {
                    continue;
                }

                observers.RemoveAt(index);
                subscription.Detach();
            }

            needsCompaction = false;
        }

        private sealed class Subscription : IDisposable
        {
            private ObservableProperty<T> owner;
            private Action<T> observer;
            private readonly long addedVersion;
            private long removedVersion;

            internal Subscription(
                ObservableProperty<T> owner,
                Action<T> observer,
                long addedVersion)
            {
                this.owner = owner;
                this.observer = observer;
                this.addedVersion = addedVersion;
            }

            internal Action<T> Observer => observer;
            internal bool IsRemoved => removedVersion != 0;

            internal bool IsVisibleAt(long publishedVersion)
            {
                return addedVersion <= publishedVersion
                    && (removedVersion == 0 || removedVersion > publishedVersion);
            }

            internal bool TryMarkRemoved(long version)
            {
                if (removedVersion != 0)
                {
                    return false;
                }

                removedVersion = version;
                return true;
            }

            internal void Detach()
            {
                owner = null;
                observer = null;
            }

            public void Dispose()
            {
                ObservableProperty<T> currentOwner = owner;
                if (currentOwner == null || IsRemoved)
                {
                    return;
                }

                currentOwner.Unsubscribe(this);
            }
        }
    }
}
