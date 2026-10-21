using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace MiniGameKit.Editor.YooAsset.Publish
{
    /// <summary>Manifest-level incremental changes and build budgets, independent of gameplay resources.</summary>
    public static class YooAssetBuildAnalysis
    {
        public static string Write(string manifestPath, string baselinePath, string[] expectedScopes,
            long maximumBundleBytes, long maximumConfigBytes)
        {
            Manifest current = Read(manifestPath);
            Manifest baseline = string.IsNullOrEmpty(baselinePath) ? null : Read(baselinePath);
            var old = (baseline?.BundleList ?? Array.Empty<Bundle>()).ToDictionary(item => item.BundleName, StringComparer.Ordinal);
            var changed = new List<Change>();
            var unexpected = new List<string>();
            foreach (Bundle bundle in current.BundleList)
            {
                long limit = bundle.BundleName.IndexOf("_config_", StringComparison.OrdinalIgnoreCase) >= 0
                    ? maximumConfigBytes : maximumBundleBytes;
                if (bundle.FileSize > limit)
                    throw new InvalidOperationException("Bundle exceeds budget: " + bundle.BundleName + "; bytes=" + bundle.FileSize + "; limit=" + limit);
                if (old.TryGetValue(bundle.BundleName, out Bundle previous) && previous.FileHash == bundle.FileHash) continue;
                changed.Add(new Change { BundleName = bundle.BundleName, OldHash = previous?.FileHash ?? string.Empty,
                    NewHash = bundle.FileHash, Bytes = bundle.FileSize });
                if (baseline != null && expectedScopes != null && expectedScopes.Length > 0
                    && !expectedScopes.Any(scope => bundle.BundleName.IndexOf(scope, StringComparison.OrdinalIgnoreCase) >= 0))
                    unexpected.Add(bundle.BundleName);
            }
            var names = new HashSet<string>(current.BundleList.Select(item => item.BundleName), StringComparer.Ordinal);
            var report = new DiffReport
            {
                Version = current.PackageVersion, Baseline = baseline?.PackageVersion ?? string.Empty,
                Changed = changed.ToArray(), Removed = old.Keys.Where(name => !names.Contains(name)).ToArray(),
                ChangedBytes = changed.Sum(item => item.Bytes), Unexpected = unexpected.ToArray()
            };
            string output = Path.ChangeExtension(manifestPath, ".diff.json");
            File.WriteAllText(output, JsonUtility.ToJson(report, true));
            if (unexpected.Count > 0)
                throw new InvalidOperationException("Incremental changes exceed expected scopes: " + string.Join(", ", unexpected));
            return output;
        }

        private static Manifest Read(string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Build baseline/manifest is missing.", path);
            var value = JsonUtility.FromJson<Manifest>(File.ReadAllText(path));
            if (value?.BundleList == null || value.BundleList.Length == 0 || string.IsNullOrWhiteSpace(value.PackageVersion)
                || value.BundleList.Any(item => item == null || string.IsNullOrEmpty(item.BundleName)
                    || string.IsNullOrEmpty(item.FileHash) || item.FileSize <= 0)
                || value.BundleList.Select(item => item.BundleName).Distinct(StringComparer.Ordinal).Count() != value.BundleList.Length)
                throw new InvalidOperationException("Invalid bundle manifest: " + path);
            return value;
        }

        [Serializable]
        private sealed class Manifest { public string PackageVersion = string.Empty; public Bundle[] BundleList = null; }
        [Serializable]
        private sealed class Bundle
        {
            public string BundleName = string.Empty;
            public string FileHash = string.Empty;
            public long FileSize = 0;
        }
        [Serializable]
        private sealed class Change
        {
            public string BundleName;
            public string OldHash;
            public string NewHash;
            public long Bytes;
        }
        [Serializable]
        private sealed class DiffReport
        {
            public string Version;
            public string Baseline;
            public Change[] Changed;
            public string[] Removed;
            public string[] Unexpected;
            public long ChangedBytes;
        }
    }
}
