using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using YooAsset.Editor;

namespace MiniGameKit.Template.Editor
{
    public enum RotationBuildPlatform { Manual, Wechat, Douyin }

    public static class RotationBuildPolicy
    {
        public const string ProfilePath = "Assets/Editor/Template/Rotation/RotationBuildProfile.asset";
        public const string LoginPath = "Assets/YooAssets/DefaultPackage/UIPrefab/LoginView.prefab";
        public static RotationBuildPlatform? CollectingPlatform { get; private set; }
        public static bool ExcludesLogin => CollectingPlatform.HasValue && CollectingPlatform.Value != RotationBuildPlatform.Manual;
        public static RotationBuildPlatform Selected => (AssetDatabase.LoadAssetAtPath<RotationBuildProfile>(ProfilePath)
            ?? throw new InvalidOperationException("Rotation build profile is missing.")).platform;
        public static string OutputRoot => Path.GetFullPath("Builds/YooAssetCandidates/" + Selected);

        public static IDisposable BeginBuild(BuildTarget target)
        {
            ValidateSymbols(target);
            if (CollectingPlatform.HasValue) throw new InvalidOperationException("A Rotation asset build is already active.");
            CollectingPlatform = Selected;
            return new BuildScope();
        }
        private sealed class BuildScope : IDisposable { public void Dispose() => CollectingPlatform = null; }

        public static void ValidateSymbols(BuildTarget target)
        {
            if (!Enum.IsDefined(typeof(RotationBuildPlatform), Selected))
                throw new BuildFailedException("Unknown Rotation build profile.");
            string[] symbols = PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.WebGL).Split(';');
            bool wx = symbols.Contains("WEIXINMINIGAME"), tt = symbols.Contains("ROTATION_DOUYIN");
            if (wx && tt || Selected == RotationBuildPlatform.Wechat && (!wx || tt)
                || Selected == RotationBuildPlatform.Douyin && (!tt || wx)
                || Selected == RotationBuildPlatform.Manual && target == BuildTarget.WebGL && (wx || tt))
                throw new BuildFailedException("Rotation profile and WebGL platform symbols do not agree. Select a Rotation build profile first.");
            if (Selected != RotationBuildPlatform.Manual && target != BuildTarget.WebGL)
                throw new BuildFailedException("Mini-game profiles require WebGL.");
        }

        public static void ValidateDependencies(System.Collections.Generic.IEnumerable<string> paths)
        {
            if (!ExcludesLogin) return;
            foreach (string path in paths)
                if (AssetDatabase.GetDependencies(path, true).Contains(LoginPath))
                    throw new BuildFailedException("LoginView is included by a mini-game asset: " + path);
        }

        public static void ValidateManifest(string directory)
        {
            if (!ExcludesLogin) return;
            string[] manifests = Directory.GetFiles(directory, "PackageManifest*.json", SearchOption.AllDirectories);
            if (manifests.Length == 0) throw new BuildFailedException("Cannot verify Rotation package: JSON manifest is missing.");
            foreach (string manifest in manifests)
                if (File.ReadAllText(manifest).Contains("UIPrefab/LoginView"))
                    throw new BuildFailedException("LoginView must not appear in a mini-game manifest.");
        }

        [Serializable]
        private sealed class BuiltInProfile
        {
            public string platform;
            public string[] files;
        }
        private const string BuiltInMarker = "rotation-build-profile.json";
        private static string BuiltInRoot(string packageName) => Path.Combine(AssetBundleBuilderHelper.GetStreamingAssetsRoot(), packageName);
        private static string[] BuiltInFiles(string root) => Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .Where(path => !path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(path) != BuiltInMarker)
            .Select(path => path.Substring(root.TrimEnd('/', '\\').Length + 1).Replace('\\', '/')).OrderBy(path => path, StringComparer.Ordinal).ToArray();

        public static void StampBuiltIn(string packageName)
        {
            string root = BuiltInRoot(packageName);
            if (!Directory.Exists(root)) throw new BuildFailedException("Built-in package output is missing.");
            File.WriteAllText(Path.Combine(root, BuiltInMarker), JsonUtility.ToJson(new BuiltInProfile
            {
                platform = Selected.ToString(), files = BuiltInFiles(root)
            }));
        }

