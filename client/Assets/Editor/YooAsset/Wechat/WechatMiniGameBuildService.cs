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
                settings.VersionPointerFileName,
                request.ExpectedRemoteVersion,
                settings.RequestTimeoutSeconds,
                out string remoteManifestJson);
            var context = new WechatMiniGameBuildContext(
                request,
                absoluteOutput,
                remoteVersion,
                remoteManifestJson);

            WechatMiniGameBuildExtensionRunner.Validate(orderedExtensions, context);
            WechatMiniGameBuildExtensionRunner.BeforeBuild(orderedExtensions, context);

            // The SDK exports to DST, not relativeDST. Recompute it for this checkout
            // after extension hooks, before either the WebGL build or conversion starts.
            SynchronizeSdkOutputDirectory(absoluteOutput);
            ValidateSdkOutputDirectory(absoluteOutput);
            DateTime exportStartedUtc = DateTime.UtcNow;
            WXConvertCore.WXExportError error = WXConvertCore.DoExport(request.BuildWebGL);
            if (error != WXConvertCore.WXExportError.SUCCEED)
            {
                throw new InvalidOperationException(
                    "WeChat mini-game export failed during WXConvertCore.DoExport: " + error);
            }
            ValidateSdkOutputDirectory(absoluteOutput);
            // Check before AfterBuild: audio/SDK patches also rewrite game.js and could
            // otherwise make an old export appear newly generated.
            WechatMiniGameBuildPathPolicy.ValidateGeneratedEntryPoint(
                absoluteOutput, exportStartedUtc);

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
            if (symbols.Split(';').Any(symbol =>
                string.Equals(symbol.Trim(), "WEIXINMINIGAME", StringComparison.Ordinal)))
                throw new InvalidOperationException("Remove WEIXINMINIGAME from WebGL scripting defines; it makes the SDK read symbols from the WeixinMiniGame artifact directory. Use ROTATION_WECHAT instead.");
            bool found = symbols.Split(';').Any(symbol =>
                string.Equals(symbol.Trim(), "ROTATION_WECHAT", StringComparison.Ordinal));
            if (!found)
                throw new InvalidOperationException("WebGL scripting define ROTATION_WECHAT is required.");
            ValidateSdkEnvironment();
        }

        /// <summary>Checks the loaded SDK environment as well as project settings; package DLLs may be stale.</summary>
        public static void ValidateSdkEnvironment()
        {
#if !TUANJIE_2022_3_OR_NEWER
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL) return;
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(WXExtDef).TypeHandle);
            if (WXExtEnvDef.GETDEF("WEIXINMINIGAME"))
                throw new InvalidOperationException("The loaded WeChat SDK still targets WeixinMiniGame instead of WebGL. Reapply the WeChat build profile and recompile scripts before exporting; project settings alone do not refresh cached SDK assemblies.");
#endif
        }

        private static void ValidateSdkConfiguration(string outputDirectory)
        {
            UnityEngine.Object config = AssetDatabase.LoadMainAssetAtPath(ConfigAssetPath);
            if (config == null)
                throw new FileNotFoundException("WeChat SDK configuration is missing.", ConfigAssetPath);

            // Read decoded SDK fields, not YAML source text (quotes/escapes are not path characters).
            using (var sdk = new SerializedObject(config))
            {
                string normalizedOutput = outputDirectory.Replace('\\', '/').TrimEnd('/');
                if (!string.Equals(ReadSdkString(sdk, "relativeDST").Replace('\\', '/').TrimEnd('/'),
                    normalizedOutput, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        "MiniGameConfig relativeDST must target " + normalizedOutput + ".");
                }

                string appId = ReadSdkString(sdk, "Appid");
                if (string.IsNullOrWhiteSpace(appId))
                {
                    throw new InvalidOperationException(
                        "MiniGameConfig Appid must be configured before WeChat export.");
                }

                string backgroundAssetPath = ReadSdkString(sdk, "bgImageSrc");
                if (string.IsNullOrWhiteSpace(backgroundAssetPath) ||
                    backgroundAssetPath.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ||
                    Path.IsPathRooted(backgroundAssetPath))
                {
                    throw new InvalidOperationException(
                        "MiniGameConfig ProjectConf.bgImageSrc must be a valid project-relative asset path without literal quotes or control characters.");
                }
                string backgroundPath = Path.GetFullPath(Path.Combine(
                    Application.dataPath,
                    "..",
                    backgroundAssetPath));
                if (!File.Exists(backgroundPath))
                    throw new FileNotFoundException("WeChat loading background is missing.", backgroundPath);
            }
        }

        private static string ReadSdkString(SerializedObject sdk, string fieldName)
        {
            string propertyPath = "ProjectConf." + fieldName;
            SerializedProperty property = sdk.FindProperty(propertyPath);
            if (property == null || property.propertyType != SerializedPropertyType.String)
                throw new InvalidOperationException("WeChat SDK configuration string field is missing: " + propertyPath);
            return property.stringValue;
        }

        private static void SynchronizeSdkOutputDirectory(string absoluteOutput)
        {
            UnityEngine.Object config = AssetDatabase.LoadMainAssetAtPath(ConfigAssetPath);
            if (config == null)
                throw new FileNotFoundException("WeChat SDK configuration is missing.", ConfigAssetPath);

            using (var sdk = new SerializedObject(config))
            {
                string previousOutput = ReadSdkString(sdk, "DST");
                if (string.Equals(previousOutput, absoluteOutput, StringComparison.Ordinal))
                    return;

                sdk.FindProperty("ProjectConf.DST").stringValue = absoluteOutput;
                sdk.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssetIfDirty(config);
                Debug.Log("[WeChat.Build] Updated SDK output directory: " + previousOutput +
                          " -> " + absoluteOutput);
            }
        }

        private static void ValidateSdkOutputDirectory(string absoluteOutput)
        {
            string sdkOutput = WXConvertCore.config.ProjectConf.DST;
            if (string.IsNullOrWhiteSpace(sdkOutput) || !Path.IsPathRooted(sdkOutput) ||
                !string.Equals(Path.GetFullPath(sdkOutput).TrimEnd('/', '\\'),
                    absoluteOutput.TrimEnd('/', '\\'), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "WeChat SDK output directory differs from the build request. expected=" +
                    absoluteOutput + " actual=" + sdkOutput);
            }
        }

        private static string VerifyRemoteRelease(
            string remoteBaseUrl,
            string packageName,
            string versionPointerFileName,
            string expectedVersion,
            int timeoutSeconds,
            out string manifestJson)
        {
            using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(timeoutSeconds) })
            {
                string nonce = DateTime.UtcNow.Ticks.ToString();
                string pointerUrl = remoteBaseUrl + "/" + versionPointerFileName + "?t=" + nonce;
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
                manifestJson = manifest;
                return version;
            }
        }
    }
}
