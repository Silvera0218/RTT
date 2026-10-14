using System;

namespace MiniGameKit.UI
{
    public abstract class ViewModelBase : IDisposable
    {
        private readonly BindingCollection bindings = new BindingCollection();
        private bool isDisposed;

        protected BindingCollection Bindings => bindings;

        public void Dispose()
        {
            if (isDisposed)
            {
                return;
            }

            isDisposed = true;
            bindings.Dispose();
            OnDispose();
        }

        protected virtual void OnDispose()
        {
        }
    }
}