        public static void ValidateBuiltIn(string packageName)
        {
            string root = BuiltInRoot(packageName);
            if (!Directory.Exists(root) || BuiltInFiles(root).Length == 0) return;
            string marker = Path.Combine(root, BuiltInMarker);
            if (!File.Exists(marker)) throw new BuildFailedException("Rebuild built-in resources with the selected Rotation profile; old StreamingAssets are unverified.");
            var profile = JsonUtility.FromJson<BuiltInProfile>(File.ReadAllText(marker));
            if (profile == null || profile.platform != Selected.ToString() || profile.files == null
                || !profile.files.SequenceEqual(BuiltInFiles(root)))
                throw new BuildFailedException("StreamingAssets contain a different Rotation profile or stale bundle files. Rebuild built-in resources.");
        }

        [MenuItem("MiniGameKit/Rotation/Build Profile/Manual")]
        private static void Manual() => Select(RotationBuildPlatform.Manual);
        [MenuItem("MiniGameKit/Rotation/Build Profile/WeChat")]
        private static void Wechat() => Select(RotationBuildPlatform.Wechat);
        [MenuItem("MiniGameKit/Rotation/Build Profile/Douyin")]
        private static void Douyin() => Select(RotationBuildPlatform.Douyin);
        private static void Select(RotationBuildPlatform platform)
        {
            var profile = AssetDatabase.LoadAssetAtPath<RotationBuildProfile>(ProfilePath);
            if (profile == null) throw new InvalidOperationException("Rotation build profile is missing.");
            var symbols = PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.WebGL).Split(';')
                .Where(s => !string.IsNullOrWhiteSpace(s) && s != "WEIXINMINIGAME" && s != "ROTATION_DOUYIN").ToList();
            if (platform != RotationBuildPlatform.Manual) symbols.Add(platform == RotationBuildPlatform.Wechat ? "WEIXINMINIGAME" : "ROTATION_DOUYIN");
            PlayerSettings.SetScriptingDefineSymbolsForGroup(BuildTargetGroup.WebGL, string.Join(";", symbols));
            profile.platform = platform;
            EditorUtility.SetDirty(profile); AssetDatabase.SaveAssetIfDirty(profile);
        }
    }

    public sealed class RotationPrefabFilter : IFilterRule
    {
        public string FindAssetType => EAssetSearchType.Prefab.ToString();
        public bool IsCollectAsset(FilterRuleData data) => Path.GetExtension(data.AssetPath) == ".prefab"
            && !(RotationBuildPolicy.ExcludesLogin && data.AssetPath.Replace('\\', '/') == RotationBuildPolicy.LoginPath);
    }

    public sealed class RotationUiAssetFilter : IFilterRule
    {
        public string FindAssetType => EAssetSearchType.All.ToString();
        public bool IsCollectAsset(FilterRuleData data)
        {
            string path = data.AssetPath.Replace('\\', '/');
            if (path.Contains("/_DuplicateImages/")) return false;
            // Source sprites (including future UI directories) are dependencies, not loadable addresses.
            // Only atlas assets participate in the UI/Sprites/<name> loading contract.
            const string atlasRoot = "Assets/YooAssets/DefaultPackage/UI/Sprites/";
            return path.StartsWith(atlasRoot, StringComparison.Ordinal)
                && string.Equals(Path.GetExtension(path), ".spriteatlas", StringComparison.OrdinalIgnoreCase);
        }
    }

    public sealed class RotationPlayerBuildGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder => -1000;
        public void OnPreprocessBuild(UnityEditor.Build.Reporting.BuildReport report)
        {
            RotationResourceAudit.ValidateForBuild();
            RotationBuildPolicy.ValidateSymbols(report.summary.platform);
            if (RotationBuildPolicy.Selected == RotationBuildPlatform.Manual) return;
            using (RotationBuildPolicy.BeginBuild(report.summary.platform))
            {
                string[] roots = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path)
                    .Concat(AssetDatabase.GetAllAssetPaths().Where(p => p.Contains("/Resources/") && !AssetDatabase.IsValidFolder(p))).ToArray();
                RotationBuildPolicy.ValidateDependencies(roots);
                RotationBuildPolicy.ValidateBuiltIn(TemplateYooAssetBuild.Settings.PackageName);
            }
        }
    }
}
