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
                    var loadTasks = new Task<IAssetHandle<AudioClip>>[sounds.Length];
                    using (var gate = new SemaphoreSlim(MaxConcurrentLoads))
                    {
                        for (int i = 0; i < sounds.Length; i++)
                        {
                            loadTasks[i] = LoadClipAsync(sounds[i], request.Token, gate);
                        }

                        IAssetHandle<AudioClip>[] loaded;
                        try
                        {
                            loaded = await Task.WhenAll(loadTasks);
                        }
                        catch
                        {
                            for (int i = 0; i < loadTasks.Length; i++)
                            {
                                if (loadTasks[i].Status == TaskStatus.RanToCompletion)
                                {
                                    loadTasks[i].Result?.Dispose();
                                }
                            }
                            throw;
                        }

                        for (int i = 0; i < sounds.Length; i++)
                        {
                            if (loaded[i] != null)
                            {
                                clips.Add(sounds[i], loaded[i]);
                            }
                        }
                    }
                    initialized = true;
                }
                catch { ReleaseClips(); throw; }
            }
        }
        private async Task<IAssetHandle<AudioClip>> LoadClipAsync(
            RotationSound sound,
            CancellationToken token,
            SemaphoreSlim gate)
        {
            bool entered = false;
            try
            {
                await gate.WaitAsync(token);
                entered = true;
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
            finally
            {
                if (entered)
                {
                    gate.Release();
                }
            }
        }

        public static void Play(RotationSound sound)
        {
            var owner = current;
            if (owner == null || owner.disposed || !owner.clips.TryGetValue(sound, out var handle)) return;
            RuntimeAudio.PlayOneShot(handle.Asset);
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
