using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor.Build;

namespace MiniGameKit.Template.Editor
{
    public static class RotationWechatAudioExport
    {
        private const string Source = "Assets/Template/Rotation/WechatSdk/rotation-audio-recovery.js";
        private const string Import = "import './rotation-audio-recovery.js';";

        public static void PatchOutput(string outputDirectory)
        {
            string root = Path.Combine(outputDirectory, "minigame");
            string gamePath = Path.Combine(root, "game.js");
            string storePath = Path.Combine(root, "unity-sdk", "audio", "store.js");
            if (!File.Exists(Source) || !File.Exists(gamePath) || !File.Exists(storePath)
                || !File.ReadAllText(storePath).Contains("export const WEBAudio"))
                throw new BuildFailedException("Rotation audio recovery requires its source and the pinned WeChat audio store. Export again after checking SDK compatibility.");
            string source = File.ReadAllText(gamePath);
            source = Regex.Replace(source, @"(?m)^import './rotation-audio-recovery\.js';\r?\n?", string.Empty);
            Match sdk = Regex.Match(source, @"(?m)^import\s+['""]./unity-sdk/index(?:\.js)?['""];?[^\r\n]*");
            if (!sdk.Success) throw new BuildFailedException("WeChat game.js has no unity-sdk import; audio recovery cannot be installed.");
            string newline = source.Contains("\r\n") ? "\r\n" : "\n";
            source = source.Insert(sdk.Index + sdk.Length, newline + Import);
            File.Copy(Source, Path.Combine(root, "rotation-audio-recovery.js"), true);
            File.WriteAllText(gamePath, source, new UTF8Encoding(false));
        }
    }
}
