using System;
using System.Linq;
using UnityEditor;
using YooAssetEditor = global::YooAsset.Editor;

namespace MiniGameKit.Editor.YooAsset
{
    /// <summary>Explicit package ownership and collection flags supplied by a project's preset.</summary>
    public sealed class YooAssetCollectorPackageRequest
    {
        public string PackageName;
        public string ManagedDescription;
        public bool EnableAddressable;
        public bool SupportExtensionless;
        public bool LocationToLower;
        public bool IncludeAssetGUID;
        public bool AutoCollectShaders;
        public string IgnoreRuleName;
    }

    /// <summary>Applies collector definitions without editor-window dirty notifications. The caller owns validation, transaction and saving the setting asset.</summary>
    public static class YooAssetCollectorService
    {
        /// <summary>Creates a package or replaces its groups only when its ownership marker matches.</summary>
        public static YooAssetEditor.AssetBundleCollectorPackage ReplaceManagedGroups(
            YooAssetCollectorPackageRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (string.IsNullOrWhiteSpace(request.PackageName) || string.IsNullOrWhiteSpace(request.ManagedDescription))
                throw new ArgumentException("A package name and ownership marker are required.", nameof(request));

            var matching = YooAssetEditor.AssetBundleCollectorSettingData.Setting.Packages
                .Where(item => item.PackageName == request.PackageName).ToArray();
            if (matching.Length > 1)
                throw new InvalidOperationException($"Multiple YooAsset packages are named '{request.PackageName}'.");
            var package = matching.Length == 0
                ? new YooAssetEditor.AssetBundleCollectorPackage { PackageName = request.PackageName }
                : matching[0];
            if (matching.Length != 0 && !string.Equals(package.PackageDesc, request.ManagedDescription, StringComparison.Ordinal))
                throw new InvalidOperationException($"YooAsset package '{request.PackageName}' has a different ownership marker.");
            if (matching.Length == 0)
                YooAssetEditor.AssetBundleCollectorSettingData.Setting.Packages.Add(package);
            package.Groups.Clear();

            package.PackageDesc = request.ManagedDescription;
            package.EnableAddressable = request.EnableAddressable;
            package.SupportExtensionless = request.SupportExtensionless;
            package.LocationToLower = request.LocationToLower;
            package.IncludeAssetGUID = request.IncludeAssetGUID;
            package.AutoCollectShaders = request.AutoCollectShaders;
            package.IgnoreRuleName = request.IgnoreRuleName;
            return package;
        }

        /// <summary>Appends a group and resolves the provided collectors in order.</summary>
        public static YooAssetEditor.AssetBundleCollectorGroup AddGroup(
            YooAssetEditor.AssetBundleCollectorPackage package, string name,
            params YooAssetEditor.AssetBundleCollector[] collectors)
        {
            if (package == null) throw new ArgumentNullException(nameof(package));
            var group = new YooAssetEditor.AssetBundleCollectorGroup { GroupName = name };
            package.Groups.Add(group);
            foreach (var collector in collectors) AddCollector(group, collector);
            return group;
        }

        /// <summary>Resolves the current asset GUID and appends the caller's explicit collector definition.</summary>
        public static void AddCollector(YooAssetEditor.AssetBundleCollectorGroup group,
            YooAssetEditor.AssetBundleCollector collector)
        {
            if (collector == null) throw new ArgumentNullException(nameof(collector));
            string guid = AssetDatabase.AssetPathToGUID(collector.CollectPath);
            if (string.IsNullOrEmpty(guid))
                throw new InvalidOperationException("YooAsset collector path is missing: " + collector.CollectPath);
            collector.CollectorGUID = guid;
            group.Collectors.Add(collector);
        }
    }
}
