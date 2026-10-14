using System;
using UnityEditor;
using UnityEngine;
using MiniGameKit.Template.Editor;
using MiniGameKit.Editor.YooAsset.Publish;
namespace MiniGameKit.EditorTools
{
    public static class YooAssetCdnBuildUtility
    {
        [MenuItem("MiniGameKit/YooAsset/Validate Remote Split")]
        public static void ValidateRemoteSplit()
        {
            TemplateYooAssetBuild.ConfigureCollectors();
            Debug.Log("Template package addresses validated.");
        }
        [MenuItem("MiniGameKit/YooAsset/Build WebGL Remote Package")]
        public static void BuildWebGlRemotePackage()
        {
            var result = TemplateYooAssetBuild.BuildCandidate(new YooAssetRemoteBuildRequest
            { PackageVersion = DateTime.UtcNow.ToString("yyyy-MM-dd-HHmmss") });
            Debug.Log("Template candidate: " + result.OutputDirectory);
        }
    }
}
