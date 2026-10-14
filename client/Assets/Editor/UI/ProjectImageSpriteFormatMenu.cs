#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MiniGameKit.Editor.UI
{
    internal static class ProjectImageSpriteFormatMenu
    {
        private const string MenuPath = "Assets/GrayUITool/批量设置图片格式为 Sprite";
        private const string DialogTitle = "批量设置图片格式为 Sprite";
        private const int MenuPriority = 2001;

        [MenuItem(MenuPath, false, MenuPriority)]
        private static void SetSelectedImagesToSprite()
        {
            List<string> imagePaths = CollectSelectedImagePaths();
            if (imagePaths.Count == 0)
            {
                EditorUtility.DisplayDialog(DialogTitle, "不存在可处理图片。", "确定");
                return;
            }

            if (!EditorUtility.DisplayDialog(
                    DialogTitle,
                    $"仅处理 {UiEditorPathPolicy.UiImageRoot} 下的图片。\n\n即将扫描：{imagePaths.Count} 张\n是否继续？",
                    "设置为 Sprite",
                    "取消"))
            {
                return;
            }

            int changedCount = 0;
            int skippedCount = 0;
            bool canceled = false;

            try
            {
                AssetDatabase.StartAssetEditing();
                for (int i = 0; i < imagePaths.Count; i++)
                {
                    string assetPath = imagePaths[i];
                    if (EditorUtility.DisplayCancelableProgressBar(
                            DialogTitle,
                            assetPath,
                            imagePaths.Count > 0 ? i / (float)imagePaths.Count : 1f))
                    {
                        canceled = true;
                        break;
                    }

                    TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                    if (importer == null)
                    {
                        skippedCount++;
                        continue;
                    }

                    if (importer.textureType == TextureImporterType.Sprite)
                    {
                        skippedCount++;
                        continue;
                    }

                    importer.textureType = TextureImporterType.Sprite;
                    if (AssetDatabase.WriteImportSettingsIfDirty(assetPath))
                    {
                        changedCount++;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                EditorUtility.ClearProgressBar();
            }

            if (changedCount > 0)
            {
                AssetDatabase.Refresh();
            }

            string suffix = canceled ? "\n\n已取消，以上为已处理结果。" : string.Empty;
            EditorUtility.DisplayDialog(
                DialogTitle,
                "扫描图片数：" + imagePaths.Count +
                "\n修改图片数：" + changedCount +
                "\n跳过图片数：" + skippedCount +
                suffix,
                "确定");
        }

        [MenuItem(MenuPath, true)]
        private static bool ValidateSetSelectedImagesToSprite()
        {
            return HasValidSelectionCandidate();
        }

        private static List<string> CollectSelectedImagePaths()
        {
            string[] selectedGuids = Selection.assetGUIDs;
            if (selectedGuids == null || selectedGuids.Length == 0)
            {
                return new List<string>();
            }

            var paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (string guid in selectedGuids)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrWhiteSpace(assetPath))
                {
                    continue;
                }

                if (AssetDatabase.IsValidFolder(assetPath))
                {
                    if (!UiEditorPathPolicy.IsAllowedUiImagePath(assetPath))
                    {
                        continue;
                    }

                    foreach (string textureGuid in AssetDatabase.FindAssets("t:Texture2D", new[] { assetPath }))
                    {
                        string texturePath = AssetDatabase.GUIDToAssetPath(textureGuid);
                        AddTexturePath(paths, texturePath);
                    }
                }
                else
                {
                    AddTexturePath(paths, assetPath);
                }
            }

            return paths.OrderBy(path => path, StringComparer.Ordinal).ToList();
        }

        private static void AddTexturePath(HashSet<string> paths, string assetPath)
        {
            if (!UiEditorPathPolicy.IsAllowedUiImagePath(assetPath))
            {
                return;
            }

            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                paths.Add(assetPath);
            }
        }

        private static bool HasValidSelectionCandidate()
        {
            string[] selectedGuids = Selection.assetGUIDs;
            if (selectedGuids == null || selectedGuids.Length == 0)
            {
                return false;
            }

            foreach (string guid in selectedGuids)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrWhiteSpace(assetPath))
                {
                    continue;
                }

                if (AssetDatabase.IsValidFolder(assetPath))
                {
                    if (UiEditorPathPolicy.IsAllowedUiImagePath(assetPath))
                    {
                        return true;
                    }

                    continue;
                }

                if (UiEditorPathPolicy.IsAllowedUiImagePath(assetPath)
                    && AssetImporter.GetAtPath(assetPath) is TextureImporter)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
#endif
