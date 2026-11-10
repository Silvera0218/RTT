using System;
using UnityEngine;
using LocalPrefs = MiniGameKit.Core.PersistentPlayerPrefs;

namespace Rotation.Telemetry
{
    public static class RotationTelemetryRuntimeFactory
    {
        public static RotationTelemetryService Create()
        {
            Action<string> diagnostic = message => Debug.LogWarning("[Rotation.Telemetry] " + message);
            RotationTelemetrySettings settings = RotationTelemetrySettings.LoadOptional();
            if (settings == null)
            {
                diagnostic("RotationTelemetrySettings is missing; telemetry output is disabled.");
                return new RotationTelemetryService(new RotationDisabledTelemetrySink(),
                    new RotationTelemetryContextProvider(new RotationTelemetryStaticContext(Application.version, 1,
                        RotationTelemetrySettings.EncodeClientVersion(Application.version),
                        RotationTelemetrySettings.ResolveSystemClient())), diagnostic);
            }
            settings.Validate();
            RotationTelemetryGatewaySettings gatewaySettings = RotationTelemetryGatewaySettings.LoadOptional();
            var debugLog = gatewaySettings != null && gatewaySettings.DebugEventLogging
                ? new RotationTelemetryDebugLog(message => Debug.Log(message)) : null;
            debugLog?.Message("configuration", "gateway=" + gatewaySettings.IsEnabled + " sdk=" + gatewaySettings.SdkEnabled);
            IRotationTelemetrySink sink = new RotationDisabledTelemetrySink();
            RotationTelemetryGatewayConfiguration configuration = null;
            if (gatewaySettings == null)
            {
                diagnostic("RotationTelemetryGatewaySettings is missing; telemetry output is disabled.");
            }
            else if (gatewaySettings.TryCreateConfiguration(out configuration, out string error))
            {
                if (configuration.IsEnabled)
                {
                    try { sink = new RotationTelemetryGatewaySink(configuration, diagnostic, debugLog); }
                    catch (Exception exception)
                    {
                        // Preserve unreadable/temporarily unavailable local data for diagnosis;
                        // telemetry initialization must not prevent the player entering the game.
                        diagnostic("Telemetry outbox could not be opened; stored data retained: " + exception.GetType().Name);
                    }
                }
            }
            else
            {
                diagnostic("Gateway configuration is invalid; telemetry output is disabled: " + error);
            }
            var sdk = new RotationCaohuaSdk(gatewaySettings, diagnostic);
            _ = sdk.StartAsync();
            bool useSdkIdentity = RotationPlatform.Current == RotationPlatformKind.Wechat;
            if (useSdkIdentity && sink is RotationTelemetryGatewaySink)
            {
                string scope = RotationTelemetryPayloadBuilder.CreateLifeId(
                    configuration.Endpoint + "|" + configuration.PlatformChannelId + "|" + configuration.ChannelAppId,
                    configuration.MiddlewareAppId, "identity");
                sink = new RotationSdkIdentitySink(sink, sdk.GetUserIdAsync, diagnostic, debugLog, account =>
                {
                    string key = "Rotation.Telemetry.Identity.v1." + scope + "."
                        + RotationTelemetryPayloadBuilder.CreateLifeId(account, configuration.MiddlewareAppId, "account");
                    return new RotationTelemetryPendingStore(LocalPrefs.GetString(key, string.Empty), json =>
                    { LocalPrefs.SetString(key, json); LocalPrefs.Save(); });
                });
            }
            return new RotationTelemetryService(sink, new RotationTelemetryContextProvider(settings.CreateStaticContext(),
                sdkUserId: useSdkIdentity ? (Func<string>)(() => sdk.UserId) : null), diagnostic, attribution: sdk, debugLog: debugLog);
        }
    }
}
