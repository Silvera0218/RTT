using System;
using MiniGameKit.Core;
using global::Spine.Unity;
using UnityEngine;

namespace MiniGameKit.Animation.Spine
{
    /// <summary>Runtime-only lease owner created by SpineAnimationService; do not attach manually.</summary>
    [AddComponentMenu("")]
    public sealed class SpineAnimationInstance : MonoBehaviour, ISpineAnimationInstance
    {
        private IAssetHandle<SkeletonDataAsset> handle;
        private SkeletonAnimation skeletonAnimation;
        private MeshRenderer meshRenderer;
        private MeshFilter meshFilter;
        private SpineAnimationPlayback playback;
        private bool disposed;

        /// <inheritdoc />
        public Transform Root => this == null ? null : transform;
        /// <inheritdoc />
        public Bounds InitialBounds { get; private set; }

        // An Awake callback is intentional: this owner is added before the root is made inactive,
        // ensuring OnDestroy will release the handle even for a never-displayed loaded instance.
        private void Awake() { }

        internal void TakeOwnership(IAssetHandle<SkeletonDataAsset> assetHandle)
        {
            handle = assetHandle ?? throw new ArgumentNullException(nameof(assetHandle));
        }

        internal void PrepareRenderer()
        {
            // This runs while the root is active but has no skeleton data or mesh. Awake guarantees
            // the SDK's OnDestroy will dispose its private double-buffered meshes on every failure path.
            skeletonAnimation = gameObject.AddComponent<SkeletonAnimation>();
            skeletonAnimation.clearStateOnDisable = false;
            skeletonAnimation.enabled = false;
        }

        internal void Initialize(string address)
        {
            global::Spine.SkeletonData data = handle.Asset.GetSkeletonData(false);
            if (data == null || data.Animations.Count == 0)
                throw new InvalidOperationException("Spine asset contains no usable animation data: " + address);

            skeletonAnimation.skeletonDataAsset = handle.Asset;
            skeletonAnimation.Initialize(false);
            if (!skeletonAnimation.valid || skeletonAnimation.state == null || skeletonAnimation.skeleton == null)
                throw new InvalidOperationException("Spine runtime failed to initialize: " + address);

            // Only initialization advances by zero and builds a mesh explicitly. Normal frame updates
            // remain owned by SkeletonAnimation, including when invisible.
            skeletonAnimation.Update(0f);
            skeletonAnimation.LateUpdate();
            meshRenderer = GetComponent<MeshRenderer>();
            meshFilter = GetComponent<MeshFilter>();
            Mesh mesh = meshFilter == null ? null : meshFilter.sharedMesh;
            if (mesh == null || mesh.vertexCount == 0 || !HasUsableBounds(mesh.bounds))
                throw new InvalidOperationException("Spine initial pose produced empty or invalid mesh bounds: " + address);

            InitialBounds = mesh.bounds;
            playback = new SpineAnimationPlayback(skeletonAnimation.state, data);
            SynchronizeEnabled();
        }

        /// <inheritdoc />
        public void Play(string animationName, bool loop)
        {
            EnsureUsable();
            playback.Play(animationName, loop);
            SynchronizeEnabled();
        }

        /// <inheritdoc />
        public void Stop()
        {
            EnsureUsable();
            playback.Stop();
            SynchronizeEnabled();
        }

        /// <inheritdoc />
        public void SetPaused(bool paused)
        {
            EnsureUsable();
            playback.SetPaused(paused);
            SynchronizeEnabled();
        }

        /// <inheritdoc />
        public float Speed
        {
            get
            {
                EnsureUsable();
                return skeletonAnimation.timeScale;
            }
            set
            {
                EnsureUsable();
                if (!IsFinite(value) || value < 0f)
                    throw new ArgumentOutOfRangeException(nameof(value), "Spine speed must be finite and nonnegative.");
                if (skeletonAnimation.timeScale != value)
                    skeletonAnimation.timeScale = value;
            }
        }

        /// <inheritdoc />
        public void SetSorting(int sortingLayerId, int sortingOrder)
        {
            EnsureUsable();
            if (meshRenderer.sortingLayerID != sortingLayerId)
                meshRenderer.sortingLayerID = sortingLayerId;
            if (meshRenderer.sortingOrder != sortingOrder)
                meshRenderer.sortingOrder = sortingOrder;
        }

        /// <summary>Stops rendering immediately; the asset lease is released when the runtime object is destroyed.</summary>
        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            if (this == null)
            {
                ReleaseHandle();
                return;
            }

            try
            {
                gameObject.SetActive(false);
                if (skeletonAnimation != null)
                {
                    skeletonAnimation.clearStateOnDisable = false;
                    skeletonAnimation.enabled = false;
                    skeletonAnimation.state?.ClearTracks();
                }
                if (meshFilter != null)
                    meshFilter.sharedMesh = null;
                if (meshRenderer != null)
                    meshRenderer.sharedMaterials = Array.Empty<Material>();
            }
            finally
            {
                // Unity's Destroy is deferred during play. The handle remains alive until OnDestroy,
                // so Spine's mesh teardown cannot encounter already-unloaded assets.
                SpineAnimationService.DestroyRoot(gameObject);
            }
        }

        private void OnDestroy()
        {
            disposed = true;
            playback = null;
            skeletonAnimation = null;
            meshRenderer = null;
            meshFilter = null;
            ReleaseHandle();
        }

        private void ReleaseHandle()
        {
            IAssetHandle<SkeletonDataAsset> owned = handle;
            handle = null;
            owned?.Dispose();
        }

        private void SynchronizeEnabled()
        {
            bool shouldUpdate = playback.IsUpdating;
            if (skeletonAnimation.enabled != shouldUpdate)
                skeletonAnimation.enabled = shouldUpdate;
        }

        private void EnsureUsable()
        {
            if (disposed || this == null || skeletonAnimation == null || playback == null)
                throw new ObjectDisposedException(nameof(SpineAnimationInstance));
        }

        private static bool HasUsableBounds(Bounds bounds)
        {
            Vector3 center = bounds.center;
            Vector3 size = bounds.size;
            return IsFinite(center.x) && IsFinite(center.y) && IsFinite(center.z)
                && IsFinite(size.x) && IsFinite(size.y) && IsFinite(size.z)
                && size.x > 0f && size.y > 0f;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
