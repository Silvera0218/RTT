using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Application;
using MiniGameKit.Backend;
using MiniGameKit.Core;
using MiniGameKit.Data;
using MiniGameKit.UI;
using MiniGameKit;
using Rotation.Telemetry;

namespace Rotation
{
    public sealed class RotationApplicationModule : IApplicationModule, IStartupStep
    {
        private DataManager data;
        private RotationAudioService audio;
        private RotationHapticsService haptics;
        private Battle.RotationBattleFlow battles;
        private RotationTelemetryService telemetry;
        private RotationTelemetryLifecycle telemetryLifecycle;
        private RotationBackendPresence presence;
        private RotationCloudSave cloud;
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
            haptics = new RotationHapticsService(settings);
            registry.Register(haptics);
            telemetry = RotationTelemetryRuntimeFactory.Create();
            registry.Register<IRotationTelemetryService>(telemetry);
            RuntimeAudio.Configure(servicesRoot);
            settings.ApplyAudio();
            audio = new RotationAudioService(registry.Resolve<IAssetService>());
            registry.Register(audio);
            var gatewaySettings = RotationTelemetryGatewaySettings.LoadOptional();
            var loginDebug = gatewaySettings != null && gatewaySettings.DebugEventLogging
                ? new RotationTelemetryDebugLog(message => UnityEngine.Debug.Log(message)) : null;
            var backend = new HttpBackendClient(loginDebug == null ? null : loginDebug.Message);
            System.Action<string> backendLog = message => UnityEngine.Debug.Log("[Rotation.Backend] " + message);
            presence = new RotationBackendPresence(backend, backend, backendLog);
            cloud = new RotationCloudSave(backend, new PlayerPrefsStringStore(), backendLog);
            registry.Register<IBackendClient>(backend);
            data = new DataManager(registry.Resolve<IAssetService>());
            var provider = new ResourcesConfigAssetProvider(registry.Resolve<IAssetService>());
            data.Register(new ConstCfgs(provider));
            data.Register(new Battle.RotationItemConfigContainer(provider));
            data.Register(new Battle.RotationSpecialBlockConfigContainer(provider));
            data.Register(new Levels.RotationLevelConfigContainer(new ResourcesConfigAssetProvider(registry.Resolve<IAssetService>())));
            registry.Register(data);
            battles = new Battle.RotationBattleFlow(registry.Resolve<IUIViewLoader>(), registry.Resolve<IUISpriteAtlasService>(),
                registry.Resolve<ILoadingOverlayService>(), data, eventSystem, settings, telemetry);
            registry.Register(battles);
            var telemetryObject = new UnityEngine.GameObject("RotationTelemetryLifecycle");
            telemetryObject.transform.SetParent(servicesRoot, false);
            telemetryLifecycle = telemetryObject.AddComponent<RotationTelemetryLifecycle>();
            telemetryLifecycle.Initialize(CheckpointTelemetry, OnApplicationPause,
                () => { if (presence != null) _ = presence.TickAsync(UnityEngine.Time.realtimeSinceStartupAsDouble); });
            registry.Register(new LoginFlowController(registry.Resolve<IUIViewLoader>(),
                registry.Resolve<ILoadingOverlayService>(), registry.Resolve<IUISpriteAtlasService>(), backend, battles, telemetry, presence, cloud));
        }
        public IEnumerable<IStartupStep> CreateStartupSteps() { yield return this; }
        public async Task ExecuteAsync(IServiceScope scope, CancellationToken token)
        {
            telemetry.RecordSignupTransform(RotationRegistrationStep.GameStarted);
            Task dataInitialization = InitializeStageAsync("Config", () => data.InitializeAsync(token));
            Task audioInitialization = InitializeStageAsync("Audio", () => audio.InitializeAsync(token));
            await dataInitialization;
            telemetry.RecordSignupTransform(RotationRegistrationStep.ResourceLoaded);
            await audioInitialization;
            telemetry.RecordSignupTransform(RotationRegistrationStep.Initialized);
        }
        private static async Task InitializeStageAsync(string stage, System.Func<Task> initialize)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            UnityEngine.Debug.Log($"[Rotation.Startup] stage={stage} status=start");
            try
            {
                await initialize();
                UnityEngine.Debug.Log($"[Rotation.Startup] stage={stage} status=completed elapsedMs={clock.ElapsedMilliseconds}");
            }
            catch (System.OperationCanceledException)
            {
                UnityEngine.Debug.LogWarning($"[Rotation.Startup] stage={stage} status=cancelled elapsedMs={clock.ElapsedMilliseconds}");
                throw;
            }
            catch (System.Exception error)
            {
                UnityEngine.Debug.LogError($"[Rotation.Startup] stage={stage} status=failed elapsedMs={clock.ElapsedMilliseconds} error={error}");
                throw;
            }
        }
        public Task RollbackAsync(IServiceScope scope, CancellationToken token) { haptics?.Dispose(); audio.Dispose(); data.UnloadAll(); return Task.CompletedTask; }
        private void CheckpointTelemetry()
        {
            battles?.CheckpointTelemetrySession();
            telemetry?.Flush();
            if (cloud != null) _ = cloud.FlushAsync();
        }
        public void OnApplicationPause(bool paused)
        {
            try
            {
                telemetry?.SetApplicationPaused(paused);
                haptics?.SetPaused(paused); battles?.SetApplicationPaused(paused);
                if (paused) battles?.Save();
                CheckpointTelemetry();
            }
            finally
            {
                if (presence != null) _ = presence.SetPausedAsync(paused);
            }
        }
        public void OnApplicationQuit()
        {
            telemetryLifecycle?.Stop();
            try
            {
                battles?.Save();
                if (battles != null) battles.RecordTelemetryLogout();
                else telemetry?.RecordRoleLogout(0, 0, 0);
                telemetry?.Flush();
                if (cloud != null) _ = cloud.FlushAsync();
            }
            finally
            {
                if (presence != null) _ = presence.StopAsync();
            }
        }
        public void Shutdown()
        {
            telemetryLifecycle?.Stop();
            if (telemetryLifecycle != null) UnityEngine.Object.Destroy(telemetryLifecycle.gameObject);
            try
            {
                battles?.Save(); battles?.CheckpointTelemetrySession();
                if (cloud != null) _ = cloud.FlushAsync();
            }
            finally
            {
                presence?.Dispose();
                haptics?.Dispose(); battles?.Dispose(); telemetry?.Dispose(); RuntimeAudio.Clear(); audio?.Dispose();
            }
        }
    }
}
