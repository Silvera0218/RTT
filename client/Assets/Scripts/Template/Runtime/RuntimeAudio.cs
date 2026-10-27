using UnityEngine;

namespace MiniGameKit
{
    public static class RuntimeAudio
    {
        private const int SampleRate = 44100;

        private static AudioSource source;
        private static AudioClip collectClip;
        private static AudioClip boostClip;
        private static AudioClip redEyeClip;
        private static AudioClip damageClip;
        private static AudioClip breakClip;
        private static AudioClip warningClip;
        private static AudioClip crystalClip;
        private static AudioClip upgradeClip;
        private static AudioClip absorbClip;
        private static AudioClip shieldClip;
        private static AudioClip gameOverClip;
        private static AudioClip roosterCrowClip;
        private static AudioClip slipperSlapClip;
        private static float nextCollectTime;
        private static float nextWarningTime;

        private static Transform serviceRoot;
        private static float soundEffectsVolume = 1f;

        public static float SoundEffectsVolume => soundEffectsVolume;
        public static float SoundEffectsOutputVolume => source != null ? source.volume : 0f;
        /// <summary>Raised after a clip is submitted for playback; gain excludes the live master volume.</summary>
        public static event System.Action<AudioClip, float, float> OneShotPlayed;

        /// <summary>Applies the sound-effects master gain, including sounds already playing.</summary>
        public static void SetSoundEffectsVolume(float volume)
        {
            if (float.IsNaN(volume) || float.IsInfinity(volume)) throw new System.ArgumentOutOfRangeException(nameof(volume));
            soundEffectsVolume = Mathf.Clamp01(volume);
            if (source == null) return;
            source.volume = .85f * soundEffectsVolume;
            if (soundEffectsVolume == 0) source.Stop();
        }

        /// <summary>Plays a caller-owned clip through the global sound-effects gain.</summary>
        public static void PlayOneShot(AudioClip clip, float volume = 1f, float pitch = 1f)
        {
            if (clip == null || soundEffectsVolume <= 0) return;
            var audioSource = GetSource();
            if (audioSource == null) return;
            audioSource.pitch = pitch;
            audioSource.PlayOneShot(clip, Mathf.Clamp01(volume));
            OneShotPlayed?.Invoke(clip, Mathf.Clamp01(volume), pitch);
        }

        public static void Configure(Transform root)
        {
            if (root == null) throw new System.ArgumentNullException(nameof(root));
            serviceRoot = root;
            SetSoundEffectsVolume(1f);
        }

        public static void Clear()
        {
            if (source != null) Object.Destroy(source.gameObject);
            source = null;
            if (collectClip != null) Object.Destroy(collectClip);
            collectClip = null;
            if (boostClip != null) Object.Destroy(boostClip);
            boostClip = null;
            if (redEyeClip != null) Object.Destroy(redEyeClip);
            redEyeClip = null;
            if (damageClip != null) Object.Destroy(damageClip);
            damageClip = null;
            if (breakClip != null) Object.Destroy(breakClip);
            breakClip = null;
            if (warningClip != null) Object.Destroy(warningClip);
            warningClip = null;
            if (crystalClip != null) Object.Destroy(crystalClip);
            crystalClip = null;
            if (upgradeClip != null) Object.Destroy(upgradeClip);
            upgradeClip = null;
            if (absorbClip != null) Object.Destroy(absorbClip);
            absorbClip = null;
            if (shieldClip != null) Object.Destroy(shieldClip);
            shieldClip = null;
            if (gameOverClip != null) Object.Destroy(gameOverClip);
            gameOverClip = null;
            if (roosterCrowClip != null) Object.Destroy(roosterCrowClip);
            roosterCrowClip = null;
            if (slipperSlapClip != null) Object.Destroy(slipperSlapClip);
            slipperSlapClip = null;
            nextCollectTime = 0f;
            nextWarningTime = 0f;
            serviceRoot = null;
            soundEffectsVolume = 1f;
            OneShotPlayed = null;
        }

        public static void PlayCollect()
        {
            if (Time.unscaledTime < nextCollectTime)
            {
                return;
            }

            nextCollectTime = Time.unscaledTime + 0.07f;
            Play(ref collectClip, () => CreateTone("Collect", 0.08f, 640f, 1180f, 0.55f), 0.28f, Random.Range(0.94f, 1.08f));
        }

        public static void PlayBoost()
        {
            Play(ref boostClip, () => CreateNoiseTone("Boost", 0.18f, 180f, 620f, 0.55f), 0.42f, 1f);
        }

        public static void PlayRedEye()
        {
            Play(ref redEyeClip, () => CreateTone("RedEye", 0.16f, 760f, 240f, 0.70f), 0.46f, 1f);
        }

        public static void PlayDamage()
        {
            Play(ref damageClip, () => CreateNoiseTone("Damage", 0.16f, 160f, 80f, 0.78f), 0.48f, Random.Range(0.94f, 1.04f));
        }

        public static void PlayBreak()
        {
            Play(ref breakClip, () => CreateNoiseTone("Break", 0.22f, 95f, 55f, 0.95f), 0.52f, Random.Range(0.92f, 1.05f));
        }

        public static void PlayWarning()
        {
            if (Time.unscaledTime < nextWarningTime)
            {
                return;
            }

            nextWarningTime = Time.unscaledTime + 0.45f;
            Play(ref warningClip, () => CreateTone("Warning", 0.18f, 420f, 420f, 0.65f), 0.36f, 1f);
        }

        public static void PlayRoosterCrow()
        {
            Play(ref roosterCrowClip, CreateRoosterCrow, 0.44f, Random.Range(0.96f, 1.06f));
        }

