using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.U2D;

namespace Rotation
{
    /// <summary>Page/session-owned sprite clones. The caller retains the atlas lease until disposal.</summary>
    public sealed class RotationAtlasSprites : IDisposable
    {
        private readonly SpriteAtlas atlas;
        private readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private readonly RotationResourceDiagnostics diagnostics;
        public RotationAtlasSprites(SpriteAtlas atlas, string owner)
        { this.atlas = atlas; diagnostics = new RotationResourceDiagnostics(owner); }
        public Sprite Get(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (sprites.TryGetValue(name, out var cached)) return cached;
            Sprite sprite = null;
            if (atlas != null)
            {
#if UNITY_EDITOR
                // EditorSimulateMode has explicit source packables; never pack during a Play transition.
                foreach (var source in UnityEditor.U2D.SpriteAtlasExtensions.GetPackables(atlas))
                    if (source is Sprite image && image.name == name) { sprite = UnityEngine.Object.Instantiate(image); break; }
#else
                sprite = atlas.GetSprite(name);
#endif
            }
            if (sprite == null) diagnostics.Error(name, "Sprite missing from the loaded atlas; its image is skipped.");
            sprites.Add(name, sprite); return sprite;
        }
        public void Dispose()
        { foreach (var sprite in sprites.Values) if (sprite != null) UnityEngine.Object.Destroy(sprite); sprites.Clear(); }
    }
}
