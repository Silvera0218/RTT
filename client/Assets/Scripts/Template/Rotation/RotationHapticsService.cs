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
        private bool disposed, paused, warned;

        public RotationHapticsService(RotationSettingsService settings) : this(settings, null) { }
        internal RotationHapticsService(RotationSettingsService settings, Action requestShort)
        {
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
            this.requestShort = requestShort;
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
#endif
            current = this;
        }

        public static void PlayHpLoss() => current?.Play();
        private void Play()
        {
            if (disposed || paused || !settings.VibrationEnabled || requestShort == null) return;
            try { requestShort(); }
            // Device/API failure must not interrupt the animation queue, audio or settlement.
            catch (Exception error) { ReportFailure(error.Message); }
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
