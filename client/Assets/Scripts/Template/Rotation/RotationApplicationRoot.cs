using System;
using System.Collections.Generic;
using MiniGameKit.Application;
using MiniGameKit.Assets.YooAsset;
using UnityEngine;

namespace Rotation
{
    public sealed class RotationApplicationRoot : ApplicationRootBase
    {
        [SerializeField] private MiniGameKit.Assets.YooAsset.MiniGameKitSettings settings;
        [SerializeField] private MiniGameKit.MiniGameKitSettings backendSettings;
        private MiniGameKit.MiniGameKitSettings runtimeSettings;

        protected override void ValidateProjectReferences()
        {
            if (settings == null || backendSettings == null) throw new InvalidOperationException("Rotation settings are missing.");
            settings.ValidateForStartup();
        }
        protected override AppServiceContext CreateApplicationContext(out IEnumerable<IApplicationModule> modules)
        {
            runtimeSettings = Instantiate(backendSettings);
            runtimeSettings.gameId = 1003;
            MiniGameKit.MiniGameKitSettings.OverrideInstance(runtimeSettings);
            modules = new IApplicationModule[] { new RotationApplicationModule(EventSystem) };
            return new AppServiceContext(MainCamera, UIRoot, UIConfig, RotationViews.Loading, EventSystem,
                ServicesRoot, settings.MainSceneAddress, new AssetService(settings),
                new MiniGameKit.Wechat.WechatScreenSafeAreaSource());
        }
        protected override void OnApplicationShutdown()
        {
            MiniGameKit.MiniGameKitSettings.OverrideInstance(null);
            if (runtimeSettings != null) Destroy(runtimeSettings);
        }
    }
}
