using System;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Core;
using UnityEngine.U2D;

namespace MiniGameKit.UI
{
    public interface IUISpriteAtlasService : IDisposable
    {
        Task<IAssetHandle<SpriteAtlas>> LoadAsync(
            string atlasName,
            CancellationToken cancellationToken);
    }
}
