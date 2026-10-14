using System;
using System.IO;
using AiPsd.PrefabTool.Runtime;
using UnityEditor;
using UnityEngine;

namespace AiPsd.PrefabTool.Editor
{
    internal static class PsdJsonImporter
    {
        public static PsdUiDocument LoadDocument(string assetPath)
        {
            if (string.IsNullOrWhiteSpace(assetPath))
            {
                throw new ArgumentException("JSON asset path is empty.");
            }

            string absolutePath = AssetPathToAbsolutePath(assetPath);
            if (!File.Exists(absolutePath))
            {
                throw new FileNotFoundException("PSD JSON file was not found.", absolutePath);
            }

            string json = File.ReadAllText(absolutePath);
            PsdUiDocument document;
            try
            {
                document = JsonUtility.FromJson<PsdUiDocument>(json);
            }
            catch (ArgumentException exception)
            {
                throw new InvalidDataException($"Unable to parse PSD JSON '{assetPath}'. Please check that the file is valid JSON. {exception.Message}", exception);
            }

            if (document == null)
            {
                throw new InvalidDataException($"Unable to parse PSD JSON '{assetPath}'.");
            }

            if (document.canvas == null || document.canvas.width <= 0 || document.canvas.height <= 0)
            {
                throw new InvalidDataException("PSD JSON canvas size is invalid.");
            }

            if (document.assets == null)
            {
                document.assets = new System.Collections.Generic.List<PsdUiAsset>();
            }

            ApplyLegacyOpacityDefaults(document, json);
            return document;
        }

        private static void ApplyLegacyOpacityDefaults(PsdUiDocument document, string json)
        {
            if (document.assets == null || string.IsNullOrEmpty(json))
            {
                return;
            }

            if (json.IndexOf("\"opacity\"", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return;
            }

            foreach (PsdUiAsset asset in document.assets)
            {
                if (asset != null)
                {
                    asset.opacity = 1f;
                }
            }
        }

        public static void SaveDocument(string assetPath, PsdUiDocument document)
        {
            if (string.IsNullOrWhiteSpace(assetPath))
            {
                throw new ArgumentException("JSON asset path is empty.");
            }

            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            string absolutePath = AssetPathToAbsolutePath(assetPath);
            string json = JsonUtility.ToJson(document, true);
            File.WriteAllText(absolutePath, json);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        }

        public static string AssetPathToAbsolutePath(string assetPath)
        {
            string projectRoot = Path.GetDirectoryName(Application.dataPath);
            return Path.GetFullPath(Path.Combine(projectRoot ?? string.Empty, assetPath));
        }

        public static string AbsolutePathToAssetPath(string absolutePath)
        {
            if (string.IsNullOrWhiteSpace(absolutePath))
            {
                return string.Empty;
            }

            string projectRoot = Path.GetFullPath(Path.GetDirectoryName(Application.dataPath) ?? string.Empty);
            string fullPath = Path.GetFullPath(absolutePath);
            if (!fullPath.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }

            string relative = fullPath.Substring(projectRoot.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return NormalizeAssetPath(relative);
        }

        public static string NormalizeAssetPath(string path)
        {
            return string.IsNullOrEmpty(path) ? string.Empty : path.Replace('\\', '/');
        }

        public static bool IsAssetPathInsideProject(string assetPath)
        {
            return !string.IsNullOrWhiteSpace(assetPath)
                && (string.Equals(assetPath, "Assets", StringComparison.OrdinalIgnoreCase)
                    || assetPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase));
        }

        public static void PingAsset(string assetPath)
        {
            UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(assetPath);
            if (asset != null)
            {
                EditorGUIUtility.PingObject(asset);
                Selection.activeObject = asset;
            }
        }
    }
}
