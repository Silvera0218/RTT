using System;
using UnityEngine;

namespace Rotation.Telemetry
{
    [CreateAssetMenu(fileName = "RotationTelemetryGatewaySettings", menuName = "Rotation/Telemetry Gateway Settings")]
    public sealed class RotationTelemetryGatewaySettings : ScriptableObject
    {
        public const string ResourcesPath = "Config/RotationTelemetryGatewaySettings";

        [Header("埋点调试")]
        [Tooltip("打印完整事件 JSON（含用户标识和昵称）、排队及网关确认状态；不打印密钥或签名。仅排查时开启，正式发布前关闭。")]
        [SerializeField] private bool debugEventLogging;
        public bool DebugEventLogging => debugEventLogging;

        [Header("草花微信 SDK（与下方网关独立开关）")]
        [Tooltip("填齐参数并确认 offerID 后启用。SDK 故障不会阻止游戏登录。")]
        [SerializeField] private bool sdkEnabled;
        [Tooltip("参数表：渠道包id。对应 SDK appID，不是中间件游戏id。")]
        [SerializeField] private int caohuaAppId;
        [Tooltip("参数表：草花后台微信小游戏id。不是 wx 开头的小程序 AppID。")]
        [SerializeField] private int caohuaWechatId;
        [Tooltip("参数表：草花后台appkey。不是微信 AppSecret，也不是网关 game_key。")]
        [SerializeField] private string caohuaAppKey;
        [Tooltip("微信虚拟支付 offerID；-1 表示未配置。无支付时向草花确认可传 0 后填写 0。本接入不调用支付。")]
        [SerializeField] private int wechatOfferId = -1;
        [Tooltip("SDK 与自定义网关共用的上报角色等级，按接入口径填写。")]
        [SerializeField] private int sdkRoleLevel = 1;
        [Tooltip("SDK 与自定义网关共用的上报 VIP 等级，按接入口径填写。")]
        [SerializeField] private int sdkVipLevel;
        [Header("腾讯广告归因（不是激励视频广告位）")]
        [Tooltip("参数表：腾讯广告id / 广点通后台数据源id。")]
        [SerializeField] private int tencentUserActionSetId;
        [Tooltip("参数表：腾讯广告key / 广点通后台密钥。不是微信 AppSecret。")]
        [SerializeField] private string tencentSecretKey;

        [Header("自定义事件网关（game_key 未配置时保持关闭）")]
        [Tooltip("仅控制自定义埋点网关，不控制上方草花 SDK。")]
        [SerializeField] private bool isEnabled;
        [SerializeField] private string endpoint = "https://data-msdk.caohua.com/event/upload";
        [Tooltip("参数表：中间件游戏id。不是渠道包id。")]
        [SerializeField] private int middlewareAppId;
        [Tooltip("参数表：平台渠道ID。")]
        [SerializeField] private int platformChannelId;
        [Tooltip("参数表：投放渠道id。自然量渠道可按接入口径填 0。")]
        [SerializeField] private int advertisingChannelId;
        [Tooltip("参数表：投放子渠道ID。")]
        [SerializeField] private int advertisingSubChannelId;
        [Tooltip("参数表：渠道应用id，原样保留完整字符串。")]
        [SerializeField] private string channelAppId;
        [Tooltip("单独分配的网关签名 game_key，不是 appkey 或 appsecret。")]
        [SerializeField] private string gameKey;
        [Tooltip("留空自动使用游戏版本号；不是渠道包id。")]
        [SerializeField] private string productionBatch;
        [Tooltip("留空自动使用游戏版本号，与屎壳郎口径一致。")]
        [SerializeField] private string middlewareVersion;
        [Header("区服（SDK 与网关共用）")]
        [SerializeField] private int serverId = 1;
        [SerializeField] private string serverName = "default";

        public bool SdkEnabled => sdkEnabled;
        public int CaohuaAppId => caohuaAppId;
        public int CaohuaWechatId => caohuaWechatId;
        public string CaohuaAppKey => caohuaAppKey;
        public int WechatOfferId => wechatOfferId;
        public int SdkRoleLevel => sdkRoleLevel;
        public int SdkVipLevel => sdkVipLevel;
        public int TencentUserActionSetId => tencentUserActionSetId;
        public string TencentSecretKey => tencentSecretKey;

        public bool TryValidateSdk(out string error)
        {
            error = string.Empty;
            if (!sdkEnabled) return true;
            if (caohuaAppId <= 0 || caohuaWechatId <= 0 || string.IsNullOrWhiteSpace(caohuaAppKey))
                error = "草花 SDK：请填写渠道包id、草花后台微信小游戏id、草花后台appkey。";
            else if (tencentUserActionSetId <= 0 || string.IsNullOrWhiteSpace(tencentSecretKey))
                error = "腾讯广告：请填写数据源id及密钥。";
            else if (wechatOfferId < 0)
                error = "请确认并填写 offerID；没有支付业务且草花确认允许时填写 0。";
            else if (sdkRoleLevel < 0 || sdkVipLevel < 0 || serverId <= 0 || string.IsNullOrWhiteSpace(serverName))
                error = "草花 SDK：角色等级、VIP 等级或区服参数无效。";
            return error.Length == 0;
        }

