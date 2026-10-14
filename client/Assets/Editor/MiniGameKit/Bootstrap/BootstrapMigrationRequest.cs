using System;
using UnityEngine;

namespace MiniGameKit.Editor.Bootstrap
{
    /// <summary>Project-owned hooks. Every asset written by PrepareAssets must be listed for backup.</summary>
    public sealed class BootstrapMigrationRequest
    {
        public string ProjectId { get; set; }
        public string ProductRootPath { get; set; } = "Assets/Resources/Prefabs/AppRoot.prefab";
        public string BootstrapScenePath { get; set; } = "Assets/Scenes/Bootstrap.unity";
        public Type EntryType { get; set; }
        /// <summary>Targets of a shared framework sync must reuse the source-generated prefab GUIDs.</summary>
        public bool RequireSharedAssets { get; set; }
        public string[] AdditionalAssetPaths { get; set; } = Array.Empty<string>();
        public Action PrepareAssets { get; set; }
        public Action<GameObject> ConfigureRoot { get; set; }
    }
}
