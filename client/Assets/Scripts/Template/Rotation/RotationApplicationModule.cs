using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Application;
using MiniGameKit.Backend;
using MiniGameKit.Core;
using MiniGameKit.Data;
using MiniGameKit.UI;
using MiniGameKit;

namespace Rotation
{
    public sealed class RotationApplicationModule : IApplicationModule, IStartupStep
    {
        private DataManager data;
        private RotationAudioService audio;
        private Battle.RotationBattleFlow battles;
        private readonly UnityEngine.EventSystems.EventSystem eventSystem;
        private readonly UnityEngine.Transform servicesRoot;
        public RotationApplicationModule(UnityEngine.EventSystems.EventSystem eventSystem, UnityEngine.Transform servicesRoot)
        { this.eventSystem = eventSystem; this.servicesRoot = servicesRoot; }
        public string Id => "rotation.configure";
        public string DisplayName => "正在加载配置";
        public float ProgressWeight => 1f;
        public void RegisterServices(IServiceRegistry registry)
        {
            var settings = new RotationSettingsService(new PlayerPrefsStringStore());
            registry.Register(settings);
            RuntimeAudio.Configure(servicesRoot);
            settings.ApplyAudio();
            audio = new RotationAudioService(registry.Resolve<IAssetService>());
            registry.Register(audio);
            var backend = new HttpBackendClient();
            registry.Register<IBackendClient>(backend);
            data = new DataManager(registry.Resolve<IAssetService>());
            var provider = new ResourcesConfigAssetProvider(registry.Resolve<IAssetService>());
            data.Register(new ConstCfgs(provider));
            data.Register(new Battle.RotationItemConfigContainer(provider));
            data.Register(new Battle.RotationSpecialBlockConfigContainer(provider));
            data.Register(new Levels.RotationLevelConfigContainer(new ResourcesConfigAssetProvider(registry.Resolve<IAssetService>())));
            registry.Register(data);
            battles = new Battle.RotationBattleFlow(registry.Resolve<IUIViewLoader>(), registry.Resolve<IUISpriteAtlasService>(),
                registry.Resolve<ILoadingOverlayService>(), data, eventSystem, settings, RotationFeatureSettings.ReadShopEnabled());
            registry.Register(battles);
            registry.Register(new LoginFlowController(registry.Resolve<IUIViewLoader>(),
                registry.Resolve<ILoadingOverlayService>(), registry.Resolve<IUISpriteAtlasService>(), backend, battles));
        }
        public IEnumerable<IStartupStep> CreateStartupSteps() { yield return this; }
        public async Task ExecuteAsync(IServiceScope scope, CancellationToken token)
        { await data.InitializeAsync(token); await audio.InitializeAsync(token); }
        public Task RollbackAsync(IServiceScope scope, CancellationToken token) { audio.Dispose(); data.UnloadAll(); return Task.CompletedTask; }
        public void OnApplicationPause(bool paused) => battles?.SetApplicationPaused(paused);
        public void OnApplicationQuit() => battles?.Save();
        public void Shutdown() { battles?.Dispose(); RuntimeAudio.Clear(); audio?.Dispose(); }
    }
}
