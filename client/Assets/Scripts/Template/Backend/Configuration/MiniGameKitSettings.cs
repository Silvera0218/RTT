using UnityEngine;

namespace MiniGameKit
{
    /// <summary>
    /// 模板后端配置（首包资源，放在 Resources 下，由项目入口注入）。
    /// 游戏标识、后端域名、登录参数与 HTTP 超时在此维护。
    ///
    /// 说明：
    /// - <see cref="apiBaseUrl"/> 对应后端 <c>minigame-backend-svr</c> 的账号/存档/排行榜 HTTP 服务
    ///   （/v1/login、/v1/data/*、/v1/rank/*），账号与排行共用同一个 api- 域名。
    /// - YooAsset 运行配置位于 <see cref="MiniGameKit.Assets.YooAsset.MiniGameKitSettings"/>。
    /// - 隐藏的旧包名和 CDN 字段仅供迁移菜单读取，不参与资源服务的运行配置。
    /// </summary>
    [CreateAssetMenu(fileName = MiniGameKitSettings.AssetName, menuName = "MiniGameKit/Template Backend Settings")]
    public sealed class MiniGameKitSettings : ScriptableObject
    {
        public const string AssetName = "MiniGameKitSettings";
        /// <summary>Resources 加载路径（首包）。</summary>
        public const string ResourcesPath = AssetName;

        [Header("游戏标识")]
        [Tooltip("后端分配的游戏 id，用于账号/存档/排行榜隔离")]
        public int gameId = 1001;

        [Tooltip("环境名，仅用于日志区分：dev / release 等")]
        public string environmentName = "dev";

        [Header("后端服务（HTTP + JSON）")]
        [Tooltip("账号/存档/排行榜共用的 API 域名，例：https://api-your-game.example.com")]
        public string apiBaseUrl = "https://api-your-game.example.com";

        [Tooltip("（可选）实时房间对战 WebSocket 地址，单机模板可留空")]
        public string roomWebSocketUrl = "";

        [Header("旧版资源迁移字段")]
        [Tooltip("仅供迁移菜单读取；运行时包名在资源服务 Settings 中配置")]
        [HideInInspector, System.Obsolete("Migration only. Runtime assets use MiniGameKit.Assets.YooAsset.MiniGameKitSettings.")]
        public string yooPackageName = "DefaultPackage";

        [Tooltip("仅供迁移菜单读取；运行时 CDN 地址在资源服务 Settings 中配置")]
        [HideInInspector, System.Obsolete("Migration only. Runtime assets use MiniGameKit.Assets.YooAsset.MiniGameKitSettings.")]
        public string cdnBaseUrl = "https://cdn-your-game.example.com/yoo/WebGL/DefaultPackage";

        [Header("后端请求")]
        [Tooltip("后端 HTTP 请求超时时间（秒），不控制 YooAsset 资源请求")]
        public int requestTimeoutSeconds = 60;

        [Header("登录")]
        [Tooltip("编辑器 / 非微信环境使用 debug 平台登录时的 open_id（account_id 形如 g{gameId}:debug:{此值}）")]
        public string debugOpenId = "u_editor_dev";

        private static MiniGameKitSettings cached;

        /// <summary>
        /// 返回项目入口注入的后端设置；未注入时从 Resources/MiniGameKitSettings 加载。
        /// 保留旧模板的内存默认实例回退，便于独立使用后端 Mock；完整示例入口要求明确绑定设置资产。
        /// </summary>
        public static MiniGameKitSettings Instance
        {
            get
            {
                if (cached != null)
                {
                    return cached;
                }

                cached = Resources.Load<MiniGameKitSettings>(ResourcesPath);
                if (cached == null)
                {
                    Debug.LogWarning(
                        "[MiniGameKit] 未找到 Resources/" + ResourcesPath +
                        ".asset，已使用内存默认后端配置。请在 Resources 下创建一份 (菜单 Create/MiniGameKit/Template Backend Settings)。");
                    cached = CreateInstance<MiniGameKitSettings>();
                }

                return cached;
            }
        }

        /// <summary>测试/编辑器下可注入一份配置覆盖单例。</summary>
        public static void OverrideInstance(MiniGameKitSettings settings)
        {
            cached = settings;
        }
    }
}
