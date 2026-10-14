using System;
using MiniGameKit.Core;
using UnityEngine.SceneManagement;

namespace MiniGameKit.Core
{
    internal sealed class SceneAssetHandle : ISceneHandle
    {
        private readonly Action<SceneAssetHandle> release;
        private bool isDisposed;

        public SceneAssetHandle(Scene scene, Action<SceneAssetHandle> release)
        {
            Scene = scene.IsValid() ? scene : throw new ArgumentException("Loaded scene is invalid.", nameof(scene));
            this.release = release;
        }

        public Scene Scene { get; }

        public void Dispose()
        {
            if (isDisposed)
            {
                return;
            }

            isDisposed = true;
            release?.Invoke(this);
        }
    }
}
