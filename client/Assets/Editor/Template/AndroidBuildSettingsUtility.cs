using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MiniGameKit.Editor
{
    public static class AndroidBuildSettingsUtility
    {
        private const string InitialAndroidPackageName = "com.example.minigamekit";

        [MenuItem("MiniGameKit/Fix Android Build Settings")]
        public static void FixAndroidBuildSettings()
        {
            PlayerSettings.Android.forceInternetPermission = true;
            Debug.Log("[MiniGameKitBuild] Android INTERNET permission enabled. Package name and orientation preserved.");
        }

        /// <summary>Rejects the template identifier before any Android build work; never changes project identity.</summary>
        public static void ValidateForBuild(BuildTarget target)
        {
            if (target != BuildTarget.Android)
                return;

            string identifier = PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android);
            if (!string.IsNullOrWhiteSpace(identifier)
                && !string.Equals(identifier.Trim(), InitialAndroidPackageName, StringComparison.OrdinalIgnoreCase))
                return;

            string message = "Android 包名仍为模板初始值或为空。请先在 Project Settings > Player > Android > "
                + "Other Settings > Identification > Package Name 中设置自己的包名，然后重新打包。"
                + "\n模板初始包名：" + InitialAndroidPackageName;
            if (!UnityEngine.Application.isBatchMode)
                EditorUtility.DisplayDialog("请修改 Android 包名", message, "确定");
            throw new BuildFailedException(message);
        }
    }

    /// <summary>Covers Unity Build Settings and scripted BuildPipeline builds, including batchmode.</summary>
    public sealed class TemplateAndroidBuildPreprocessor : IPreprocessBuildWithReport
    {
        public int callbackOrder => -20000;

        public void OnPreprocessBuild(BuildReport report)
        {
            AndroidBuildSettingsUtility.ValidateForBuild(report.summary.platform);
        }
    }
}
