using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Core;
using MiniGameKit.UI;
using TMPro;
using UnityEngine;
using UnityEngine.U2D;

namespace Rotation
{
    /// <summary>Optional presentation failures are visible errors, reported once per owner and field.</summary>
    public sealed class RotationResourceDiagnostics
    {
        private readonly string owner;
        private readonly HashSet<string> reported = new HashSet<string>(StringComparer.Ordinal);
        public RotationResourceDiagnostics(string owner) { this.owner = owner; }
        public void Error(string field, string detail)
        {
            if (reported.Add(field)) Debug.LogError("[Rotation.Resource] " + owner + "/" + field + ": " + detail);
        }
        public bool Check(UnityEngine.Object value, string field)
        {
            if (value != null) return true;
            Error(field, "Missing serialized resource/binding; this presentation element is skipped.");
            return false;
        }
        public bool PrepareScore(RotationScoreStyle style, TMP_Text text)
        {
            if (!Check(style, "scoreStyle")) return false;
            try { style.Validate(); if (text != null) style.Apply(text); return true; }
            catch (Exception error) { Error("scoreStyle", error.Message + "; score styling/display is skipped."); return false; }
        }
        public async Task<IAssetHandle<SpriteAtlas>> LoadOptionalAtlasAsync(IUISpriteAtlasService service, string name, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var handle = await service.LoadAsync(name, token);
                if (token.IsCancellationRequested) { handle?.Dispose(); token.ThrowIfCancellationRequested(); }
                if (handle?.Asset != null) return handle;
                handle?.Dispose(); Error("UI/Sprites/" + name, "Atlas is empty; failed resource is skipped.");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception error) { Error("UI/Sprites/" + name, error.Message + "; failed resource is skipped."); }
            return null;
        }

        public Task<IAssetHandle<SpriteAtlas>> LoadRequiredAtlasAsync(IUISpriteAtlasService service, string name, CancellationToken token)
            => LoadingOperation.RunAsync("Atlas/" + name, async () =>
            {
                token.ThrowIfCancellationRequested();
                var handle = await service.LoadAsync(name, token);
                try
                {
                    token.ThrowIfCancellationRequested();
                    if (!HasUsableSprites(handle?.Asset))
                        throw new InvalidOperationException("必需图集缺失或为空：" + name);
                    return handle;
                }
                catch { handle?.Dispose(); throw; }
            });

        private static bool HasUsableSprites(SpriteAtlas atlas)
        {
            if (atlas == null) return false;
#if UNITY_EDITOR
            // Match RotationAtlasSprites.Get: editor simulation reads source sprites,
            // which remain usable when the atlas has no packed preview/cache.
            foreach (var source in UnityEditor.U2D.SpriteAtlasExtensions.GetPackables(atlas))
                if (source is Sprite sprite && sprite != null) return true;
            return false;
#else
            return atlas.spriteCount > 0;
#endif
        }
    }
}
