using System;
using System.Threading;

namespace MiniGameKit.Core
{
    /// <summary>
    /// Creates idempotent disposable tokens for event unsubscription and similar callbacks.
    /// </summary>
    public static class Subscription
    {
        /// <summary>
        /// Wraps an unsubscribe callback in an idempotent disposable.
        /// </summary>
        public static IDisposable Create(Action unsubscribe)
        {
            return new ActionDisposable(unsubscribe);
        }
    }

    /// <summary>
    /// Invokes an action at most once when disposed.
    /// </summary>
    public sealed class ActionDisposable : IDisposable
    {
        private Action dispose;

        /// <summary>
        /// Creates a disposable callback wrapper.
        /// </summary>
        public ActionDisposable(Action dispose)
        {
            this.dispose = dispose ?? throw new ArgumentNullException(nameof(dispose));
        }

        /// <inheritdoc />
        public void Dispose()
        {
            Action action = Interlocked.Exchange(ref dispose, null);
            if (action == null)
                return;

            action();
        }
    }
}