        public static void PlaySlipperSlap()
        {
            Play(ref slipperSlapClip, CreateSlipperSlap, 0.58f, Random.Range(0.96f, 1.04f));
        }

        public static void PlayCrystal()
        {
            Play(ref crystalClip, () => CreateTone("Crystal", 0.18f, 980f, 1480f, 0.62f), 0.42f, Random.Range(0.98f, 1.08f));
        }

        public static void PlayUpgrade()
        {
            Play(ref upgradeClip, () => CreateTone("Upgrade", 0.28f, 520f, 1240f, 0.70f), 0.48f, 1f);
        }

        public static void PlayAbsorb()
        {
            Play(ref absorbClip, () => CreateTone("Absorb", 0.20f, 180f, 520f, 0.75f), 0.46f, Random.Range(0.96f, 1.05f));
        }

        public static void PlayShield()
        {
            Play(ref shieldClip, () => CreateTone("Shield", 0.18f, 1180f, 620f, 0.60f), 0.42f, 1f);
        }

        public static void PlayGameOver()
        {
            Play(ref gameOverClip, () => CreateTone("GameOver", 0.42f, 300f, 95f, 0.82f), 0.52f, 1f);
        }

        private static void Play(ref AudioClip clip, System.Func<AudioClip> factory, float volume, float pitch)
        {
            if (soundEffectsVolume <= 0) return;
            AudioSource audioSource = GetSource();
            if (audioSource == null)
            {
                return;
            }

            if (clip == null)
            {
                clip = factory();
            }

            audioSource.pitch = pitch;
            audioSource.PlayOneShot(clip, volume);
        }

        private static AudioSource GetSource()
        {
            if (!UnityEngine.Application.isPlaying)
            {
                return null;
            }

            if (source != null)
            {
                return source;
            }

            if (serviceRoot == null) throw new System.InvalidOperationException("RuntimeAudio needs the application service root.");
            GameObject audioObject = new GameObject("RuntimeAudio");
            audioObject.transform.SetParent(serviceRoot, false);
            source = audioObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.volume = 0.85f * soundEffectsVolume;
            return source;
        }

        private static AudioClip CreateTone(string name, float duration, float startFrequency, float endFrequency, float gain)
        {
            int sampleCount = Mathf.Max(1, Mathf.RoundToInt(duration * SampleRate));
            float[] data = new float[sampleCount];
            float phase = 0f;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)(sampleCount - 1);
                float envelope = Mathf.Sin(Mathf.PI * t);
                float frequency = Mathf.Lerp(startFrequency, endFrequency, t);
                phase += Mathf.PI * 2f * frequency / SampleRate;
                data[i] = Mathf.Sin(phase) * envelope * gain;
            }

            AudioClip clip = AudioClip.Create(name, sampleCount, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateNoiseTone(string name, float duration, float startFrequency, float endFrequency, float gain)
        {
            int sampleCount = Mathf.Max(1, Mathf.RoundToInt(duration * SampleRate));
            float[] data = new float[sampleCount];
            float phase = 0f;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)(sampleCount - 1);
                float envelope = Mathf.Sin(Mathf.PI * t);
                float frequency = Mathf.Lerp(startFrequency, endFrequency, t);
                phase += Mathf.PI * 2f * frequency / SampleRate;
                float tone = Mathf.Sin(phase);
                float noise = Mathf.PerlinNoise(i * 0.047f, 0.31f) * 2f - 1f;
                data[i] = Mathf.Clamp((tone * 0.42f + noise * 0.58f) * envelope * gain, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(name, sampleCount, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateRoosterCrow()
        {
            const float duration = 0.42f;
            int sampleCount = Mathf.Max(1, Mathf.RoundToInt(duration * SampleRate));
            float[] data = new float[sampleCount];
            float phase = 0f;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)(sampleCount - 1);
                float envelope = 0f;
                float frequency = 720f;

                for (int burst = 0; burst < 3; burst++)
                {
                    float start = 0.02f + burst * 0.13f;
                    float local = (t - start) / 0.095f;
                    if (local < 0f || local > 1f)
                    {
                        continue;
                    }

                    float burstEnvelope = Mathf.Sin(Mathf.PI * local);
                    envelope = Mathf.Max(envelope, burstEnvelope * Mathf.Lerp(1f, 0.72f, burst / 2f));
                    frequency = Mathf.Lerp(540f, 860f, local) + burst * 45f;
                }

                phase += Mathf.PI * 2f * frequency / SampleRate;
                float noise = Mathf.PerlinNoise(i * 0.19f, 0.57f) * 2f - 1f;
                float tone = Mathf.Sin(phase) * 0.46f + Mathf.Sin(phase * 1.93f) * 0.22f + noise * 0.34f;
                data[i] = Mathf.Clamp(tone * envelope * 0.95f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("RoosterCluck", sampleCount, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateSlipperSlap()
        {
            const float duration = 0.16f;
            int sampleCount = Mathf.Max(1, Mathf.RoundToInt(duration * SampleRate));
            float[] data = new float[sampleCount];
            float phase = 0f;

            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)(sampleCount - 1);
                float envelope = Mathf.Exp(-t * 19f);
                float snap = t < 0.035f ? 1f : 0.45f;
                float frequency = Mathf.Lerp(180f, 70f, t);
                phase += Mathf.PI * 2f * frequency / SampleRate;
                float noise = Mathf.PerlinNoise(i * 0.31f, 0.73f) * 2f - 1f;
                float tone = Mathf.Sin(phase) * 0.36f + noise * 0.86f;
                data[i] = Mathf.Clamp(tone * envelope * snap, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("SlipperSlap", sampleCount, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
