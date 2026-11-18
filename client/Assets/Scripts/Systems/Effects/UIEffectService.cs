using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using MiniGameKit.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MiniGameKit.Effects
{
    /// <summary>Session-owned, fully prewarmed pools. Playback never loads assets or grows a pool.</summary>
    public sealed class UIEffectService : IUIEffectService
    {
        private sealed class OwnerComparer : IEqualityComparer<object>
        {
            internal static readonly OwnerComparer Instance = new OwnerComparer();
            public new bool Equals(object a, object b) => ReferenceEquals(a, b);
            public int GetHashCode(object owner) => RuntimeHelpers.GetHashCode(owner);
        }
        private sealed class Bucket
        {
            internal readonly UIEffectDefinition Definition;
            internal readonly RectTransform Root;
            internal ObjectPool<PooledUIEffect> Pool;
            internal Bucket(UIEffectDefinition definition, RectTransform root) { Definition = definition; Root = root; }
            internal PooledUIEffect Create()
            {
                var instance = Object.Instantiate(Definition.prefab, Root, false);
                try { instance.Prepare(Definition); return instance; }
                catch { instance.ReleaseResources(); Object.Destroy(instance.gameObject); throw; }
            }
            internal void Destroy(PooledUIEffect instance)
            { if (instance != null) { instance.ReleaseResources(); Object.Destroy(instance.gameObject); } }
        }
        private struct Lease
        {
            internal PooledUIEffect Instance;
            internal RectTransform Root;
            internal Bucket Bucket;
            internal object Owner;
            internal ulong Generation;
            internal bool Paused;
            internal UIEffectTiming Timing;
            internal float Elapsed;
        }
        private readonly Dictionary<int, Bucket> buckets = new Dictionary<int, Bucket>();
        private readonly RectTransform poolRoot;
        private readonly Lease[] leases;
        private readonly HashSet<object> pausedOwners;
        private bool disposed;
        public int ActiveCount { get; private set; }

        public UIEffectService(UIEffectCatalog catalog, RectTransform poolRoot)
        {
            if (catalog == null || poolRoot == null) throw new ArgumentNullException(nameof(catalog));
            catalog.Validate(); this.poolRoot = poolRoot;
            int capacity = 0;
            foreach (var definition in catalog.Effects) capacity = checked(capacity + definition.capacity);
            leases = new Lease[capacity];
            pausedOwners = new HashSet<object>(capacity, OwnerComparer.Instance);
            try
            {
                foreach (var definition in catalog.Effects)
                {
                    var bucket = new Bucket(definition, poolRoot);
                    bucket.Pool = new ObjectPool<PooledUIEffect>(bucket.Create, bucket.Destroy, definition.capacity);
                    buckets.Add(definition.id, bucket);
                    bucket.Pool.Prewarm(definition.capacity);
                }
            }
            catch { Dispose(); throw; }
        }

        public bool TryPlay(int effectId, in UIEffectRequest request, out UIEffectHandle handle)
        {
            handle = default;
            if (disposed || request.Parent == null || request.Owner == null || !Finite(request.Position.x) || !Finite(request.Position.y)
                || !Finite(request.Size.x) || !Finite(request.Size.y) || request.Size.x <= 0 || request.Size.y <= 0
                || !request.Timing.Valid || !buckets.TryGetValue(effectId, out var bucket)) return false;
            int slot = -1;
            for (int i = 0; i < leases.Length; i++) if (leases[i].Bucket == null) { slot = i; break; }
            if (slot < 0 || !bucket.Pool.TryRent(out var instance)) return false;
            try
            {
                var root = (RectTransform)instance.transform;
                root.SetParent(request.Parent, false);
                root.anchorMin = root.anchorMax = root.pivot = new Vector2(.5f, .5f);
                root.anchoredPosition = request.Position; root.sizeDelta = request.Size;
                root.localScale = Vector3.one * bucket.Definition.scale; root.localRotation = Quaternion.identity;
                root.SetAsLastSibling();
                bool paused = pausedOwners.Contains(request.Owner);
                instance.gameObject.SetActive(true); instance.Play(); instance.SetPaused(paused);
                ref var lease = ref leases[slot];
                lease.Generation++; lease.Instance = instance; lease.Root = root; lease.Owner = request.Owner; lease.Bucket = bucket; lease.Paused = paused;
                lease.Timing = request.Timing; lease.Elapsed = 0;
                ActiveCount++; handle = new UIEffectHandle(this, slot, lease.Generation); return true;
            }
            catch { bucket.Pool.TryReturn(instance); throw; }
        }
        private bool Valid(UIEffectHandle handle) => !disposed && ReferenceEquals(handle.Service, this) && handle.Slot >= 0 && handle.Slot < leases.Length
            && leases[handle.Slot].Instance != null && leases[handle.Slot].Generation == handle.Generation;
        internal bool IsActive(UIEffectHandle handle) => Valid(handle);
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        public bool Stop(UIEffectHandle handle) { if (!Valid(handle)) return false; Return(handle.Slot); return true; }
        public bool SetPosition(UIEffectHandle handle, Vector2 position)
        { if (!Valid(handle)) return false; leases[handle.Slot].Root.anchoredPosition = position; return true; }
        public bool SetPaused(UIEffectHandle handle, bool paused)
        {
            if (!Valid(handle)) return false;
            leases[handle.Slot].Paused = paused; leases[handle.Slot].Instance.SetPaused(paused); return true;
        }
        public void SetOwnerPaused(object owner, bool paused)
        {
            if (disposed || owner == null) return;
            if (paused) pausedOwners.Add(owner); else pausedOwners.Remove(owner);
            for (int i = 0; i < leases.Length; i++) if (leases[i].Instance != null && ReferenceEquals(leases[i].Owner, owner))
            { leases[i].Paused = paused; leases[i].Instance.SetPaused(paused); }
        }
        public void ReturnOwner(object owner)
        {
            if (disposed) return;
            pausedOwners.Remove(owner);
            for (int i = 0; i < leases.Length; i++) if (leases[i].Instance != null && ReferenceEquals(leases[i].Owner, owner)) Return(i);
        }
        public void Tick(float delta)
        {
            if (disposed || delta < 0 || float.IsNaN(delta) || float.IsInfinity(delta)) return;
            for (int i = 0; i < leases.Length; i++)
            {
                ref var lease = ref leases[i];
                if (lease.Bucket == null) continue;
                if (lease.Instance == null || lease.Root.parent == null || !lease.Root.parent.gameObject.activeInHierarchy) { Return(i); continue; }
                if (!lease.Paused)
                {
                    float before = lease.Timing.Sample(lease.Elapsed);
                    lease.Elapsed += delta;
                    float step = Math.Max(0, lease.Timing.Sample(lease.Elapsed) - before);
                    if (lease.Instance.Tick(step)) Return(i);
                }
            }
        }
        private void Return(int index)
        {
            ref var lease = ref leases[index];
            var instance = lease.Instance; var bucket = lease.Bucket;
            lease.Instance = null; lease.Root = null; lease.Owner = null; lease.Bucket = null; lease.Paused = false; ActiveCount--;
            if (instance != null)
            {
                bucket.Pool.TryReturn(instance);
                instance.transform.SetParent(poolRoot, false);
            }
        }
        public void Dispose()
        {
            if (disposed) return;
            for (int i = 0; i < leases.Length; i++) if (leases[i].Bucket != null) Return(i);
            disposed = true;
            foreach (var bucket in buckets.Values) bucket.Pool.Dispose();
            buckets.Clear();
            pausedOwners.Clear();
        }
    }
}
