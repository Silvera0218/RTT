using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiniGameKit.Data;
using UnityEngine;

namespace Rotation.Levels
{
    /// <summary>Owns a validated snapshot. Queries return copies so editors/consumers cannot mutate a running configuration.</summary>
    public sealed class RotationLevelConfigContainer : ConfigContainer
    {
        private readonly IConfigAssetProvider provider;
        private RotationLevelDocument document;
        private readonly Dictionary<string, int> indices = new Dictionary<string, int>(StringComparer.Ordinal);
        public RotationLevelConfigContainer(IConfigAssetProvider provider) : base(provider) { this.provider = provider; }
        public int Count => document?.levels.Length ?? 0;
        public override string GetConfigName() => "RotationLevelCfgs";
        public override Type GetRowType() => typeof(RotationLevelConfig);

        public override async Task LoadAsync(CancellationToken ct = default)
        {
            ThrowIfDisposed();
            if (IsLoaded) return;
            string key = BuildAssetKey();
            TextAsset text = null;
            bool acquired = false;
            try
            {
                text = await provider.LoadTextAssetAsync(key, ct);
                acquired = true;
                ct.ThrowIfCancellationRequested();
                ThrowIfDisposed();
                var loaded = RotationLevelJson.Parse(text == null ? null : text.text);
                RotationLevelValidator.Validate(loaded).ThrowIfInvalid();
                indices.Clear();
                for (int i = 0; i < loaded.levels.Length; i++) indices.Add(loaded.levels[i].id, i);
                document = loaded;
                IsLoaded = true;
            }
            finally { if (acquired) provider.Release(key); }
        }

        public RotationLevelDocument CreateSnapshot() { RequireLoaded(); return document.Clone(); }
        public RotationLevelConfig GetByIndex(int index) { RequireLoaded(); return document.levels[index].Clone(); }
        public RotationLevelConfig GetById(string id)
        {
            RequireLoaded();
            if (!indices.TryGetValue(id, out int index)) throw new KeyNotFoundException("Rotation关卡不存在：" + id);
            return document.levels[index].Clone();
        }
        public RotationPhaseConfig GetPhase(string levelId, int index) => GetById(levelId).phases[index];
        protected override void ClearData() { document = null; indices.Clear(); }
        private void RequireLoaded() { ThrowIfDisposed(); if (!IsLoaded) throw new InvalidOperationException("Rotation关卡尚未加载"); }
    }
}
