using System;
using System.IO;
using System.Linq;
using MiniGameKit.Editor.YooAsset;
using MiniGameKit.Editor.YooAsset.Publish;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Y = YooAsset.Editor;
using AssetSettings = MiniGameKit.Assets.YooAsset.MiniGameKitSettings;

namespace MiniGameKit.Template.Editor
{
    /// <summary>Template package preset. Shared services never know sample addresses or output roots.</summary>
    public static class TemplateYooAssetBuild
    {
        private const string Root = "Assets/YooAssets/DefaultPackage/";
        private const string Marker = "MiniGameKit remote YooAsset package";
        public static AssetSettings Settings => AssetDatabase.LoadAssetAtPath<AssetSettings>(
            "Assets/Resources/Config/MiniGameKitSettings.asset")
            ?? throw new InvalidOperationException("Run the template Bootstrap migration before configuring or building assets.");

        [MenuItem("MiniGameKit/Template/Configure Collectors")]
        public static void ConfigureCollectors()
        {
            var settings = Settings;
            settings.ValidateForStartup();
            string[] required = { RotationResourceAudit.LoadingPrefabPath, Root + "Scenes/SampleScene.unity", Root + "Config/Json" };
            foreach (string path in required)
                if (string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path)))
                    throw new InvalidOperationException("Template asset is missing; run Bootstrap migration: " + path);
            var setting = Y.AssetBundleCollectorSettingData.Setting;
            if (Y.AssetBundleCollectorSettingData.IsDirty || EditorUtility.IsDirty(setting))
                throw new InvalidOperationException("Save or discard pending collector edits before configuring template collectors.");
            string before = EditorJsonUtility.ToJson(setting);
            try
            {
                var package = YooAssetCollectorService.ReplaceManagedGroups(new YooAssetCollectorPackageRequest
                {
                    PackageName = settings.PackageName, ManagedDescription = Marker,
                    EnableAddressable = true, SupportExtensionless = true,
                    AutoCollectShaders = true, IgnoreRuleName = "NormalIgnoreRule"
                });
                Add(package, "Config", "Config/Json", nameof(TemplateConfigJsonFilterRule), "config");
                Add(package, "Scenes", "Scenes", "CollectScene", "scene");
                Add(package, "Audio", "Audio", "CollectAll", "audio", "PackDirectory");
                Add(package, "UI", "UIPrefab", nameof(RotationPrefabFilter), "ui");
                foreach (string folder in new[] { "UI", "Fonts", "Spine", "Effects", "Eff", "Input" })
                {
                    string collectPath = folder == "Fonts" ? "Assets/YooAssets/Fonts" : Root + folder;
                    if (AssetDatabase.IsValidFolder(collectPath)) Add(package, folder + "Assets", collectPath,
                        folder == "UI" ? nameof(RotationUiAssetFilter)
                            : folder == "Fonts" ? nameof(MiniGameKitFontDependencyFilterRule) : "CollectAll",
                        folder.ToLowerInvariant(), collectorType: folder == "Fonts"
                            ? Y.ECollectorType.DependAssetCollector : Y.ECollectorType.MainAssetCollector);
                }
                ValidateAddresses();
                EditorUtility.SetDirty(setting);
                AssetDatabase.SaveAssetIfDirty(setting);
            }
            catch
            {
                EditorJsonUtility.FromJsonOverwrite(before, setting);
                EditorUtility.SetDirty(setting);
                AssetDatabase.SaveAssetIfDirty(setting);
                throw;
            }
        }

        private static void Add(Y.AssetBundleCollectorPackage package, string group, string path, string filter, string tags,
            string packRule = "PackSeparately", Y.ECollectorType collectorType = Y.ECollectorType.MainAssetCollector)
        {
            YooAssetCollectorService.AddGroup(package, group, new Y.AssetBundleCollector
            {
                CollectPath = path.StartsWith("Assets/", StringComparison.Ordinal) ? path : Root + path,
                // Shared fonts are loaded through prefab references, not package-relative addresses.
                CollectorType = collectorType,
                AddressRuleName = nameof(TemplateAddressRule), PackRuleName = packRule,
                FilterRuleName = filter, AssetTags = tags
            });
        }

        public static int ValidateAddresses()
        {
            global::Rotation.LevelEditor.RotationLevelEditorStorage.ValidateSaved();
            RotationBattleSetup.Validate();
            RotationSettlementSetup.Validate();
            RotationAudioSetup.Validate();
            var result = Y.AssetBundleCollectorSettingData.Setting.BeginCollect(Settings.PackageName, false, true);
            RotationBuildPolicy.ValidateDependencies(result.CollectAssets.Select(asset => asset.AssetInfo.AssetPath));
            RotationResourceAudit.ValidateNoRemoteStartupLoading(result.CollectAssets.Select(asset => asset.AssetInfo.AssetPath));
            return YooAssetAddressValidator.Validate(Settings.PackageName,
                result.CollectAssets.Select(asset => asset.Address),
                RotationResourceAudit.GetRequiredAddresses(RotationBuildPolicy.ExcludesLogin));
        }

        public static Y.BuildResult Build(BuildTarget target, string version, bool copyBuiltIn)
        {
            ValidateBuildInputs(version);
            using (RotationBuildPolicy.BeginBuild(target))
            {
                if (target == BuildTarget.WebGL)
                    MiniGameKit.EditorTools.WechatMiniGameAssetOptimizer.OptimizeAssetsForWebGL(false);
                RotationResourceAudit.ValidateForBuild();
                ConfigureCollectors();
                var parameters = new Y.ScriptableBuildParameters
                {
                    BuildOutputRoot = RotationBuildPolicy.OutputRoot,
                    BuildinFileRoot = Y.AssetBundleBuilderHelper.GetStreamingAssetsRoot(),
                    BuildPipeline = Y.EBuildPipeline.ScriptableBuildPipeline.ToString(),
                    BuildBundleType = (int)global::YooAsset.EBuildBundleType.AssetBundle,
                    BuildTarget = target,
                    PackageName = Settings.PackageName,
                    PackageVersion = version,
                    EnableSharePackRule = true,
                    VerifyBuildingResult = true,
                    FileNameStyle = global::YooAsset.EFileNameStyle.HashName,
                    BuildinFileCopyOption = copyBuiltIn ? Y.EBuildinFileCopyOption.ClearAndCopyAll : Y.EBuildinFileCopyOption.None,
                    BuildinFileCopyParams = string.Empty,
                    CompressOption = Y.ECompressOption.LZ4,
                    UseAssetDependencyDB = true,
                    BuiltinShadersBundleName = "minigamekit_unityshaders.bundle"
                };
                Y.BuildResult result = YooAssetBuildService.Execute(parameters, new Y.ScriptableBuildPipeline(), true);
                if (result.Success)
                {
                    RotationBuildPolicy.ValidateManifest(result.OutputPackageDirectory, Settings.PackageName, version);
                    if (copyBuiltIn) RotationBuildPolicy.StampBuiltIn(Settings.PackageName);
                }
                return result;
            }
        }

        private static void ValidateBuildInputs(string version)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Save or discard dirty scenes before building.");
            if (string.IsNullOrWhiteSpace(version) || version.Any(c => !((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || char.IsDigit(c) || c == '-' || c == '_' || c == '.'))
                || version == "." || version == "..") throw new ArgumentException("Invalid package version.", nameof(version));
        }

        public static YooAssetBuildCandidate BuildCandidate(YooAssetRemoteBuildRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            string version = string.IsNullOrWhiteSpace(request.PackageVersion) ? DateTime.UtcNow.ToString("yyyy-MM-dd-HHmmss") : request.PackageVersion.Trim();
            ValidateBuildInputs(version);
            RotationBuildPolicy.ValidateSymbols(BuildTarget.WebGL);
            var timings = new System.Collections.Generic.List<BuildStageTiming>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (request.ForcePreparation)
            {
                MiniGameKit.EditorTools.WechatMiniGameAssetOptimizer.OptimizeAssetsForWebGL(true);
                RotationAtlasSetup.Rebuild();
                timings.Add(new BuildStageTiming { Stage = "完整资源准备", Seconds = clock.Elapsed.TotalSeconds });
                clock.Restart();
            }
            var result = Build(BuildTarget.WebGL, version, false);
            if (!result.Success)
                throw new InvalidOperationException("YooAsset candidate build failed: " + result.ErrorInfo);
            timings.Add(new BuildStageTiming { Stage = "资源构建与校验", Seconds = clock.Elapsed.TotalSeconds });
            clock.Restart();
            string baseline = request.BaselineManifestPath;
            if (string.IsNullOrEmpty(baseline) && !string.IsNullOrWhiteSpace(request.BaselineVersion))
                baseline = Path.Combine(RotationBuildPolicy.OutputRoot, "WebGL", Settings.PackageName,
                    request.BaselineVersion, Settings.PackageName + "_" + request.BaselineVersion + ".json");
            var publishSettings = MiniGameKitYooAssetPublishSettings.instance;
            if (publishSettings.MaximumBundleBytes <= 0 || publishSettings.MaximumConfigBytes <= 0)
                throw new InvalidOperationException("Configure positive bundle budgets in Release Center.");
            string diff = YooAssetBuildAnalysis.Write(Path.Combine(result.OutputPackageDirectory, Settings.PackageName + "_" + version + ".json"),
                baseline, request.ExpectedScopes, publishSettings.MaximumBundleBytes, publishSettings.MaximumConfigBytes);
            timings.Add(new BuildStageTiming { Stage = "增量差异分析", Seconds = clock.Elapsed.TotalSeconds });
            var candidate = YooAssetCandidateService.Collect(new YooAssetCandidateRequest
            {
                PackageName = Settings.PackageName, PackageVersion = version, BaselineVersion = request.BaselineVersion,
                BuildTarget = BuildTarget.WebGL.ToString(), AllowedOutputRoot = RotationBuildPolicy.OutputRoot,
                OutputDirectory = result.OutputPackageDirectory,
                Timings = timings.ToArray()
            });
            candidate.ClientVersion = Settings.ClientVersion;
            candidate.DiffReportPath = diff;
            return candidate;
        }
    }

}
