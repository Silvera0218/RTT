using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Rotation.Telemetry;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace MiniGameKit.Template.Editor
{
    internal static class RotationCaohuaSdkExport
    {
        private const string SettingsPath = "Assets/Resources/Config/RotationTelemetryGatewaySettings.asset";
        private const string SourcePath = "Assets/CH_WX_SDK/sdk";
        private const string BootstrapPath = "Assets/Template/Rotation/WechatSdk/rotation-caohua.js";
        private const string Bootstrap = "rotation-caohua.js";
        private const string Import = "import './rotation-caohua.js';";
        private static readonly string[] VendorFiles =
        { "chSDK.js", "chMD5.js", "index.js", "index.d.ts", "YiDunProtector-weapp-wechat-2.1.1.js" };

        [MenuItem("MiniGameKit/Rotation/Telemetry/Select SDK Settings")]
        public static void SelectSettings()
        {
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<RotationTelemetryGatewaySettings>(SettingsPath);
            if (Selection.activeObject == null) throw new InvalidOperationException("Missing " + SettingsPath);
            EditorGUIUtility.PingObject(Selection.activeObject);
        }

        [MenuItem("MiniGameKit/Rotation/Telemetry/Validate SDK Settings")]
        public static void Validate()
        {
            var settings = AssetDatabase.LoadAssetAtPath<RotationTelemetryGatewaySettings>(SettingsPath);
            if (settings == null) throw new BuildFailedException("Missing " + SettingsPath);
            if (!settings.TryValidateSdk(out string error)) throw new BuildFailedException(error);
            if (settings.SdkEnabled)
            {
                foreach (string file in VendorFiles) RequireFile(Path.Combine(SourcePath, file));
                RequireFile(BootstrapPath);
                RequireFile("Assets/CH_WX_SDK/CHGameManager.cs");
                RequireFile("Assets/CH_WX_SDK/CHResult.cs");
                RequireFile("Assets/CH_WX_SDK/Plugins/CH-Call-JS.jslib");
            }
            Debug.Log("[Rotation.Caohua] SDK " + (settings.SdkEnabled ? "configuration valid; device acceptance pending." : "disabled."));
        }

        public static void PatchOutput(string outputDirectory)
        {
            Validate();
            var settings = AssetDatabase.LoadAssetAtPath<RotationTelemetryGatewaySettings>(SettingsPath);
            string root = Path.Combine(outputDirectory, "minigame");
            string gamePath = Path.Combine(root, "game.js");
            string source = File.ReadAllText(gamePath);
            // Remove our old import when reusing an output folder with the SDK disabled.
            source = Regex.Replace(source, @"(?m)^import './rotation-caohua\.js';\r?\n?", string.Empty);
            if (settings.SdkEnabled)
            {
                Match adapter = Regex.Match(source, @"(?m)^import\s+['""]./weapp-adapter(?:\.js)?['""];?[^\r\n]*");
                if (!adapter.Success) throw new BuildFailedException("WeChat game.js is missing weapp-adapter; SDK export stopped.");
                string plugins = Path.Combine(root, "plugins");
                Directory.CreateDirectory(plugins);
                foreach (string file in VendorFiles) File.Copy(Path.Combine(SourcePath, file), Path.Combine(plugins, file), true);
                File.Copy(BootstrapPath, Path.Combine(root, Bootstrap), true);
                string newline = source.Contains("\r\n") ? "\r\n" : "\n";
                source = source.Insert(adapter.Index + adapter.Length, newline + Import);
            }
            File.WriteAllText(gamePath, source, new UTF8Encoding(false));
        }

        private static void RequireFile(string path)
        { if (!File.Exists(path)) throw new BuildFailedException("Missing SDK file: " + path); }
    }
}
