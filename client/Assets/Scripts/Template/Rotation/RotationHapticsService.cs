using System;
using UnityEngine;

namespace Rotation
{
    /// <summary>Event-only device feedback. Never participates in gameplay completion or Busy.</summary>
    public sealed class RotationHapticsService : IDisposable
    {
        private static RotationHapticsService current;
        private readonly RotationSettingsService settings;
        private readonly Action requestStrong;
        private readonly Action requestMedium;
        private double lastHpLoss = double.NegativeInfinity, lastAxisStart = double.NegativeInfinity;
        private bool disposed, paused, warned;

        public RotationHapticsService(RotationSettingsService settings) : this(settings, null) { }
        internal RotationHapticsService(RotationSettingsService settings, Action requestStrong, Action requestMedium = null)
        {
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
            this.requestStrong = requestStrong;
            this.requestMedium = requestMedium;
#if UNITY_WEBGL && ROTATION_WECHAT && !UNITY_EDITOR
            if (this.requestStrong == null)
            {
                // Raise intensity one tier while keeping a single short pulse and the existing cadence.
                // Allocate the options and callback once, never on each feedback event.
                var options = new WeChatWASM.VibrateShortOption
                {
                    type = "heavy",
                    fail = result => ReportFailure(result.errMsg)
                };
                this.requestStrong = () => WeChatWASM.WX.VibrateShort(options);
            }
            if (this.requestMedium == null)
            {
                var options = new WeChatWASM.VibrateShortOption
                {
                    type = "medium",
                    fail = result => ReportFailure(result.errMsg)
                };
                this.requestMedium = () => WeChatWASM.WX.VibrateShort(options);
            }
#endif
            current = this;
        }

        public static void PlayHpLoss()
        {
            if (current == null) return;
            current.lastHpLoss = Time.realtimeSinceStartupAsDouble;
            current.Play(current.requestStrong);
        }
        public static void PlayAxisStarted(bool successful = false)
        {
            if (current == null) return;
            double now = Time.realtimeSinceStartupAsDouble;
            // Health loss takes priority; suppress duplicates without scheduling a delayed pulse.
            if (now - current.lastHpLoss < .2 || now - current.lastAxisStart < .1) return;
            if (current.Play(successful ? current.requestStrong : current.requestMedium)) current.lastAxisStart = now;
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
