using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit;
using MiniGameKit.Core;
using UnityEngine;

namespace Rotation
{
    public enum RotationSound
    {
        Move, Rotate, Down, Drop, Land, Gather, Turn,
        Clear1, Clear2, Clear3, Clear4, Full, Score, Absorb,
        Blast, Heavy, Collect, Item, Color, Fail, Miss, Revive, Phase, Click, Win
    }

    /// <summary>Product-owned asset leases. Playback only uses clips prepared before login.</summary>
    public sealed class RotationAudioService : IDisposable
    {
        private const int MaxConcurrentLoads = 2;
        private static RotationAudioService current;
        private readonly IAssetService assets;
        private readonly Dictionary<RotationSound, IAssetHandle<AudioClip>> clips = new Dictionary<RotationSound, IAssetHandle<AudioClip>>();
        private readonly RotationResourceDiagnostics diagnostics = new RotationResourceDiagnostics("Audio");
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private bool disposed, initialized;
        public static string Address(RotationSound sound) => "Audio/" + sound.ToString().ToLowerInvariant();
        public RotationAudioService(IAssetService assets)
        { this.assets = assets ?? throw new ArgumentNullException(nameof(assets)); current = this; }

        public async Task InitializeAsync(CancellationToken token)
        {
            if (disposed) throw new ObjectDisposedException(nameof(RotationAudioService));
            if (initialized) return;
            using (var request = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token))
            {
                try
                {
                    var sounds = (RotationSound[])Enum.GetValues(typeof(RotationSound));
                    var loaded = new IAssetHandle<AudioClip>[sounds.Length];
                    int nextIndex = 0;

                    // Both loops resume on Unity's main thread. No thread-pool wakeup is
                    // needed to start the next clip when a load slot becomes available.
                    async Task LoadNextClipsAsync()
                    {
                        while (nextIndex < sounds.Length)
                        {
                            request.Token.ThrowIfCancellationRequested();
                            int index = nextIndex++;
                            loaded[index] = await LoadClipAsync(sounds[index], request.Token);
                        }
                    }

                    try
                    {
                        var workers = new Task[MaxConcurrentLoads];
                        for (int i = 0; i < workers.Length; i++)
                        {
                            workers[i] = LoadNextClipsAsync();
                        }
                        // Drain both workers before releasing their results on cancellation.
                        await Task.WhenAll(workers);
                        request.Token.ThrowIfCancellationRequested();
                        if (disposed) throw new ObjectDisposedException(nameof(RotationAudioService));

                        for (int i = 0; i < sounds.Length; i++)
                        {
                            if (loaded[i] != null)
                            {
                                clips.Add(sounds[i], loaded[i]);
                                loaded[i] = null;
                            }
                        }
                    }
                    finally
                    {
                        for (int i = 0; i < loaded.Length; i++) loaded[i]?.Dispose();
                    }
                    initialized = true;
                }
                catch { ReleaseClips(); throw; }
            }
        }
        private async Task<IAssetHandle<AudioClip>> LoadClipAsync(
            RotationSound sound,
            CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            IAssetHandle<AudioClip> handle = null;
            try
            {
                handle = await assets.LoadAsync<AudioClip>(Address(sound), token);
                token.ThrowIfCancellationRequested();
                if (handle?.Asset == null)
                {
                    throw new InvalidOperationException("Audio clip is empty.");
                }

                IAssetHandle<AudioClip> result = handle;
                handle = null;
                return result;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception error)
            {
                diagnostics.Error(Address(sound), error.Message + "; sound is skipped.");
                return null;
            }
            finally
            {
                handle?.Dispose();
            }
        }

        public static void Play(RotationSound sound) => Play(sound, 1f, 1f);

        public static void Play(RotationSound sound, float gainScale, float pitch = 1f)
        {
            var owner = current;
            if (owner == null || owner.disposed || !owner.clips.TryGetValue(sound, out var handle)) return;
            // The clear is the main transient; arrival cues sit behind it in the mix.
            float gain = (sound == RotationSound.Absorb ? .42f : sound == RotationSound.Score ? .55f : 1f) * Mathf.Max(0f, gainScale);
            RuntimeAudio.PlayOneShot(handle.Asset, gain, Mathf.Clamp(pitch, .5f, 2f));
        }
        private void ReleaseClips() { foreach (var clip in clips.Values) clip.Dispose(); clips.Clear(); }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true; lifetime.Cancel();
            if (ReferenceEquals(current, this)) current = null;
            ReleaseClips(); lifetime.Dispose();
        }
    }
}
