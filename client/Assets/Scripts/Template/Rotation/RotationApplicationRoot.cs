using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Application;
using MiniGameKit.Assets.YooAsset;
using MiniGameKit.UI;
using UnityEngine;

namespace Rotation
{
    public sealed class RotationApplicationRoot : ApplicationRootBase
    {
        [SerializeField] private MiniGameKit.Assets.YooAsset.MiniGameKitSettings settings;
        [SerializeField] private MiniGameKit.MiniGameKitSettings backendSettings;
        [SerializeField] private LoadingView startupLoadingView;
        private MiniGameKit.MiniGameKitSettings runtimeSettings;

        protected override void ValidateProjectReferences()
        {
            if (settings == null || backendSettings == null) throw new InvalidOperationException("Rotation settings are missing.");
            settings.ValidateForStartup();
            if (startupLoadingView == null) throw new InvalidOperationException("Rotation built-in LoadingView is missing.");
            startupLoadingView.ValidateStartupBindings();
            if (startupLoadingView.transform.parent != UIRoot.GetLayer(UIConfig.Get(RotationViews.Loading).Layer)
                || !startupLoadingView.gameObject.activeInHierarchy)
                throw new InvalidOperationException("Rotation LoadingView must be active on its configured layer at startup.");
        }
        protected override AppServiceContext CreateApplicationContext(out IEnumerable<IApplicationModule> modules)
        {
            runtimeSettings = Instantiate(backendSettings);
            runtimeSettings.gameId = 1003;
            MiniGameKit.MiniGameKitSettings.OverrideInstance(runtimeSettings);
            modules = new IApplicationModule[] { new RotationApplicationModule(EventSystem, ServicesRoot) };
            return new AppServiceContext(MainCamera, UIRoot, UIConfig, RotationViews.Loading, EventSystem,
                ServicesRoot, settings.MainSceneAddress, new AssetService(settings),
                CreateSafeAreaSource(), startupLoadingView);
        }
        private static MiniGameKit.Core.IScreenSafeAreaSource CreateSafeAreaSource()
        {
#if UNITY_WEBGL && ROTATION_DOUYIN && !UNITY_EDITOR
            return new RotationDouyinSafeAreaSource();
#else
            return new MiniGameKit.Wechat.WechatScreenSafeAreaSource();
#endif
        }
        protected override Task<bool> WaitForStartupRetryAsync(Exception error, CancellationToken token)
            => startupLoadingView.WaitForRetryAsync("启动失败", "资源准备失败，请检查网络后重试。\n" + error.Message, false, token);
        protected override void OnApplicationShutdown()
        {
            MiniGameKit.MiniGameKitSettings.OverrideInstance(null);
            if (runtimeSettings != null) Destroy(runtimeSettings);
        }
    }
}
