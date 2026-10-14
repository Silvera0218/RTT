using System;

namespace MiniGameKit.Core
{
    public interface IEventBus : IDisposable
    {
        IDisposable Subscribe<TEvent>(Action<TEvent> handler);

        void Publish<TEvent>(TEvent value);
    }
}
