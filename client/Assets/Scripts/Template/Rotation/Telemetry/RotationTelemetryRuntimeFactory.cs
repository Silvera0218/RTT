using System;
using UnityEngine;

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
            if (gatewaySettings == null)
            {
                diagnostic("RotationTelemetryGatewaySettings is missing; telemetry output is disabled.");
            }
            else if (gatewaySettings.TryCreateConfiguration(out RotationTelemetryGatewayConfiguration configuration, out string error))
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
                sink = new RotationSdkIdentitySink(sink, sdk.GetUserIdAsync, diagnostic, debugLog);
            return new RotationTelemetryService(sink, new RotationTelemetryContextProvider(settings.CreateStaticContext(),
                sdkUserId: useSdkIdentity ? (Func<string>)(() => sdk.UserId) : null), diagnostic, attribution: sdk, debugLog: debugLog);
        }
    }
}