        public bool IsEnabled => isEnabled;
        public string Endpoint => endpoint;
        public int MiddlewareAppId => middlewareAppId;
        public int PlatformChannelId => platformChannelId;
        public int AdvertisingChannelId => advertisingChannelId;
        public int AdvertisingSubChannelId => advertisingSubChannelId;
        public string ChannelAppId => channelAppId;
        public string GameKey => gameKey;
        public string ProductionBatch => productionBatch;
        public string MiddlewareVersion => middlewareVersion;
        public int ServerId => serverId;
        public string ServerName => serverName;

        public static RotationTelemetryGatewaySettings LoadOptional()
        {
            return Resources.Load<RotationTelemetryGatewaySettings>(ResourcesPath);
        }

        public bool TryCreateConfiguration(out RotationTelemetryGatewayConfiguration configuration, out string error)
        {
            string version = string.IsNullOrWhiteSpace(productionBatch) ? Application.version : productionBatch;
            string middleware = string.IsNullOrWhiteSpace(middlewareVersion) ? Application.version : middlewareVersion;
            configuration = new RotationTelemetryGatewayConfiguration(
                isEnabled, endpoint, middlewareAppId, platformChannelId,
                advertisingChannelId, advertisingSubChannelId, channelAppId,
                gameKey, version, middleware, serverId, serverName, sdkRoleLevel, sdkVipLevel);
            return configuration.TryValidate(out error);
        }
    }

    public sealed class RotationTelemetryGatewayConfiguration
    {
        public RotationTelemetryGatewayConfiguration(bool isEnabled, string endpoint, int middlewareAppId,
            int platformChannelId, int advertisingChannelId, int advertisingSubChannelId,
            string channelAppId, string gameKey, string productionBatch, string middlewareVersion,
            int serverId, string serverName, int roleLevel = 1, int roleVipLevel = 0)
        {
            IsEnabled = isEnabled;
            Endpoint = endpoint == null ? string.Empty : endpoint.Trim();
            MiddlewareAppId = middlewareAppId;
            PlatformChannelId = platformChannelId;
            AdvertisingChannelId = advertisingChannelId;
            AdvertisingSubChannelId = advertisingSubChannelId;
            ChannelAppId = channelAppId == null ? string.Empty : channelAppId.Trim();
            GameKey = gameKey == null ? string.Empty : gameKey.Trim();
            ProductionBatch = productionBatch == null ? string.Empty : productionBatch.Trim();
            MiddlewareVersion = middlewareVersion == null ? string.Empty : middlewareVersion.Trim();
            ServerId = serverId;
            ServerName = serverName == null ? string.Empty : serverName.Trim();
            RoleLevel = roleLevel;
            RoleVipLevel = roleVipLevel;
        }

        public bool IsEnabled { get; }
        public string Endpoint { get; }
        public int MiddlewareAppId { get; }
        public int PlatformChannelId { get; }
        public int AdvertisingChannelId { get; }
        public int AdvertisingSubChannelId { get; }
        public string ChannelAppId { get; }
        public string GameKey { get; }
        public string ProductionBatch { get; }
        public string MiddlewareVersion { get; }
        public int ServerId { get; }
        public string ServerName { get; }
        public int RoleLevel { get; }
        public int RoleVipLevel { get; }

        public bool TryValidate(out string error)
        {
            if (!IsEnabled) { error = string.Empty; return true; }
            if (!Uri.TryCreate(Endpoint, UriKind.Absolute, out Uri uri)
                || uri.Scheme != Uri.UriSchemeHttps
                || !string.Equals(uri.Host, "data-msdk.caohua.com", StringComparison.OrdinalIgnoreCase)
                || !string.Equals(uri.AbsolutePath.TrimEnd('/'), "/event/upload", StringComparison.Ordinal))
            { error = "Rotation telemetry endpoint must be https://data-msdk.caohua.com/event/upload."; return false; }
            if (MiddlewareAppId <= 0 || PlatformChannelId <= 0 || ServerId <= 0 || string.IsNullOrWhiteSpace(ServerName))
            { error = "Rotation telemetry middleware/platform/server fields are invalid."; return false; }
            if (AdvertisingChannelId < 0 || AdvertisingSubChannelId < 0)
            { error = "Rotation telemetry advertising channel ids cannot be negative."; return false; }
            if (RoleLevel < 0 || RoleVipLevel < 0)
            { error = "Rotation telemetry role/VIP levels cannot be negative."; return false; }
            if (string.IsNullOrWhiteSpace(ChannelAppId) || string.IsNullOrWhiteSpace(GameKey)
                || string.IsNullOrWhiteSpace(ProductionBatch) || string.IsNullOrWhiteSpace(MiddlewareVersion))
            { error = "Rotation telemetry channelAppId/gameKey/version fields are required when enabled."; return false; }
            error = string.Empty;
            return true;
        }
    }
}
