using System;
using System.IO;
using System.IO.Compression;
using MiniGameKit.EditorTools;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MiniGameKit.Editor
{
    public sealed class MiniGameKitDevBuildWindow : EditorWindow
    {
        private const string DefaultPackageName = "MiniGameKitDev";
        private const string AndroidOutputRoot = "Builds/Android";
        private const string WindowsOutputRoot = "Builds/Windows";
        private const string BuildinCatalogFileName = "BuildinCatalog.bytes";

        private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

        private BuildTarget _target;
        private string _packageName = DefaultPackageName;

        [MenuItem("MiniGameKit/Build/Android Dev...")]
        public static void OpenAndroidDevBuildWindow()
        {
            Open(BuildTarget.Android);
        }

        [MenuItem("MiniGameKit/Build/Windows Dev...")]
        public static void OpenWindowsDevBuildWindow()
        {
            Open(BuildTarget.StandaloneWindows64);
        }

        private static void Open(BuildTarget target)
        {
            MiniGameKitDevBuildWindow window = GetWindow<MiniGameKitDevBuildWindow>(true, "Build MiniGameKit Dev");
            window._target = target;
            window._packageName = DefaultPackageName;
            window.minSize = new Vector2(360f, 130f);
            window.ShowUtility();
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Environment", "dev");
            EditorGUILayout.LabelField("Target", GetTargetDisplayName(_target));
            _packageName = EditorGUILayout.TextField("Output Package Name", _packageName);

            string sanitizedPackageName = SanitizePackageName(_packageName);
            if (!string.Equals(_packageName, sanitizedPackageName, System.StringComparison.Ordinal))
            {
                EditorGUILayout.HelpBox("Invalid filename characters will be replaced with underscores.", MessageType.Info);
            }

            using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(sanitizedPackageName)))
            {
                if (GUILayout.Button("Build"))
                {
                    BuildDevPackage(_target, sanitizedPackageName);
                }
            }
        }

        public static void BuildWindowsCli()
        {
            string outExe = null;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "-rotationWinOut", StringComparison.OrdinalIgnoreCase))
                {
                    outExe = args[i + 1];
                    break;
                }
            }
            BuildDevPackage(BuildTarget.StandaloneWindows64, "Rotation", outExe);
        }

        private static void BuildDevPackage(BuildTarget target, string packageName, string customOutputPath = null)
        {
            bool batch = UnityEngine.Application.isBatchMode;
            try
            {
                AndroidBuildSettingsUtility.ValidateForBuild(target);
            }
            catch (BuildFailedException exception)
            {
                Debug.LogError(exception.Message);
                if (batch) throw;
                return;
            }

            string[] scenes = GetEnabledScenes();
            if (scenes.Length == 0)
            {
                if (batch) throw new InvalidOperationException("No enabled scenes found in EditorBuildSettings.");
                EditorUtility.DisplayDialog("Build Failed", "No enabled scenes found in EditorBuildSettings.", "OK");
                return;
            }

            string locationPathName = string.IsNullOrWhiteSpace(customOutputPath)
                ? GetOutputPath(target, packageName)
                : Path.GetFullPath(customOutputPath);
            Directory.CreateDirectory(Path.GetDirectoryName(locationPathName));

            var profile = AssetDatabase.LoadAssetAtPath<global::MiniGameKit.Template.Editor.RotationBuildProfile>(
                global::MiniGameKit.Template.Editor.RotationBuildPolicy.ProfilePath);
            var prevPlatform = profile != null ? profile.platform : global::MiniGameKit.Template.Editor.RotationBuildPlatform.Manual;
            string prevWebglSymbols = PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.WebGL);
            var prevFullScreen = PlayerSettings.fullScreenMode;
            int prevWidth = PlayerSettings.defaultScreenWidth;
            int prevHeight = PlayerSettings.defaultScreenHeight;
            bool prevResizable = PlayerSettings.resizableWindow;

            try
            {
                if (target != BuildTarget.WebGL && profile != null && profile.platform != global::MiniGameKit.Template.Editor.RotationBuildPlatform.Manual)
                {
                    var cleaned = System.Linq.Enumerable.Where(
                        prevWebglSymbols.Split(';'),
                        sym => !string.IsNullOrWhiteSpace(sym) && sym != "WEIXINMINIGAME" && sym != "ROTATION_WECHAT" && sym != "ROTATION_DOUYIN");
                    PlayerSettings.SetScriptingDefineSymbolsForGroup(BuildTargetGroup.WebGL, string.Join(";", cleaned));
                    profile.platform = global::MiniGameKit.Template.Editor.RotationBuildPlatform.Manual;
                    EditorUtility.SetDirty(profile);
                    AssetDatabase.SaveAssetIfDirty(profile);
                }

                if (target == BuildTarget.StandaloneWindows64)
                {
                    PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
                    PlayerSettings.defaultScreenWidth = 540;
                    PlayerSettings.defaultScreenHeight = 1200;
                    PlayerSettings.resizableWindow = true;
                }

                if (EditorSettings.spritePackerMode == SpritePackerMode.Disabled)
                {
                    EditorSettings.spritePackerMode = SpritePackerMode.BuildTimeOnlyAtlas;
                }

                SwitchBuildTarget(target);
                global::MiniGameKit.Template.Editor.RotationAtlasSetup.Rebuild();
                BuildYooAssetBuildinPackage(target, packageName);
                ValidateEditorBuildinCatalog();

                BuildPlayerOptions options = new BuildPlayerOptions
                {
                    scenes = scenes,
                    target = target,
                    locationPathName = locationPathName,
                    options = BuildOptions.None
                };

                BuildReport report = BuildPipeline.BuildPlayer(options);
                if (report.summary.result != BuildResult.Succeeded)
                {
                    throw new InvalidOperationException("Player build failed: " + report.summary.result);
                }

                ValidatePlayerBuildinCatalog(target, locationPathName);
                Debug.Log("[MiniGameKitBuild] Dev build succeeded: " + locationPathName);
                if (!batch) EditorUtility.DisplayDialog("Build Succeeded", locationPathName, "OK");
            }
            catch (Exception ex)
            {
                Debug.LogError("[MiniGameKitBuild] Dev build failed: " + ex);
                if (batch) throw;
                EditorUtility.DisplayDialog("Build Failed", ex.Message, "OK");
            }
            finally
            {
                CleanupBuildinPackageDirectory();
                if (target == BuildTarget.StandaloneWindows64)
                {
                    PlayerSettings.fullScreenMode = prevFullScreen;
                    PlayerSettings.defaultScreenWidth = prevWidth;
                    PlayerSettings.defaultScreenHeight = prevHeight;
                    PlayerSettings.resizableWindow = prevResizable;
                }
                if (target != BuildTarget.WebGL && profile != null && profile.platform != prevPlatform)
                {
                    PlayerSettings.SetScriptingDefineSymbolsForGroup(BuildTargetGroup.WebGL, prevWebglSymbols);
                    profile.platform = prevPlatform;
                    EditorUtility.SetDirty(profile);
                    AssetDatabase.SaveAssetIfDirty(profile);
                }
            }
        }

        private static string[] GetEnabledScenes()
        {
            System.Collections.Generic.List<string> scenes = new System.Collections.Generic.List<string>();
            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
            {
                if (scene.enabled && !string.IsNullOrWhiteSpace(scene.path))
                {
                    scenes.Add(scene.path);
                }
            }

            return scenes.ToArray();
        }

        private static void SwitchBuildTarget(BuildTarget target)
        {
            if (target == BuildTarget.Android)
            {
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                {
                    throw new InvalidOperationException("Failed to switch active build target to Android.");
                }

                AndroidBuildSettingsUtility.FixAndroidBuildSettings();
                return;
            }

            if (target == BuildTarget.StandaloneWindows64)
            {
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
                {
                    throw new InvalidOperationException("Failed to switch active build target to Windows.");
                }

                return;
            }

            throw new InvalidOperationException("Unsupported dev build target: " + target);
        }

        private static void BuildYooAssetBuildinPackage(BuildTarget target, string packageVersion)
        {
            var result = global::MiniGameKit.Template.Editor.TemplateYooAssetBuild.Build(target, packageVersion, true);
            if (!result.Success)
            {
                throw new InvalidOperationException("YooAsset build-in package build failed: " + result.ErrorInfo);
            }
        }

        private static string GetBuiltinShaderBundleName()
        {
            bool uniqueBundleName = false;
            if (global::YooAsset.Editor.AssetBundleCollectorSettingData.Setting != null)
            {
                uniqueBundleName = global::YooAsset.Editor.AssetBundleCollectorSettingData.Setting.UniqueBundleName;
            }

            global::YooAsset.Editor.PackRuleResult packRuleResult =
                global::YooAsset.Editor.DefaultPackRule.CreateShadersPackRuleResult();
            return packRuleResult.GetBundleName(global::MiniGameKit.Template.Editor.TemplateYooAssetBuild.Settings.PackageName, uniqueBundleName);
        }

        private static void ValidateEditorBuildinCatalog()
        {
            string catalogPath = GetBuildinCatalogPath();
            if (!File.Exists(catalogPath))
            {
                throw new InvalidOperationException("YooAsset build-in catalog is missing before Player build: " + catalogPath);
            }
        }

        private static void ValidatePlayerBuildinCatalog(BuildTarget target, string locationPathName)
        {
            if (target == BuildTarget.Android)
            {
                ValidateAndroidApkBuildinCatalog(locationPathName);
                return;
            }

            if (target == BuildTarget.StandaloneWindows64)
            {
                ValidateWindowsBuildinCatalog(locationPathName);
                return;
            }

            throw new InvalidOperationException("Unsupported dev build target: " + target);
        }

        private static void ValidateWindowsBuildinCatalog(string locationPathName)
        {
            string outputDirectory = Path.GetDirectoryName(locationPathName);
            string dataDirectory = Path.Combine(
                outputDirectory,
                Path.GetFileNameWithoutExtension(locationPathName) + "_Data");
            string catalogPath = Path.Combine(
                dataDirectory,
                "StreamingAssets",
                global::YooAsset.YooAssetSettingsData.GetDefaultYooFolderName(),
                global::MiniGameKit.Template.Editor.TemplateYooAssetBuild.Settings.PackageName,
                BuildinCatalogFileName);

            if (!File.Exists(catalogPath))
            {
                throw new InvalidOperationException("Windows build is missing YooAsset build-in catalog: " + catalogPath);
            }
        }

        private static void ValidateAndroidApkBuildinCatalog(string locationPathName)
        {
            if (!File.Exists(locationPathName))
            {
                throw new InvalidOperationException("Android APK was not generated: " + locationPathName);
            }

            string entryName = "assets/" +
                               global::YooAsset.YooAssetSettingsData.GetDefaultYooFolderName() + "/" +
                               global::MiniGameKit.Template.Editor.TemplateYooAssetBuild.Settings.PackageName + "/" +
                               BuildinCatalogFileName;
            using (FileStream apkStream = File.OpenRead(locationPathName))
            using (ZipArchive apk = new ZipArchive(apkStream, ZipArchiveMode.Read))
            {
                if (apk.GetEntry(entryName) == null)
                {
                    throw new InvalidOperationException("Android APK is missing YooAsset build-in catalog: " + entryName);
                }
            }
        }

        private static string GetBuildinPackageRoot()
        {
            return Path.Combine(
                global::YooAsset.Editor.AssetBundleBuilderHelper.GetStreamingAssetsRoot(),
                global::MiniGameKit.Template.Editor.TemplateYooAssetBuild.Settings.PackageName);
        }

        private static string GetBuildinCatalogPath()
        {
            return Path.Combine(GetBuildinPackageRoot(), BuildinCatalogFileName);
        }

        private static void CleanupBuildinPackageDirectory()
        {
            try
            {
                string buildinPackageRoot = GetBuildinPackageRoot();
                DeleteDirectoryAndMeta(buildinPackageRoot);

                string yooRoot = Path.GetDirectoryName(buildinPackageRoot);
                DeleteDirectoryIfEmptyAndMeta(yooRoot);

                string streamingAssetsRoot = Path.GetDirectoryName(yooRoot);
                DeleteDirectoryIfEmptyAndMeta(streamingAssetsRoot);

                AssetDatabase.Refresh();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MiniGameKitBuild] Failed to clean YooAsset build-in package directory: " + ex.Message);
            }
        }

        private static void DeleteDirectoryIfEmptyAndMeta(string directory)
        {
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            {
                return;
            }

            if (Directory.GetFileSystemEntries(directory).Length == 0)
            {
                DeleteDirectoryAndMeta(directory);
            }
        }

        private static void DeleteDirectoryAndMeta(string directory)
        {
            if (string.IsNullOrEmpty(directory))
            {
                return;
            }

            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }

            string metaPath = directory + ".meta";
            if (File.Exists(metaPath))
            {
                File.Delete(metaPath);
            }
        }

        private static string GetOutputPath(BuildTarget target, string packageName)
        {
            if (target == BuildTarget.Android)
            {
                return Path.Combine(AndroidOutputRoot, packageName + ".apk");
            }

            return Path.Combine(WindowsOutputRoot, packageName, packageName + ".exe");
        }

        private static string SanitizePackageName(string packageName)
        {
            if (string.IsNullOrWhiteSpace(packageName))
            {
                return string.Empty;
            }

            string trimmed = packageName.Trim();
            foreach (char invalidChar in InvalidFileNameChars)
            {
                trimmed = trimmed.Replace(invalidChar, '_');
            }

            return trimmed;
        }

        private static string GetTargetDisplayName(BuildTarget target)
        {
            return target == BuildTarget.Android ? "Android" : "Windows";
        }
    }
}
