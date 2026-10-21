using System;
using MiniGameKit.Core;
using MiniGameKit.UI;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MiniGameKit.Application
{
    /// <summary>
    /// Supplies the process-lifetime Unity references and configuration required for application services.
    /// </summary>
    public sealed class AppServiceContext
    {
        /// <summary>
        /// Creates a validated application service context.
        /// </summary>
        public AppServiceContext(
            UnityEngine.Camera mainCamera,
            UIRoot uiRoot,
            UIConfig uiConfig,
            UIViewKey loadingViewKey,
            EventSystem eventSystem,
            Transform servicesRoot,
            string mainSceneAddress,
            IAssetService assetService,
            IScreenSafeAreaSource screenSafeAreaSource = null,
            LoadingView startupLoadingView = null)
        {
            MainCamera = mainCamera != null ? mainCamera : throw new ArgumentNullException(nameof(mainCamera));
            UIRoot = uiRoot != null ? uiRoot : throw new ArgumentNullException(nameof(uiRoot));
            UIConfig = uiConfig != null ? uiConfig : throw new ArgumentNullException(nameof(uiConfig));
            loadingViewKey.Validate(nameof(loadingViewKey));
            LoadingViewKey = loadingViewKey;
            EventSystem = eventSystem != null ? eventSystem : throw new ArgumentNullException(nameof(eventSystem));
            ServicesRoot = servicesRoot != null ? servicesRoot : throw new ArgumentNullException(nameof(servicesRoot));
            AssetAddress.Validate(mainSceneAddress);
            MainSceneAddress = mainSceneAddress;
            AssetService = assetService ?? throw new ArgumentNullException(nameof(assetService));
            ScreenSafeAreaSource = screenSafeAreaSource;
            StartupLoadingView = startupLoadingView;
        }

        /// <summary>Gets the persistent application camera.</summary>
        public UnityEngine.Camera MainCamera { get; }
        /// <summary>Gets the validated UI root.</summary>
        public UIRoot UIRoot { get; }
        /// <summary>Gets the authoritative UI configuration.</summary>
        public UIConfig UIConfig { get; }
        /// <summary>Gets the product-provided key for the application loading overlay.</summary>
        public UIViewKey LoadingViewKey { get; }
        /// <summary>Gets the persistent event system.</summary>
        public EventSystem EventSystem { get; }
        /// <summary>Gets the root that owns application service objects.</summary>
        public Transform ServicesRoot { get; }
        /// <summary>Gets the product-provided address of the first application scene.</summary>
        public string MainSceneAddress { get; }
        /// <summary>Gets the product-selected asset implementation.</summary>
        public IAssetService AssetService { get; }
        /// <summary>Gets the optional product-selected platform safe-area reader.</summary>
        public IScreenSafeAreaSource ScreenSafeAreaSource { get; }
        /// <summary>Gets the optional scene-authored overlay available before asset initialization.</summary>
        public LoadingView StartupLoadingView { get; }
    }
}
