using System;
using System.Globalization;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Rotation.Telemetry
{
    [CreateAssetMenu(fileName = "RotationTelemetrySettings", menuName = "Rotation/Telemetry Settings")]
    public sealed class RotationTelemetrySettings : ScriptableObject
    {
        public const string ResourcesPath = "Config/RotationTelemetrySettings";

        [SerializeField] private int channelCpId = 1;
        public int ClientVersion => EncodeClientVersion(Application.version);

        public RotationTelemetryStaticContext CreateStaticContext()
        {
            return new RotationTelemetryStaticContext(Application.version, channelCpId, ClientVersion, ResolveSystemClient());
        }

        // One source of truth: Player Settings / Version. Two components imply patch=0.
        public static int EncodeClientVersion(string version)
        {
            const string error = "Game version must be major.minor or major.minor.patch (digits only), "
                + "with minor/patch between 0 and 99 and a positive Int32 encoded value. "
                + "Set Player Settings > Version; for example 1.0.2 becomes 10002.";
            if (string.IsNullOrEmpty(version)) throw new ArgumentException(error, nameof(version));
            string[] parts = version.Split('.');
            if (parts.Length < 2 || parts.Length > 3) throw new ArgumentException(error, nameof(version));
            int[] values = new int[3];
            for (int i = 0; i < parts.Length; i++)
            {
                foreach (char c in parts[i])
                    if (c < '0' || c > '9') throw new ArgumentException(error, nameof(version));
                if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out values[i])
                    || (i > 0 && values[i] > 99)) throw new ArgumentException(error, nameof(version));
            }
            long encoded = (long)values[0] * 10000 + values[1] * 100L + values[2];
            if (encoded <= 0 || encoded > int.MaxValue) throw new ArgumentException(error, nameof(version));
            return (int)encoded;
        }

        // 埋点表：iOS=1，Android=2，PC=3，MAC=4，Other=5。
        // 小游戏是 WebGL 构建，必须读取宿主设备，不能将 WebGL 当作 PC。
        public static int ResolveSystemClient()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                int value = RotationGetTelemetrySystemClient((int)RotationPlatform.Current);
                return value >= 1 && value <= 5 ? value : 5;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Rotation.Telemetry] Device system lookup failed: " + exception.GetType().Name);
                return 5;
            }
#else
            switch (Application.platform)
            {
                case RuntimePlatform.IPhonePlayer: return 1;
                case RuntimePlatform.Android: return 2;
                case RuntimePlatform.WindowsEditor:
                case RuntimePlatform.WindowsPlayer: return 3;
                case RuntimePlatform.OSXEditor:
                case RuntimePlatform.OSXPlayer: return 4;
                default: return 5;
            }
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int RotationGetTelemetrySystemClient(int platform);
#endif

        public static RotationTelemetrySettings LoadOptional()
        {
            return Resources.Load<RotationTelemetrySettings>(ResourcesPath);
        }

        public void Validate()
        {
            if (channelCpId <= 0)
                throw new InvalidOperationException("Rotation telemetry common fields must be positive.");
            EncodeClientVersion(Application.version);
        }
    }
}
