using System;
using System.Collections.Generic;

namespace MiniGameKit.UI
{
    public sealed class BindingCollection : IDisposable
    {
        private readonly List<IDisposable> bindings = new List<IDisposable>();
        private bool isDisposed;

        public T Add<T>(T binding) where T : IDisposable
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException(nameof(BindingCollection));
            }

            if (binding == null)
            {
                throw new ArgumentNullException(nameof(binding));
            }

            bindings.Add(binding);
            return binding;
        }

        public void Dispose()
        {
            if (isDisposed)
            {
                return;
            }

            isDisposed = true;
            for (int i = bindings.Count - 1; i >= 0; i--)
            {
                bindings[i].Dispose();
            }

            bindings.Clear();
        }
    }
}
