using System;
using MiniGameKit;
using MiniGameKit.Core;
using UnityEngine;

namespace Rotation
{
    public enum BattleLayout { A, B }

    [Serializable]
    public sealed class RotationLocalSettings
    {
        public const float DefaultSoundVolume = .5f;
        public int version = 1;
        public bool soundEnabled = true;
        // Missing in legacy JSON => false: vibration is enabled without resetting other settings.
        public bool vibrationDisabled;
        // Retained while muted; dragging to zero resets the next enable to the default.
        public float soundVolume = DefaultSoundVolume;
        public BattleLayout layout = BattleLayout.A;
        public float EffectiveSoundVolume => soundEnabled ? soundVolume : 0f;
        public RotationLocalSettings Copy() => (RotationLocalSettings)MemberwiseClone();
        public bool IsValid => version == 1 && !float.IsNaN(soundVolume) && !float.IsInfinity(soundVolume)
            && soundVolume > 0 && soundVolume <= 1 && (layout == BattleLayout.A || layout == BattleLayout.B);
        public void SetSliderVolume(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
            value = Mathf.Clamp01(value);
            soundEnabled = value > 0;
            soundVolume = soundEnabled ? value : DefaultSoundVolume;
        }
    }

    /// <summary>Device settings only. Callers edit copies; only Commit writes and applies them.</summary>
    public sealed class RotationSettingsService
    {
        public const string StorageKey = "Rotation.1003.DeviceSettings";
        private readonly IStringStore store;
        private RotationLocalSettings current = new RotationLocalSettings();
        public RotationLocalSettings Current => current.Copy();
        public bool VibrationEnabled => !current.vibrationDisabled;

        public RotationSettingsService(IStringStore store)
        {
            this.store = store ?? throw new ArgumentNullException(nameof(store));
            try
            {
                if (!store.HasKey(StorageKey)) return;
                var saved = JsonUtility.FromJson<RotationLocalSettings>(store.GetString(StorageKey));
                if (saved == null || !saved.IsValid) throw new FormatException("Invalid local settings.");
                current = saved;
            }
            catch (Exception error) { Debug.LogWarning("[Rotation.Settings] Using defaults: " + error.Message); }
        }

        public void ApplyAudio() => RuntimeAudio.SetSoundEffectsVolume(current.EffectiveSoundVolume);
        public void Commit(RotationLocalSettings draft)
        {
            if (draft == null || !draft.IsValid) throw new ArgumentException("Invalid settings draft.", nameof(draft));
            var saved = draft.Copy();
            store.SetString(StorageKey, JsonUtility.ToJson(saved));
            store.Save();
            current = saved;
            ApplyAudio();
        }
    }
}
