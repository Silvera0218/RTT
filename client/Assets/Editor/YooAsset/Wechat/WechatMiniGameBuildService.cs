using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using MiniGameKit.Assets.YooAsset;
using UnityEditor;
using UnityEngine;
using WeChatWASM;

namespace MiniGameKit.Editor.Wechat
{
    public static class WechatMiniGameBuildService
    {
        private const string ConfigAssetPath =
            "Assets/WX-WASM-SDK-V2/Editor/MiniGameConfig.asset";
        private const string SettingsResourcePath = "Config/MiniGameKitSettings";

        public static WechatMiniGameBuildResult Build(
            WechatMiniGameBuildRequest request,
            IEnumerable<IWechatMiniGameBuildExtension> extensions = null)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));

            IWechatMiniGameBuildExtension[] orderedExtensions =
                (extensions ?? DiscoverExtensions()).ToArray();

            MiniGameKitSettings settings = Resources.Load<MiniGameKitSettings>(
                SettingsResourcePath);
            if (settings == null)
                throw new InvalidOperationException(
                    "MiniGameKit settings resource is missing at Resources/" +
                    SettingsResourcePath + ".asset.");
            settings.ValidateForRemoteStartup();

            string absoluteOutput = ValidateOutputDirectory(request.OutputDirectory);
            ValidateEnabledScenes();
            ValidateWechatDefine();
            ValidateSdkConfiguration(request.OutputDirectory);
            string remoteVersion = VerifyRemoteRelease(
                settings.RemotePrimaryUrl,
                settings.PackageName,
                request.ExpectedRemoteVersion,
                settings.RequestTimeoutSeconds);
            var context = new WechatMiniGameBuildContext(
                request,
                absoluteOutput,
                remoteVersion);

            WechatMiniGameBuildExtensionRunner.Validate(orderedExtensions, context);
            WechatMiniGameBuildExtensionRunner.BeforeBuild(orderedExtensions, context);

            WXConvertCore.WXExportError error = WXConvertCore.DoExport(request.BuildWebGL);
            if (error != WXConvertCore.WXExportError.SUCCEED)
            {
                throw new InvalidOperationException(
                    "WeChat mini-game export failed during WXConvertCore.DoExport: " + error);
            }
            if (!Directory.Exists(absoluteOutput))
            {
                throw new DirectoryNotFoundException(
                    "WeChat export reported success but output is missing: " + absoluteOutput);
            }

            var result = new WechatMiniGameBuildResult
            {
                OutputDirectory = absoluteOutput,
                RemoteVersion = remoteVersion,
                CompletedUtc = DateTime.UtcNow
            };
            WechatMiniGameBuildExtensionRunner.AfterBuild(
                orderedExtensions,
                context,
                result);
            return result;
        }

        private static IEnumerable<IWechatMiniGameBuildExtension> DiscoverExtensions()
        {
            foreach (Type type in TypeCache.GetTypesDerivedFrom<IWechatMiniGameBuildExtension>())
            {
                if (!type.IsAbstract && !type.IsInterface && type.GetConstructor(Type.EmptyTypes) != null)
                    yield return (IWechatMiniGameBuildExtension)Activator.CreateInstance(type);
            }
        }

        private static string ValidateOutputDirectory(string relativePath)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return WechatMiniGameBuildPathPolicy.ResolveOutputDirectory(
                projectRoot,
                relativePath);
        }

        private static void ValidateEnabledScenes()
        {
            if (!EditorBuildSettings.scenes.Any(scene => scene.enabled && !string.IsNullOrWhiteSpace(scene.path)))
                throw new InvalidOperationException("At least one enabled build scene is required.");
        }

        private static void ValidateWechatDefine()
        {
            string symbols = PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.WebGL);
            bool found = symbols.Split(';').Any(symbol =>
                string.Equals(symbol.Trim(), "WEIXINMINIGAME", StringComparison.Ordinal));
            if (!found)
                throw new InvalidOperationException("WebGL scripting define WEIXINMINIGAME is required.");
        }

        private static void ValidateSdkConfiguration(string outputDirectory)
        {
            string absoluteConfig = Path.GetFullPath(
                Path.Combine(Application.dataPath, "..", ConfigAssetPath));
            if (!File.Exists(absoluteConfig))
                throw new FileNotFoundException("WeChat SDK configuration is missing.", absoluteConfig);

            string yaml = File.ReadAllText(absoluteConfig);
            string normalizedOutput = outputDirectory.Replace('\\', '/').TrimEnd('/');
            if (!yaml.Contains("relativeDST: " + normalizedOutput))
            {
                throw new InvalidOperationException(
                    "MiniGameConfig relativeDST must target " + normalizedOutput + ".");
            }

            string appId = ReadYamlValue(yaml, "Appid");
            if (string.IsNullOrWhiteSpace(appId))
            {
                throw new InvalidOperationException(
                    "MiniGameConfig Appid must be configured before WeChat export.");
            }

            string backgroundAssetPath = ReadYamlValue(yaml, "bgImageSrc");
            if (string.IsNullOrWhiteSpace(backgroundAssetPath) ||
                Path.IsPathRooted(backgroundAssetPath))
            {
                throw new InvalidOperationException(
                    "MiniGameConfig bgImageSrc must be a project-relative asset path.");
            }
            string backgroundPath = Path.GetFullPath(Path.Combine(
                Application.dataPath,
                "..",
                backgroundAssetPath));
            if (!File.Exists(backgroundPath))
                throw new FileNotFoundException("WeChat loading background is missing.", backgroundPath);
        }

        private static string ReadYamlValue(string yaml, string fieldName)
        {
            string prefix = fieldName + ":";
            foreach (string line in yaml.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith(prefix, StringComparison.Ordinal))
                    return trimmed.Substring(prefix.Length).Trim();
            }
            return string.Empty;
        }

        private static string VerifyRemoteRelease(
            string remoteBaseUrl,
            string packageName,
            string expectedVersion,
            int timeoutSeconds)
        {
            using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(timeoutSeconds) })
            {
                string nonce = DateTime.UtcNow.Ticks.ToString();
                string pointerUrl = remoteBaseUrl + "/" + packageName + ".version?t=" + nonce;
                string version = client.GetStringAsync(pointerUrl).GetAwaiter().GetResult().Trim();
                if (string.IsNullOrWhiteSpace(version))
                    throw new InvalidOperationException("CDN returned an empty YooAsset version pointer.");
                if (!string.IsNullOrWhiteSpace(expectedVersion) &&
                    !string.Equals(version, expectedVersion.Trim(), StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        "CDN version pointer does not match the expected release. expected=" +
                        expectedVersion.Trim() + " actual=" + version);
                }

                string manifestUrl = remoteBaseUrl + "/" + packageName + "_" + version + ".json?t=" + nonce;
                string manifest = client.GetStringAsync(manifestUrl).GetAwaiter().GetResult();
                if (string.IsNullOrWhiteSpace(manifest))
                    throw new InvalidOperationException("CDN returned an empty YooAsset manifest.");
                return version;
            }
        }
    }
}
