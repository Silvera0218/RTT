using System;
using UnityEngine;

namespace Rotation
{
    /// <summary>Event-only device feedback. Never participates in gameplay completion or Busy.</summary>
    public sealed class RotationHapticsService : IDisposable
    {
        private static RotationHapticsService current;
        private readonly RotationSettingsService settings;
        private readonly Action requestShort;
        private readonly Action requestLight;
        private double lastHpLoss = double.NegativeInfinity, lastAxisStart = double.NegativeInfinity;
        private bool disposed, paused, warned;

        public RotationHapticsService(RotationSettingsService settings) : this(settings, null) { }
        internal RotationHapticsService(RotationSettingsService settings, Action requestShort, Action requestLight = null)
        {
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
            this.requestShort = requestShort;
            this.requestLight = requestLight;
#if UNITY_WEBGL && ROTATION_WECHAT && !UNITY_EDITOR
            if (this.requestShort == null)
            {
                // Allocate the options and callback once, never on each health-loss event.
                var options = new WeChatWASM.VibrateShortOption
                {
                    type = "medium",
                    fail = result => ReportFailure(result.errMsg)
                };
                this.requestShort = () => WeChatWASM.WX.VibrateShort(options);
            }
            if (this.requestLight == null)
            {
                var options = new WeChatWASM.VibrateShortOption
                {
                    type = "light",
                    fail = result => ReportFailure(result.errMsg)
                };
                this.requestLight = () => WeChatWASM.WX.VibrateShort(options);
            }
#endif
            current = this;
        }

        public static void PlayHpLoss()
        {
            if (current == null) return;
            current.lastHpLoss = Time.realtimeSinceStartupAsDouble;
            current.Play(current.requestShort);
        }
        public static void PlayAxisStarted(bool successful = false)
        {
            if (current == null) return;
            double now = Time.realtimeSinceStartupAsDouble;
            // Health loss takes priority; suppress duplicates without scheduling a delayed pulse.
            if (now - current.lastHpLoss < .2 || now - current.lastAxisStart < .1) return;
            if (current.Play(successful ? current.requestShort : current.requestLight)) current.lastAxisStart = now;
        }
        private bool Play(Action request)
        {
            if (disposed || paused || !settings.VibrationEnabled || request == null) return false;
            try { request(); return true; }
            // Device/API failure must not interrupt the animation queue, audio or settlement.
            catch (Exception error) { ReportFailure(error.Message); return false; }
        }
        private void ReportFailure(string message)
        {
            if (disposed || warned) return;
            warned = true;
            Debug.LogWarning("[Rotation.Haptics] Short vibration unavailable; gameplay continues. " + message);
        }
        public void SetPaused(bool value) => paused = value;
        public void Dispose()
        {
            disposed = true;
            if (ReferenceEquals(current, this)) current = null;
        }
    }
}
