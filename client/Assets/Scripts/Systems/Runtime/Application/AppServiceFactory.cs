using System;
using MiniGameKit.Core;
using MiniGameKit.UI;

namespace MiniGameKit.Application
{
    /// <summary>
    /// Creates the application service scope and registers UI composition services.
    /// </summary>
    public sealed class AppServiceFactory : IServiceFactory<AppServiceContext>
    {
        /// <summary>
        /// Creates a child scope populated from the supplied application context.
        /// </summary>
        public IServiceScope CreateScope(AppServiceContext context, IServiceScope parent = null)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            var scope = new ServiceScope(parent);
            try
            {
                var deviceService = new DeviceService(safeAreaSource: context.ScreenSafeAreaSource);
                var timeService = new TimeService();
                var eventBus = new EventBus();
                IAssetService assetService = context.AssetService;
                var uiSpriteAtlasService = new UISpriteAtlasService(assetService);
                var uiService = new UIService(
                    context.UIRoot,
                    context.UIConfig,
                    deviceService);
                var viewLoader = new UIViewLoader(assetService, uiService, context.UIConfig);
                if (context.StartupLoadingView != null)
                {
                    var safeArea = context.StartupLoadingView.GetComponent<UISafeAreaAdapter>();
                    if (safeArea != null) safeArea.Bind(deviceService);
                }
                var loadingOverlayService = context.StartupLoadingView != null
                    ? new LoadingOverlayService(context.StartupLoadingView)
                    : new LoadingOverlayService(viewLoader, context.LoadingViewKey);

                scope.Register<IAssetService>(assetService);
                scope.Register<IUISpriteAtlasService>(uiSpriteAtlasService);
                scope.Register<IDeviceService>(deviceService);
                scope.Register<ITimeService>(timeService);
                scope.Register<IEventBus>(eventBus);
                scope.Register<IUIService>(uiService);
                scope.Register<IUIViewLoader>(viewLoader);
                scope.Register<ILoadingOverlayService>(loadingOverlayService);
                return scope;
            }
            catch
            {
                scope.Dispose();
                throw;
            }
        }
    }
}
