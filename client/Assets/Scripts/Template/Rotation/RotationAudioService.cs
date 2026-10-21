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
                    foreach (RotationSound sound in Enum.GetValues(typeof(RotationSound)))
                    {
                        request.Token.ThrowIfCancellationRequested();
                        IAssetHandle<AudioClip> handle = null;
                        try
                        {
                            handle = await assets.LoadAsync<AudioClip>(Address(sound), request.Token);
                            request.Token.ThrowIfCancellationRequested();
                            if (handle?.Asset == null) throw new InvalidOperationException("Audio clip is empty.");
                            clips.Add(sound, handle); handle = null;
                        }
                        catch (OperationCanceledException) when (request.IsCancellationRequested) { throw; }
                        catch (Exception error) { diagnostics.Error(Address(sound), error.Message + "; sound is skipped."); }
                        finally { handle?.Dispose(); }
                    }
                    initialized = true;
                }
                catch { ReleaseClips(); throw; }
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
