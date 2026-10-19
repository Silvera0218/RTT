using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Core;
using UnityEngine;

namespace Rotation
{
    public sealed class RotationSceneInstaller : MonoBehaviour, IGameSceneInstaller
    {
        private LoginFlowController flow;
        public Task InstallAsync(IServiceScope scope, GameSceneContext context, CancellationToken token)
        {
            flow = scope.Resolve<LoginFlowController>();
            return flow.RunAsync(token);
        }
        public void Uninstall() { flow?.Dispose(); flow = null; }
        private void OnDestroy() => Uninstall();
    }
}
