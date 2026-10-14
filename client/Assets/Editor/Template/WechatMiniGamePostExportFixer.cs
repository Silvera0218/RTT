using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MiniGameKit.EditorTools
{
    /// <summary>
    /// 微信小游戏导出后处理：本地调试时把首包 data-package 塞进 minigame 目录并改用分包加载，
    /// 免去每次都要上传真实 CDN 才能预览的麻烦。上线仍需真实 HTTPS CDN 承载超包体资源。
    /// （已去掉原屎壳郎项目里的帧同步 lockStepOptions 注入——单机模板不需要。）
    /// </summary>
    public sealed class WechatMiniGamePostExportFixer
    {
        private const string GeneratedDiMiniGamePath = "Builds/DiMiniGame/minigame";
        private const string GeneratedDiWebglPath = "Builds/DiMiniGame/webgl";

        // Manual-only compatibility tool. The shared release workflow owns automatic export processing.

        [MenuItem("微信小游戏/修复首包资源分包加载(本地调试)")]
        public static void PatchLocalDataPackageMenu()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, ".."));
            PatchLocalDataPackage(
                Path.Combine(projectRoot, GeneratedDiMiniGamePath),
                Path.Combine(projectRoot, GeneratedDiWebglPath),
                true);
        }

        public static bool PatchLocalDataPackage(string miniGameDir, string webglDir, bool logWhenMissing)
        {
            if (string.IsNullOrEmpty(miniGameDir) || !Directory.Exists(miniGameDir))
            {
                if (logWhenMissing)
                {
                    Debug.LogWarning("WeChat minigame directory not found: " + miniGameDir);
                }

                return false;
            }

            if (string.IsNullOrEmpty(webglDir) || !Directory.Exists(webglDir))
            {
                if (logWhenMissing)
                {
                    Debug.LogWarning("WeChat WebGL directory not found: " + webglDir);
                }

                return false;
            }

            string dataPackageDir = Path.Combine(miniGameDir, "data-package");
            Directory.CreateDirectory(dataPackageDir);

            string dataFilePath = FindLatestDataPackageFile(webglDir);
            if (string.IsNullOrEmpty(dataFilePath))
            {
                if (logWhenMissing)
                {
                    Debug.LogWarning("WeChat WebGL data package not found under: " + webglDir);
                }

                return false;
            }

            string gameJsPath = Path.Combine(miniGameDir, "game.js");
            bool patchedGameJs = false;
            if (File.Exists(gameJsPath))
            {
                string gameJs = File.ReadAllText(gameJsPath);
                string patched = gameJs.Replace("loadDataPackageFromSubpackage: false", "loadDataPackageFromSubpackage: true");
                if (patched != gameJs)
                {
                    File.WriteAllText(gameJsPath, patched);
                    patchedGameJs = true;
                }
            }
            else if (logWhenMissing)
            {
                Debug.LogWarning("WeChat minigame game.js not found: " + gameJsPath);
            }

            string targetDataPath = Path.Combine(dataPackageDir, Path.GetFileName(dataFilePath));
            bool copiedDataPackage = !File.Exists(targetDataPath) ||
                File.GetLastWriteTimeUtc(targetDataPath) < File.GetLastWriteTimeUtc(dataFilePath) ||
                new FileInfo(targetDataPath).Length != new FileInfo(dataFilePath).Length;
            if (copiedDataPackage)
            {
                File.Copy(dataFilePath, targetDataPath, true);
            }

            if (!patchedGameJs && !copiedDataPackage)
            {
                return true;
            }

            long dataSize = new FileInfo(targetDataPath).Length;
            Debug.LogWarning(
                "Patched WeChat local data-package loading for development. " +
                "The copied data package is " + dataSize + " bytes; upload/preview may still require a real HTTPS CDN if it exceeds WeChat package limits.");
            return true;
        }

        private static string FindLatestDataPackageFile(string webglDir)
        {
            string[] brFiles = Directory.GetFiles(webglDir, "*.webgl.data.unityweb.bin.br", SearchOption.TopDirectoryOnly);
            if (brFiles.Length > 0)
            {
                return FindNewestFile(brFiles);
            }

            string[] txtFiles = Directory.GetFiles(webglDir, "*.webgl.data.unityweb.bin.txt", SearchOption.TopDirectoryOnly);
            return txtFiles.Length > 0 ? FindNewestFile(txtFiles) : null;
        }

        private static string FindNewestFile(string[] files)
        {
            string newest = files[0];
            DateTime newestTime = File.GetLastWriteTimeUtc(newest);
            for (int i = 1; i < files.Length; i++)
            {
                DateTime candidateTime = File.GetLastWriteTimeUtc(files[i]);
                if (candidateTime > newestTime)
                {
                    newest = files[i];
                    newestTime = candidateTime;
                }
            }

            return newest;
        }
    }
}
