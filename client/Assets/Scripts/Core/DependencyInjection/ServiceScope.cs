using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using MiniGameKit.Core;

namespace MiniGameKit.Core
{
    public sealed class ServiceScope : IServiceScope
    {
        private readonly Dictionary<Type, object> services = new Dictionary<Type, object>();
        private readonly List<IDisposable> ownedDisposables = new List<IDisposable>();
        private readonly IServiceScope parent;

        public ServiceScope(IServiceScope parent = null)
        {
            this.parent = parent;
        }

        public bool IsDisposed { get; private set; }

        public void Register<T>(T service) where T : class
        {
            ThrowIfDisposed();
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            Type contract = typeof(T);
            if (services.ContainsKey(contract))
            {
                throw new InvalidOperationException("Service contract is already registered: " + contract.FullName);
            }

            services.Add(contract, service);
            if (service is IDisposable disposable && !ContainsReference(ownedDisposables, disposable))
            {
                ownedDisposables.Add(disposable);
            }
        }

        public T Resolve<T>() where T : class
        {
            ThrowIfDisposed();
            if (TryResolve<T>(out T service))
            {
                return service;
            }

            throw new InvalidOperationException("Service contract is not registered: " + typeof(T).FullName);
        }

        public bool TryResolve<T>(out T service) where T : class
        {
            ThrowIfDisposed();
            if (services.TryGetValue(typeof(T), out object value))
            {
                service = (T)value;
                return true;
            }

            if (parent != null)
            {
                return parent.TryResolve(out service);
            }

            service = null;
            return false;
        }

        public IServiceScope CreateChildScope()
        {
            ThrowIfDisposed();
            return new ServiceScope(this);
        }

        public void Dispose()
        {
            if (IsDisposed)
            {
                return;
            }

            IsDisposed = true;
            ExceptionDispatchInfo firstFailure = null;
            for (int i = ownedDisposables.Count - 1; i >= 0; i--)
            {
                try
                {
                    ownedDisposables[i].Dispose();
                }
                catch (Exception exception)
                {
                    if (firstFailure == null)
                        firstFailure = ExceptionDispatchInfo.Capture(exception);
                }
            }

            ownedDisposables.Clear();
            services.Clear();
            firstFailure?.Throw();
        }

        private static bool ContainsReference(List<IDisposable> values, IDisposable candidate)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (ReferenceEquals(values[i], candidate))
                {
                    return true;
                }
            }

            return false;
        }

        private void ThrowIfDisposed()
        {
            if (IsDisposed)
            {
                throw new ObjectDisposedException(nameof(ServiceScope));
            }
        }
    }
}
