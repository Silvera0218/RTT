using System;
using System.Runtime.InteropServices;
using MiniGameKit.Backend;

namespace Rotation
{
    public enum RotationPlatformKind { Manual, Wechat, Douyin }

    public static class RotationPlatform
    {
        public static RotationPlatformKind Current
        {
            get
            {
#if ROTATION_WECHAT && ROTATION_DOUYIN
                throw new InvalidOperationException("ROTATION_WECHAT and ROTATION_DOUYIN are mutually exclusive.");
#elif UNITY_EDITOR
                return RotationPlatformKind.Manual;
#elif UNITY_WEBGL && ROTATION_WECHAT
                return RotationPlatformKind.Wechat;
#elif UNITY_WEBGL && ROTATION_DOUYIN
                return RotationPlatformKind.Douyin;
#else
                return RotationPlatformKind.Manual;
#endif
            }
        }

        public static BackendPlatform AccountPlatform => Current == RotationPlatformKind.Wechat
            ? BackendPlatform.Wx : Current == RotationPlatformKind.Douyin ? BackendPlatform.Tt : BackendPlatform.Debug;

        public static string ResolveApiUrl()
        {
            string environment = "test";
#if UNITY_WEBGL && !UNITY_EDITOR
            if (Current != RotationPlatformKind.Manual)
                environment = RotationGetEnvironment((int)Current);
#endif
            bool production;
            switch (environment)
            {
                case "release": case "gray": case "production": production = true; break;
                case "test": case "develop": case "trial": case "preview": case "development": production = false; break;
                default: throw new InvalidOperationException("Unknown platform environment: " + environment);
            }
            return production ? "https://api-dung-beetle.lxguoyuan.com" : "https://api-test-dung-beetle.lxguoyuan.com";
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern string RotationGetEnvironment(int platform);
#endif
    }

    public static class RotationViews
    {
        public static readonly MiniGameKit.UI.UIViewKey Loading = new MiniGameKit.UI.UIViewKey("rotation.loading");
        public static readonly MiniGameKit.UI.UIViewKey Login = new MiniGameKit.UI.UIViewKey("rotation.login");
        public static readonly MiniGameKit.UI.UIViewKey Main = new MiniGameKit.UI.UIViewKey("rotation.main");
        public static readonly MiniGameKit.UI.UIViewKey Setting = new MiniGameKit.UI.UIViewKey("rotation.setting");
        public static readonly MiniGameKit.UI.UIViewKey Battle = new MiniGameKit.UI.UIViewKey("rotation.battle");
        public static readonly MiniGameKit.UI.UIViewKey Popup = new MiniGameKit.UI.UIViewKey("rotation.popup");
        public static readonly MiniGameKit.UI.UIViewKey Pause = new MiniGameKit.UI.UIViewKey("rotation.pause");
        public static readonly MiniGameKit.UI.UIViewKey BattleBag = new MiniGameKit.UI.UIViewKey("rotation.battleBag");
        public static readonly MiniGameKit.UI.UIViewKey Store = new MiniGameKit.UI.UIViewKey("rotation.store");
        public static readonly MiniGameKit.UI.UIViewKey StorePopup = new MiniGameKit.UI.UIViewKey("rotation.storePopup");
        public static readonly MiniGameKit.UI.UIViewKey Supply = new MiniGameKit.UI.UIViewKey("rotation.supply");
        public static readonly MiniGameKit.UI.UIViewKey Settle = new MiniGameKit.UI.UIViewKey("rotation.settle");
    }
}
