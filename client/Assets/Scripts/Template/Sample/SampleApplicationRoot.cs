using System;
using System.Collections.Generic;
using MiniGameKit.Application;
using MiniGameKit.Assets.YooAsset;
using MiniGameKit.UI;
using UnityEngine;

namespace MiniGameKit.Sample
{
    /// <summary>Template composition: Bootstrap owns infrastructure, modules own example behavior.</summary>
    public sealed class SampleApplicationRoot : ApplicationRootBase
    {
        [SerializeField] private MiniGameKit.Assets.YooAsset.MiniGameKitSettings settings;
        [SerializeField] private global::MiniGameKit.MiniGameKitSettings backendSettings;

        protected override void ValidateProjectReferences()
        {
            if (settings == null || backendSettings == null)
                throw new InvalidOperationException("Sample root requires asset and backend settings. Run the entry migration menu.");
            settings.ValidateForStartup();
        }

        protected override AppServiceContext CreateApplicationContext(out IEnumerable<IApplicationModule> modules)
        {
            global::MiniGameKit.MiniGameKitSettings.OverrideInstance(backendSettings);
            var assets = new AssetService(settings);
            modules = new IApplicationModule[] { new SampleApplicationModule(settings.PackageName, ServicesRoot) };
            return new AppServiceContext(MainCamera, UIRoot, UIConfig, new UIViewKey("sample.loading"),
                EventSystem, ServicesRoot, settings.MainSceneAddress, assets,
                new MiniGameKit.Wechat.WechatScreenSafeAreaSource());
        }
    }
}
