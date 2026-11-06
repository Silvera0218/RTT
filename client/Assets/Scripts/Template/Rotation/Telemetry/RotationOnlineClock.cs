using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Rotation.Telemetry
{
    // This clock measures host foreground time, independently of gameplay/ad pauses.
    public sealed class RotationOnlineClock
    {
        private readonly Func<double> now;
        private double elapsed;
        private double anchor;
        private bool paused;

        public RotationOnlineClock(Func<double> now = null)
        {
            this.now = now ?? (() => Time.realtimeSinceStartupAsDouble);
            anchor = this.now();
        }

        public double Seconds
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                double hostSeconds = RotationOnlineSeconds();
                if (hostSeconds >= 0) return hostSeconds;
#endif
                return elapsed + (paused ? 0 : Math.Max(0, now() - anchor));
            }
        }

        public void SetPaused(bool value)
        {
            double current = now();
            if (!paused) elapsed += Math.Max(0, current - anchor);
            anchor = current;
            paused = value;
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern double RotationOnlineSeconds();
#endif
    }
}
