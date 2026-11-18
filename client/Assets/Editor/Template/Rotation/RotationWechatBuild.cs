using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MiniGameKit.Ads;
using MiniGameKit.Editor.Wechat;
using MiniGameKit.Editor.YooAsset.Publish;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace MiniGameKit.Template.Editor
{
    /// <summary>Project release checks; does not rewrite assets or publish remote resources.</summary>
    public static class RotationWechatBuild
    {
        public const string OutputDirectory = "Builds/WechatMiniGame";
        private const string ConfigPath = "Assets/WX-WASM-SDK-V2/Editor/MiniGameConfig.asset";
        private const string ObjectPrefix = "game_res/1003/yoo/WebGL/DefaultPackage";

        public static void PrepareCodeSubpackage(string outputDirectory)
        {
            // The pinned converter writes Brotli output without creating its parent directory.
            // Called afterBuildTemplate, after SDK output cleanup and before WASM compression.
            // Preserve any existing entry and compiled WASM files.
            string directory = Path.Combine(outputDirectory, "minigame", "wasmcode");
            Directory.CreateDirectory(directory);
            string entry = Path.Combine(directory, "game.js");
            if (!File.Exists(entry))
                File.WriteAllText(entry, "// Entry for the Unity WASM code subpackage.\n");
        }

        [MenuItem("MiniGameKit/Rotation/Validate WeChat Release")]
        public static void ValidateForExport()
        {
            if (RotationBuildPolicy.Selected != RotationBuildPlatform.Wechat)
                throw new BuildFailedException("Select MiniGameKit/Rotation/Build Profile/WeChat before exporting.");
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
                throw new BuildFailedException("Switch the active Unity build target to WebGL before exporting.");
            RotationBuildPolicy.ValidateSymbols(BuildTarget.WebGL);
            RotationCaohuaSdkExport.Validate();
            RotationResourceAudit.ValidateForBuild();
            using (RotationBuildPolicy.BeginBuild(BuildTarget.WebGL))
                TemplateYooAssetBuild.ValidateAddresses();
            RotationBuildPolicy.ValidateBuiltIn(TemplateYooAssetBuild.Settings.PackageName);
            Debug.Log("[Rotation.WeChat] Local release checks passed. CDN publication and device acceptance are separate checks.");
        }

        public static void ValidateConfiguration()
        {
            WechatMiniGameBuildService.ValidateSdkEnvironment();
            var assets = TemplateYooAssetBuild.Settings;
            assets.ValidateForRemoteStartup();
            if (assets.ClientVersion != PlayerSettings.bundleVersion)
                throw new BuildFailedException("Resource clientVersion must match Player Settings bundleVersion.");
            if (assets.PackageName != "DefaultPackage"
                || !Uri.TryCreate(assets.RemotePrimaryUrl, UriKind.Absolute, out var cdn)
                || cdn.Scheme != Uri.UriSchemeHttps || cdn.Host.EndsWith(".example.com", StringComparison.OrdinalIgnoreCase)
                || cdn.AbsolutePath.TrimEnd('/') != "/" + ObjectPrefix || cdn.Query.Length != 0 || cdn.Fragment.Length != 0)
                throw new BuildFailedException("Rotation requires an HTTPS CDN at /" + ObjectPrefix + ".");
            if (assets.RemoteFallbackUrl != assets.RemotePrimaryUrl)
            {
                if (!Uri.TryCreate(assets.RemoteFallbackUrl, UriKind.Absolute, out var fallback)
                    || fallback.Scheme != Uri.UriSchemeHttps || fallback.AbsolutePath.TrimEnd('/') != "/" + ObjectPrefix)
                    throw new BuildFailedException("Rotation fallback CDN must use the same game 1003 resource path.");
            }

            var publish = MiniGameKitYooAssetPublishSettings.instance;
            if (publish.PackageName != assets.PackageName || publish.ObjectPrefix != ObjectPrefix
                || publish.CdnBaseUrl != assets.RemotePrimaryUrl || string.IsNullOrWhiteSpace(publish.Endpoint)
                || string.IsNullOrWhiteSpace(publish.BucketName))
                throw new BuildFailedException("Release Center OBS/CDN settings must match the runtime game 1003 route.");

            var sdk = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(ConfigPath)
                ?? throw new BuildFailedException("WeChat SDK configuration is missing."));
            RequireString(sdk, "ProjectConf.CDN", assets.RemotePrimaryUrl);
            RequireString(sdk, "ProjectConf.StreamCDN", assets.RemotePrimaryUrl);
            RequireString(sdk, "ProjectConf.relativeDST", OutputDirectory);
            if (!Regex.IsMatch(ReadString(sdk, "ProjectConf.Appid"), @"^wx[0-9a-f]{16}$"))
                throw new BuildFailedException("Configure a valid WeChat AppID.");
            if (ReadInt(sdk, "ProjectConf.Orientation") != 0 || ReadInt(sdk, "ProjectConf.assetLoadType") != 1)
                throw new BuildFailedException("Rotation requires portrait orientation and data-package subpackage loading.");
            var identifiers = ReadString(sdk, "ProjectConf.bundlePathIdentifier").Split(';');
            if (!identifiers.Contains("StreamingAssets") || !identifiers.Contains(".bundle"))
                throw new BuildFailedException("Strip StreamingAssets and .bundle files from the WeChat first data package.");

            var backend = AssetDatabase.LoadAssetAtPath<MiniGameKit.MiniGameKitSettings>("Assets/Resources/MiniGameKitSettings.asset");
            if (backend == null || backend.gameId != 1003)
                throw new BuildFailedException("Rotation backend configuration must use game ID 1003.");
            var ads = AssetDatabase.LoadAssetAtPath<RewardedAdSettings>("Assets/Resources/Config/RewardedAdSettings.asset");
            foreach (var placement in new[] { RewardedAdPlacement.Revive, RewardedAdPlacement.ExtraChance })
                if (ads == null || !Regex.IsMatch(ads.GetAdUnitId(placement), @"^adunit-[0-9a-f]{16}$"))
                    throw new BuildFailedException("Configure a rewarded-video ad unit for " + placement + ".");
        }

        internal static string ReadString(SerializedObject config, string property)
        {
            return config.FindProperty(property)?.stringValue
                ?? throw new BuildFailedException("WeChat SDK configuration field is missing: " + property);
        }

        private static void RequireString(SerializedObject config, string property, string expected)
        {
            if (ReadString(config, property).TrimEnd('/') != expected)
                throw new BuildFailedException(property + " must be " + expected + ".");
        }

        private static int ReadInt(SerializedObject config, string property)
        {
            return config.FindProperty(property)?.intValue
                ?? throw new BuildFailedException("WeChat SDK configuration field is missing: " + property);
        }

        public static void ValidateOutput(string outputDirectory)
        {
            var sdk = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(ConfigPath));
            string appId = ReadString(sdk, "ProjectConf.Appid");
            string root = Path.Combine(outputDirectory, "minigame");
            var project = JsonUtility.FromJson<ExportProject>(File.ReadAllText(Path.Combine(root, "project.config.json")));
            var game = JsonUtility.FromJson<ExportGame>(File.ReadAllText(Path.Combine(root, "game.json")));
            string gameJs = File.ReadAllText(Path.Combine(root, "game.js"));
            string codeRoot = Path.Combine(root, "wasmcode");
            if (!File.Exists(Path.Combine(codeRoot, "game.js")) || !Directory.Exists(codeRoot)
                || !Directory.GetFiles(codeRoot, "*.wasm.br").Any(path => new FileInfo(path).Length > 0))
                throw new BuildFailedException("WeChat WASM code subpackage is missing or empty. Rebuild before uploading.");
            string dataRoot = Path.Combine(root, "data-package");
            if (project == null || project.appid != appId || game == null || game.deviceOrientation != "portrait"
                || game.subpackages == null || !game.subpackages.Any(package => package != null && package.root == "data-package/")
                || !Directory.Exists(dataRoot) || !Directory.GetFiles(dataRoot, "*.bin.*").Any(path => new FileInfo(path).Length > 0)
                || !Regex.IsMatch(gameJs, @"loadDataPackageFromSubpackage\s*:\s*true\b")
                || !ContainsJsString(gameJs, "APPID", appId)
                || !ContainsJsString(gameJs, "DATA_CDN", TemplateYooAssetBuild.Settings.RemotePrimaryUrl))
                throw new BuildFailedException("Exported WeChat configuration/data-package is inconsistent. Rebuild; do not upload this output.");
            long bytes = Directory.GetFiles(root, "*", SearchOption.AllDirectories).Sum(path => new FileInfo(path).Length);
            Debug.Log("[Rotation.WeChat] Export verified: " + root + "; local bytes=" + bytes + ". Confirm package accounting in WeChat Developer Tools.");
        }

        private static bool ContainsJsString(string source, string field, string value)
        {
            return Regex.IsMatch(source, Regex.Escape(field) + @"\s*:\s*['""]"
                + Regex.Escape(value) + @"['""]");
        }

        [Serializable]
        private sealed class ExportProject { public string appid = string.Empty; }
        [Serializable]
        private sealed class ExportGame
        {
            public string deviceOrientation = string.Empty;
            public Subpackage[] subpackages = null;
        }
        [Serializable]
        private sealed class Subpackage { public string root = string.Empty; }
    }

    public sealed class RotationWechatBuildExtension : IWechatMiniGameBuildExtension
    {
        public int Order => 0;

        public void Validate(WechatMiniGameBuildContext context)
        {
            RotationWechatBuild.ValidateForExport();
            string expectedOutput = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", RotationWechatBuild.OutputDirectory));
            if (!string.Equals(context.AbsoluteOutputDirectory, expectedOutput, StringComparison.OrdinalIgnoreCase))
                throw new BuildFailedException("Rotation WeChat output must be " + expectedOutput + ".");
            RotationBuildPolicy.ValidateManifestJson(context.RemoteManifestJson,
                TemplateYooAssetBuild.Settings.PackageName, context.RemoteVersion,
                RotationResourceAudit.GetRequiredAddresses(true), true);
        }

        public void BeforeBuild(WechatMiniGameBuildContext context)
        {
            EditorUserBuildSettings.webGLBuildSubtarget = WebGLTextureSubtarget.ASTC;
        }

        public void AfterBuild(WechatMiniGameBuildContext context, WechatMiniGameBuildResult result)
        {
            RotationWechatAudioExport.PatchOutput(result.OutputDirectory);
            RotationCaohuaSdkExport.PatchOutput(result.OutputDirectory);
            RotationWechatBuild.ValidateOutput(result.OutputDirectory);
        }
    }
}
