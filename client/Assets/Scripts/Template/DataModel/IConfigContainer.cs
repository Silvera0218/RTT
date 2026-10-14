using System;
using System.Threading;
using System.Threading.Tasks;

namespace MiniGameKit.Data
{
    public interface IConfigContainer : IDisposable
    {
        string ConfigName { get; }
        bool IsLoaded { get; }

        Task LoadAsync(CancellationToken ct = default);
        void Unload();
    }
}
