using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Core;
using UnityEngine;
using YooAsset;

namespace MiniGameKit
{
    /// <summary>Frame-sequence owner backed by the application's asset service.
    /// Call Configure once from the application module and Clear after destroying effect instances.</summary>
    public static class FrameEffectResourceCache
    {
        private const string BuiltinClickEffectPath = "Eff/Click";
        private static readonly Dictionary<string, Sprite[]> cache = new Dictionary<string, Sprite[]>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Task> loading = new Dictionary<string, Task>(StringComparer.Ordinal);
        private static readonly List<IAssetHandle<UnityEngine.Object>> handles = new List<IAssetHandle<UnityEngine.Object>>();
        private static readonly List<Sprite> ownedSprites = new List<Sprite>();
        private static IAssetService assets;
        private static string packageName;
        private static CancellationTokenSource lifetime;

        public static void Configure(IAssetService assetService, string assetPackageName)
        {
            if (assets != null) throw new InvalidOperationException("Frame effects are already configured.");
            assets = assetService ?? throw new ArgumentNullException(nameof(assetService));
            if (string.IsNullOrWhiteSpace(assetPackageName)) throw new ArgumentException("Package name is required.", nameof(assetPackageName));
            packageName = assetPackageName;
            lifetime = new CancellationTokenSource();
        }

        public static async Task PreloadAsync(params string[] resourcePaths)
        {
            if (resourcePaths == null) return;
            if (assets == null) throw new InvalidOperationException("Configure frame effects from the application module first.");
            const int maxConcurrent = 6;
            for (int i = 0; i < resourcePaths.Length; i += maxConcurrent)
            {
                int count = Math.Min(maxConcurrent, resourcePaths.Length - i);
                var batch = new Task[count];
                for (int j = 0; j < count; j++) batch[j] = PreloadOneAsync(resourcePaths[i + j]);
                await Task.WhenAll(batch);
            }
        }

        private static async Task PreloadOneAsync(string path)
        {
            if (string.IsNullOrEmpty(path) || cache.ContainsKey(path)) return;
            if (!loading.TryGetValue(path, out Task task))
            {
                task = LoadFramesAsync(path, assets, packageName, lifetime.Token);
                loading.Add(path, task);
            }
            try { await task; }
            finally { if (loading.TryGetValue(path, out Task current) && current == task) loading.Remove(path); }
        }

        private static async Task LoadFramesAsync(string path, IAssetService owner, string package, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (string.Equals(path, BuiltinClickEffectPath, StringComparison.Ordinal))
            {
                Sprite[] builtins = LoadBuiltinFrames(path);
                if (builtins.Length == 0) throw new InvalidOperationException("Builtin frame effect is missing: " + path);
                cache.Add(path, builtins);
                return;
            }
            // Metadata enumeration only: the application already initialized this package.
            // All loads and leases still go through IAssetService, never a second package/cache.
            ResourcePackage resourcePackage = YooAssets.GetPackage(package);
            AssetInfo[] infos = resourcePackage.GetAssetInfos(new[] { "battle", "effect", "effects", "eff" });
            string prefix = path.Replace('\\', '/').Trim('/');
            if (prefix.StartsWith("Asset/", StringComparison.Ordinal)) prefix = prefix.Substring(6);
            var frames = new List<Sprite>();
            var requests = new List<IAssetHandle<UnityEngine.Object>>();
            var created = new List<Sprite>();
            try
            {
                foreach (AssetInfo info in infos)
                {
                    if (!info.Address.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    IAssetHandle<UnityEngine.Object> handle = await owner.LoadAsync<UnityEngine.Object>(info.Address, token);
                    requests.Add(handle);
                    token.ThrowIfCancellationRequested();
                    if (handle.Asset is Sprite sprite) frames.Add(sprite);
                    else if (handle.Asset is Texture2D texture)
                    {
                        Sprite generated = CreateFullRectSprite(texture);
                        frames.Add(generated);
                        created.Add(generated);
                    }
                    else throw new InvalidOperationException("Frame asset is not a Sprite or Texture2D: " + info.Address);
                }
                if (frames.Count == 0) throw new InvalidOperationException("Frame effect preload returned no assets: " + path);
                token.ThrowIfCancellationRequested();
                Sprite[] result = frames.ToArray();
                SortByName(result);
                cache.Add(path, result);
                handles.AddRange(requests);
                ownedSprites.AddRange(created);
            }
            catch
            {
                foreach (Sprite sprite in created) UnityEngine.Object.Destroy(sprite);
                foreach (IAssetHandle<UnityEngine.Object> handle in requests) handle.Dispose();
                throw;
            }
        }

        public static Sprite[] GetFrames(string path)
        {
            if (string.IsNullOrEmpty(path)) return Array.Empty<Sprite>();
            if (cache.TryGetValue(path, out Sprite[] frames)) return frames;
            if (path == BuiltinClickEffectPath)
            {
                frames = LoadBuiltinFrames(path);
                if (frames.Length > 0) { cache.Add(path, frames); return frames; }
            }
            throw new InvalidOperationException("Frame effect resource is missing or was not preloaded: " + path);
        }

        public static Sprite[] GetCombinedFrames(params string[] paths)
        {
            if (paths == null) return Array.Empty<Sprite>();
            var result = new List<Sprite>();
            foreach (string path in paths) result.AddRange(GetFrames(path));
            return result.ToArray();
        }

        private static Sprite[] LoadBuiltinFrames(string path)
        {
            Sprite[] sprites = Resources.LoadAll<Sprite>(path);
            if (sprites.Length > 0) { SortByName(sprites); return sprites; }
            Texture2D[] textures = Resources.LoadAll<Texture2D>(path);
            Array.Sort(textures, (left, right) => string.CompareOrdinal(left.name, right.name));
            sprites = new Sprite[textures.Length];
            for (int index = 0; index < textures.Length; index++)
            {
                sprites[index] = CreateFullRectSprite(textures[index]);
                ownedSprites.Add(sprites[index]);
            }
            return sprites;
        }

        public static void Clear()
        {
            lifetime?.Cancel();
            lifetime?.Dispose();
            lifetime = null;
            foreach (Sprite sprite in ownedSprites) if (sprite != null) UnityEngine.Object.Destroy(sprite);
            foreach (IAssetHandle<UnityEngine.Object> handle in handles) handle.Dispose();
            ownedSprites.Clear();
            handles.Clear();
            loading.Clear();
            cache.Clear();
            assets = null;
            packageName = null;
        }

        private static void SortByName(Sprite[] frames)
        {
            Array.Sort(frames, (left, right) => string.CompareOrdinal(left.name, right.name));
        }

        private static Sprite CreateFullRectSprite(Texture2D texture)
        {
            if (texture == null)
            {
                return null;
            }

            float pixelsPerUnit = Mathf.Max(1f, Mathf.Max(texture.width, texture.height));
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), pixelsPerUnit);
            if (sprite != null)
            {
                sprite.name = texture.name;
            }

            return sprite;
        }
    }
}
