using System;

namespace MiniGameKit.Core
{
    public interface IServiceScope : IServiceRegistry, IDisposable
    {
        bool IsDisposed { get; }

        IServiceScope CreateChildScope();
    }
}
