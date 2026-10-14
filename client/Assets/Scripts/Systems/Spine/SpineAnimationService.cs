using System;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Core;
using global::Spine.Unity;
using UnityEngine;

namespace MiniGameKit.Animation.Spine
{
    /// <summary>Loads through the shared asset service; no address fallback, material cloning, or second update loop.</summary>
    public sealed class SpineAnimationService : ISpineAnimationService
    {
        private readonly IAssetService assets;

        /// <summary>Uses the caller's shared, initialized asset service without taking ownership of the service itself.</summary>
        public SpineAnimationService(IAssetService assets)
        {
            this.assets = assets ?? throw new ArgumentNullException(nameof(assets));
        }

        /// <inheritdoc />
        public async Task<ISpineAnimationInstance> LoadAsync(
            string address, Transform parent, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(address))
                throw new ArgumentException("A SkeletonDataAsset address is required.", nameof(address));
            if (parent == null)
                throw new ArgumentNullException(nameof(parent));
            cancellationToken.ThrowIfCancellationRequested();

            IAssetHandle<SkeletonDataAsset> handle = null;
            GameObject root = null;
            SpineAnimationInstance instance = null;
            try
            {
                handle = await assets.LoadAsync<SkeletonDataAsset>(address, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (parent == null)
                    throw new InvalidOperationException("Spine display parent was destroyed while loading: " + address);
                if (handle == null || handle.Asset == null)
                    throw new InvalidOperationException("SkeletonDataAsset load returned no asset: " + address);

                // Awake both lifecycle owners before assigning any skeleton data or creating a mesh.
                // Their OnDestroy callbacks must run even if this display is never activated later.
                root = new GameObject("Spine Animation");
                instance = root.AddComponent<SpineAnimationInstance>();
                instance.TakeOwnership(handle);
                handle = null;
                instance.PrepareRenderer();
                root.SetActive(false);
                root.transform.SetParent(parent, false);
                instance.Initialize(address);
                cancellationToken.ThrowIfCancellationRequested();
                if (parent == null)
                    throw new InvalidOperationException("Spine display parent was destroyed during initialization: " + address);
                return instance;
            }
            catch
            {
                if (instance != null)
                    instance.Dispose();
                else if (root != null)
                    DestroyRoot(root);
                throw;
            }
            finally
            {
                handle?.Dispose();
            }
        }

        internal static void DestroyRoot(GameObject root)
        {
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(root);
            else
                UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
