using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.SceneManagement;

namespace MiniGameKit.Assets.YooAsset
{
    internal interface IAssetPackageAdapter : IDisposable
    {
        Task InitializeAsync(MiniGameKitSettings settings, CancellationToken cancellationToken);
        IAssetPackageOperation LoadAsset(string address, Type assetType, bool waitForCompletion);
        IScenePackageOperation LoadScene(string address, LoadSceneMode mode, bool waitForCompletion);
    }

    internal interface IAssetPackageOperation : IDisposable
    {
        Task Completion { get; }
        bool Succeeded { get; }
        string Error { get; }
        UnityEngine.Object Asset { get; }
    }

    internal interface IScenePackageOperation : IDisposable
    {
        Task Completion { get; }
        bool Succeeded { get; }
        string Error { get; }
        UnityEngine.SceneManagement.Scene Scene { get; }
    }
}
