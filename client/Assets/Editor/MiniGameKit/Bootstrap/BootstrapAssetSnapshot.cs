using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace MiniGameKit.Editor.Bootstrap
{
    /// <summary>On-disk recovery survives domain reload. Later user edits prevent manual rollback.</summary>
    [Serializable]
    internal sealed class BootstrapAssetSnapshot
    {
        [Serializable]
        private sealed class Entry
        {
            public string path;
            public bool existed;
            public string afterHash;
        }

        [Serializable]
        private sealed class BuildScene
        {
            public string path;
            public bool enabled;
        }

        [SerializeField] private List<Entry> entries = new List<Entry>();
        [SerializeField] private List<string> createdDirectories = new List<string>();
        [SerializeField] private List<BuildScene> buildScenes = new List<BuildScene>();
        [NonSerialized] private string directory;

        public static BootstrapAssetSnapshot Capture(string directory, IEnumerable<string> paths)
        {
            var snapshot = new BootstrapAssetSnapshot { directory = directory };
            Directory.CreateDirectory(directory);
            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
                snapshot.buildScenes.Add(new BuildScene { path = scene.path, enabled = scene.enabled });
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in paths)
            {
                snapshot.Add(path, seen);
                snapshot.Add(path + ".meta", seen);
                string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
                while (!string.IsNullOrEmpty(parent) && parent != "Assets" && parent != "ProjectSettings")
                {
                    if (!Directory.Exists(parent) && !snapshot.createdDirectories.Contains(parent))
                    {
                        snapshot.createdDirectories.Add(parent);
                        snapshot.Add(parent + ".meta", seen);
                    }
                    parent = Path.GetDirectoryName(parent)?.Replace('\\', '/');
                }
            }
            snapshot.Save();
            return snapshot;
        }

        public static BootstrapAssetSnapshot Load(string directory)
        {
            string file = Path.Combine(directory, "snapshot.json");
            if (!File.Exists(file)) throw new InvalidOperationException("No bootstrap migration backup exists.");
            var snapshot = JsonUtility.FromJson<BootstrapAssetSnapshot>(File.ReadAllText(file));
            snapshot.directory = directory;
            return snapshot;
        }

        public void Complete()
        {
            foreach (Entry entry in entries) entry.afterHash = Hash(entry.path);
            Save();
        }

        public void Restore(bool verifyUnchanged)
        {
            // Validate the complete directory tree before the first write. Removing a newly-created
            // folder's metadata while retaining a later user asset would silently change its GUID.
            RejectUntrackedDescendants();
            foreach (Entry entry in entries)
            {
                Validate(entry.path);
                if (verifyUnchanged && entry.afterHash != Hash(entry.path))
                    throw new InvalidOperationException("Rollback refused: changed since migration: " + entry.path);
            }
            for (int index = 0; index < entries.Count; index++)
            {
                Entry entry = entries[index];
                if (entry.existed)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(entry.path));
                    File.Copy(Path.Combine(directory, index + ".bak"), entry.path, true);
                }
                else if (File.Exists(entry.path)) File.Delete(entry.path);
            }
            createdDirectories.Sort((left, right) => right.Length.CompareTo(left.Length));
            foreach (string path in createdDirectories)
            {
                Validate(path);
                if (Directory.Exists(path) && Directory.GetFileSystemEntries(path).Length == 0)
                    Directory.Delete(path, false);
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var restoredScenes = new EditorBuildSettingsScene[buildScenes.Count];
            for (int index = 0; index < restoredScenes.Length; index++)
                restoredScenes[index] = new EditorBuildSettingsScene(buildScenes[index].path, buildScenes[index].enabled);
            EditorBuildSettings.scenes = restoredScenes;
        }

        private void RejectUntrackedDescendants()
        {
            var trackedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var trackedDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Entry entry in entries) trackedFiles.Add(Path.GetFullPath(entry.path));
            foreach (string path in createdDirectories)
            {
                Validate(path);
                trackedDirectories.Add(Path.GetFullPath(path));
            }
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending = new Stack<string>(trackedDirectories);
            while (pending.Count > 0)
            {
                string directoryPath = pending.Pop();
                if (!visited.Add(directoryPath) || !Directory.Exists(directoryPath)) continue;
                foreach (string descendant in Directory.GetFileSystemEntries(directoryPath))
                {
                    Validate(descendant); // Reject links before deciding whether to descend.
                    string fullPath = Path.GetFullPath(descendant);
                    if (Directory.Exists(fullPath))
                    {
                        if (!trackedDirectories.Contains(fullPath))
                            throw new InvalidOperationException("Rollback refused: untracked directory added after migration: " + descendant);
                        pending.Push(fullPath);
                    }
                    else if (!trackedFiles.Contains(fullPath))
                        throw new InvalidOperationException("Rollback refused: untracked asset added after migration: " + descendant);
                }
            }
        }

        private void Add(string path, ISet<string> seen)
        {
            Validate(path);
            if (!seen.Add(path)) return;
            var entry = new Entry { path = path, existed = File.Exists(path) };
            if (entry.existed) File.Copy(path, Path.Combine(directory, entries.Count + ".bak"), true);
            entries.Add(entry);
        }

        private void Save() => File.WriteAllText(Path.Combine(directory, "snapshot.json"), JsonUtility.ToJson(this, true));

        private static void Validate(string path)
        {
            if (path == "ProjectSettings/EditorBuildSettings.asset" || path == "ProjectSettings/EditorBuildSettings.asset.meta")
                EditorPathPolicy.ResolveWithinRoot(Path.GetFullPath("ProjectSettings"), Path.GetFullPath(path));
            else
                EditorPathPolicy.ResolveWithinRoot(UnityEngine.Application.dataPath, Path.GetFullPath(path));
        }

        private static string Hash(string path)
        {
            if (!File.Exists(path)) return "missing";
            using (var stream = File.OpenRead(path))
            using (var algorithm = SHA256.Create())
                return Convert.ToBase64String(algorithm.ComputeHash(stream));
        }
    }
}
