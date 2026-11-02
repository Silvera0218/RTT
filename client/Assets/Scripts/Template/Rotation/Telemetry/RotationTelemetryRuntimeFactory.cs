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
                    new RotationTelemetryContextProvider(new RotationTelemetryStaticContext(Application.version, 1, 1, 3)), diagnostic);
            }
            settings.Validate();
            RotationTelemetryGatewaySettings gatewaySettings = RotationTelemetryGatewaySettings.LoadOptional();
            IRotationTelemetrySink sink = new RotationDisabledTelemetrySink();
            if (gatewaySettings == null)
            {
                diagnostic("RotationTelemetryGatewaySettings is missing; telemetry output is disabled.");
            }
            else if (gatewaySettings.TryCreateConfiguration(out RotationTelemetryGatewayConfiguration configuration, out string error))
            {
                if (configuration.IsEnabled) sink = new RotationTelemetryGatewaySink(configuration, diagnostic);
            }
            else
            {
                diagnostic("Gateway configuration is invalid; telemetry output is disabled: " + error);
            }
            return new RotationTelemetryService(sink, new RotationTelemetryContextProvider(settings.CreateStaticContext()), diagnostic);
        }
    }
}
