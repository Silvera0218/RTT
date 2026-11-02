using System;
using UnityEngine;

namespace Rotation.Telemetry
{
    [CreateAssetMenu(fileName = "RotationTelemetryGatewaySettings", menuName = "Rotation/Telemetry Gateway Settings")]
    public sealed class RotationTelemetryGatewaySettings : ScriptableObject
    {
        public const string ResourcesPath = "Config/RotationTelemetryGatewaySettings";

        [SerializeField] private bool isEnabled;
        [SerializeField] private string endpoint = "https://data-msdk.caohua.com/event/upload";
        [SerializeField] private int middlewareAppId;
        [SerializeField] private int platformChannelId;
        [SerializeField] private int advertisingChannelId;
        [SerializeField] private int advertisingSubChannelId;
        [SerializeField] private string channelAppId;
        [SerializeField] private string gameKey;
        [SerializeField] private string productionBatch;
        [SerializeField] private string middlewareVersion;
        [SerializeField] private int serverId = 1;
        [SerializeField] private string serverName = "default";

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
                gameKey, version, middleware, serverId, serverName);
            return configuration.TryValidate(out error);
        }
    }

    public sealed class RotationTelemetryGatewayConfiguration
    {
        public RotationTelemetryGatewayConfiguration(bool isEnabled, string endpoint, int middlewareAppId,
            int platformChannelId, int advertisingChannelId, int advertisingSubChannelId,
            string channelAppId, string gameKey, string productionBatch, string middlewareVersion,
            int serverId, string serverName)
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
            if (string.IsNullOrWhiteSpace(ChannelAppId) || string.IsNullOrWhiteSpace(GameKey)
                || string.IsNullOrWhiteSpace(ProductionBatch) || string.IsNullOrWhiteSpace(MiddlewareVersion))
            { error = "Rotation telemetry channelAppId/gameKey/version fields are required when enabled."; return false; }
            error = string.Empty;
            return true;
        }
    }
}
