using System;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Core;
using MiniGameKit.UI;
using UnityEngine;

namespace MiniGameKit.Sample
{
    /// <summary>The sole scene installer. Creates sample content under the application-owned Main UI layer.</summary>
    public sealed class SampleSceneInstaller : MonoBehaviour, IGameSceneInstaller
    {
        private SampleApp app;
        public Task InstallAsync(IServiceScope applicationScope, GameSceneContext sceneContext, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (app != null) throw new InvalidOperationException("Sample scene is already installed.");
            GameObject content = new GameObject("SampleContent", typeof(RectTransform));
            content.transform.SetParent(applicationScope.Resolve<IUIService>().GetLayer(UILayer.Main), false);
            var rect = (RectTransform)content.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            app = content.AddComponent<SampleApp>();
            try { app.Initialize(applicationScope); }
            catch { Uninstall(); throw; }
            return Task.CompletedTask;
        }

        public void Uninstall()
        {
            if (app == null) return;
            app.Shutdown();
            Destroy(app.gameObject);
            app = null;
        }
        private void OnDestroy() { Uninstall(); }
    }
}
