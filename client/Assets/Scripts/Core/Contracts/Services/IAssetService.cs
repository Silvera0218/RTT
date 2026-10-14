using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MiniGameKit.Core
{
    public interface IAssetHandle<out T> : IDisposable where T : UnityEngine.Object
    {
        T Asset { get; }
    }

    public interface ISceneHandle : IDisposable
    {
        Scene Scene { get; }
    }

    public interface IAssetService : IDisposable
    {
        Task InitializeAsync(CancellationToken cancellationToken);
        T Load<T>(string address) where T : UnityEngine.Object;
        Task<IAssetHandle<T>> LoadAsync<T>(string address, CancellationToken cancellationToken)
            where T : UnityEngine.Object;
        Task<ISceneHandle> LoadSceneAsync(
            string sceneName,
            LoadSceneMode mode,
            CancellationToken cancellationToken);
    }
}
