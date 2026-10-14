using System;
using System.Threading;
using System.Threading.Tasks;

namespace MiniGameKit.UI
{
    public interface ILoadingOverlayService : IDisposable
    {
        Task ShowAsync(CancellationToken cancellationToken);
        void SetProgress(float progress, string status);
        void Hide();
    }
}
