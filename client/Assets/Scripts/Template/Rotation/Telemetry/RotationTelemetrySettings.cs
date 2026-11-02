using System;
using UnityEngine;

namespace Rotation.Telemetry
{
    [CreateAssetMenu(fileName = "RotationTelemetrySettings", menuName = "Rotation/Telemetry Settings")]
    public sealed class RotationTelemetrySettings : ScriptableObject
    {
        public const string ResourcesPath = "Config/RotationTelemetrySettings";

        [SerializeField] private int channelCpId = 1;
        [SerializeField] private int clientVersion = 1;
        [SerializeField] private int systemClient = 3;

        public int ClientVersion => clientVersion;

        public RotationTelemetryStaticContext CreateStaticContext()
        {
            return new RotationTelemetryStaticContext(Application.version, channelCpId, clientVersion, systemClient);
        }

        public static RotationTelemetrySettings LoadOptional()
        {
            return Resources.Load<RotationTelemetrySettings>(ResourcesPath);
        }

        public void Validate()
        {
            if (channelCpId <= 0 || clientVersion <= 0 || systemClient <= 0)
                throw new InvalidOperationException("Rotation telemetry common fields must be positive.");
            if (string.IsNullOrWhiteSpace(Application.version))
                throw new InvalidOperationException("Application.version is required for telemetry.");
        }
    }
}
