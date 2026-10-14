using System;
using MiniGameKit.Core;
using UnityEngine.SceneManagement;

namespace MiniGameKit.Assets.YooAsset
{
    internal sealed class YooSceneHandle : ISceneHandle
    {
        private readonly Action<YooSceneHandle> release;
        private bool isDisposed;

        internal YooSceneHandle(Scene scene, Action<YooSceneHandle> release)
        {
            Scene = scene.IsValid() ? scene : throw new ArgumentException("Loaded scene is invalid.", nameof(scene));
            this.release = release ?? throw new ArgumentNullException(nameof(release));
        }

        public Scene Scene { get; }

        public void Dispose()
        {
            if (isDisposed)
                return;

            isDisposed = true;
            release(this);
        }
    }
}
