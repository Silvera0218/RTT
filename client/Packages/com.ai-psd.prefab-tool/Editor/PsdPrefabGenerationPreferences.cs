using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace AiPsd.PrefabTool.Editor
{
    internal static class PsdPrefabGenerationPreferences
    {
        private const string KeyPrefix = "AiPsd.PrefabTool.Generation.";
        private const string SpriteRootKey = "SpriteRootFolder";
        private const string OutputFolderKey = "OutputFolder";
        private const string UnknownAsContainerKey = "GenerateUnknownAsContainer";

        public static void Load(PsdPrefabGenerationOptions options)
        {
            if (options == null)
            {
                return;
            }

            options.spriteRootFolder = NormalizeAssetFolderPath(
                EditorPrefs.GetString(ProjectKey(SpriteRootKey), options.spriteRootFolder),
                options.spriteRootFolder);
            options.outputFolder = NormalizeAssetFolderPath(
                EditorPrefs.GetString(ProjectKey(OutputFolderKey), options.outputFolder),
                options.outputFolder);
            options.generateUnknownAsContainer = EditorPrefs.GetBool(ProjectKey(UnknownAsContainerKey), options.generateUnknownAsContainer);
        }

        public static void Save(PsdPrefabGenerationOptions options)
        {
            if (options == null)
            {
                return;
            }

            SaveSpriteRootFolder(options.spriteRootFolder);
            SaveOutputFolder(options.outputFolder);
            SaveGenerateUnknownAsContainer(options.generateUnknownAsContainer);
        }

        public static void SaveSpriteRootFolder(string folder)
        {
            EditorPrefs.SetString(ProjectKey(SpriteRootKey), NormalizeAssetFolderPath(folder, PsdPrefabGenerationOptions.DefaultSpriteRootFolder));
        }

        public static void SaveOutputFolder(string folder)
        {
            EditorPrefs.SetString(ProjectKey(OutputFolderKey), NormalizeAssetFolderPath(folder, PsdPrefabGenerationOptions.DefaultOutputFolder));
        }

        public static void SaveGenerateUnknownAsContainer(bool value)
        {
            EditorPrefs.SetBool(ProjectKey(UnknownAsContainerKey), value);
        }

        public static string NormalizeAssetFolderPath(string folder, string fallback)
        {
            string normalized = PsdJsonImporter.NormalizeAssetPath(folder ?? string.Empty).Trim();
            if (Path.IsPathRooted(normalized))
            {
                normalized = PsdJsonImporter.AbsolutePathToAssetPath(normalized);
            }

            normalized = PsdJsonImporter.NormalizeAssetPath(normalized).Trim().TrimEnd('/');
            if (PsdJsonImporter.IsAssetPathInsideProject(normalized))
            {
                return normalized;
            }

            return PsdJsonImporter.NormalizeAssetPath(fallback ?? "Assets").TrimEnd('/');
        }

        public static string NormalizeAssetPathOrEmpty(string assetPath)
        {
            string normalized = PsdJsonImporter.NormalizeAssetPath(assetPath ?? string.Empty).Trim();
            if (Path.IsPathRooted(normalized))
            {
                normalized = PsdJsonImporter.AbsolutePathToAssetPath(normalized);
            }

            normalized = PsdJsonImporter.NormalizeAssetPath(normalized).Trim();
            return PsdJsonImporter.IsAssetPathInsideProject(normalized) ? normalized : string.Empty;
        }

        private static string ProjectKey(string suffix)
        {
            return KeyPrefix + GetProjectHash() + "." + suffix;
        }

        private static string GetProjectHash()
        {
            string projectRoot = Path.GetFullPath(Path.GetDirectoryName(Application.dataPath) ?? Application.dataPath).ToLowerInvariant();
            using (SHA1 sha1 = SHA1.Create())
            {
                byte[] hash = sha1.ComputeHash(Encoding.UTF8.GetBytes(projectRoot));
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    builder.Append(hash[i].ToString("x2"));
                }

                return builder.ToString();
            }
        }
    }
}
