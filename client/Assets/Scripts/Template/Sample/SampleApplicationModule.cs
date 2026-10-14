using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Ads;
using MiniGameKit.Application;
using MiniGameKit.Backend;
using MiniGameKit.Core;
using MiniGameKit.Data;
using UnityEngine;

namespace MiniGameKit.Sample
{
    /// <summary>Registers template services and loads the existing configuration and account before installing the scene.</summary>
    public sealed class SampleApplicationModule : IApplicationModule, IStartupStep
    {
        private readonly string packageName;
        private readonly Transform servicesRoot;
        private SampleGameSession session;
        private DataManager data;

        public SampleApplicationModule(string packageName, Transform servicesRoot)
        {
            this.packageName = packageName;
            this.servicesRoot = servicesRoot;
        }

        public string Id => "sample.initialize";
        public string DisplayName => "加载示例配置与账号";
        public float ProgressWeight => 1f;

        public void RegisterServices(IServiceRegistry registry)
        {
            data = new DataManager(registry.Resolve<IAssetService>());
            data.RegisterDefaults();
            session = new SampleGameSession(MiniGameBackend.Client, registry.Resolve<IEventBus>());
            registry.Register(data);
            registry.Register(session);
            registry.Register<IRewardedAdService>(RewardedAdServiceFactory.Create(
                Resources.Load<RewardedAdSettings>("Config/RewardedAdSettings")));
            FrameEffectResourceCache.Configure(registry.Resolve<IAssetService>(), packageName);
            FrameEffectPool.Configure(servicesRoot);
            RuntimeAudio.Configure(servicesRoot);
        }

        public IEnumerable<IStartupStep> CreateStartupSteps()
        {
            yield return this;
        }

        public async Task ExecuteAsync(IServiceScope serviceScope, CancellationToken cancellationToken)
        {
            await data.InitializeAsync(cancellationToken);
            await session.InitializeAsync(cancellationToken);
        }

        public Task RollbackAsync(IServiceScope serviceScope, CancellationToken cancellationToken)
        {
            data?.UnloadAll();
            return Task.CompletedTask;
        }

        public void OnApplicationPause(bool paused) { if (paused) session?.SaveLocal(); }
        public void OnApplicationQuit() { session?.SaveLocal(); }

        public void Shutdown()
        {
            session?.SaveLocal();
            FrameEffectPool.Clear();
            FrameEffectResourceCache.Clear();
            RuntimeAudio.Clear();
            session = null;
            data = null; // Application scope disposes DataManager after all consumers have shut down.
        }
    }
}
