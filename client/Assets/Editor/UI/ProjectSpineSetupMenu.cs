#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace MiniGameKit.Editor.UI
{
    /// <summary>Sets up Spine 3.8 exports using the explicitly selected texture alpha workflow.</summary>
    internal static class ProjectSpineSetupMenu
    {
        private const string Title = "一键设置 Spine 参数";
        private const string MenuPath = "Assets/GrayUITool/" + Title;
        private static readonly string[] Platforms = { "Standalone", "Android", "iPhone", "WebGL" };

        [MenuItem(MenuPath, false, 2002)]
        private static void SetupSelectedFolder()
        {
            string folder = SelectedFolder();
            if (folder == null) return;
            string stage = "扫描";
            string backup = null;
            try
            {
                Plan plan = BuildPlan(folder);
                if (plan.Atlases.Count == 0)
                {
                    EditorUtility.DisplayDialog(Title, "选中文件夹及子文件夹中没有 Spine 图集。", "确定");
                    return;
                }
                int workflow = EditorUtility.DisplayDialogComplex(Title,
                    $"文件夹：{folder}（包含子文件夹）\n版本标记修改：{plan.Patches.Count}\n后缀修正：{plan.Moves.Count}\n图集贴图：{plan.Textures.Count}\n\n" +
                    "按美术导出方式选择：非预乘贴图使用 Straight Alpha；已预乘贴图使用 PMA。此操作不转换 PNG 像素。\n" +
                    "同步贴图 Alpha Is Transparency 与关联材质 Straight Alpha Texture；所选目录内专用 SkeletonGraphic 材质也会同步。\n" +
                    "通用参数：Default、sRGB 开、Mipmaps 关、NPOT None、Clamp、Bilinear、Max Size 2048、无压缩，清除平台覆盖。\n\n" +
                    "执行前备份到项目外。本操作不修改骨骼版本标记；特定版本兼容修补使用独立菜单。",
                    "Straight Alpha（非预乘）", "取消", "PMA（已预乘）");
                if (workflow == 1) return;
                plan.StraightAlpha = workflow == 0;

                stage = "备份";
                backup = Backup(plan);
                stage = "修改版本标记与后缀";
                ApplySourceChanges(plan);
                stage = "设置贴图";
                int textureCount = ConfigureTextures(plan);
                stage = "导入骨骼与图集";
                // Configure texture dimensions and alpha workflow before parsing atlas UVs.
                foreach (string atlas in plan.Atlases)
                    AssetDatabase.ImportAsset(plan.FinalPath(atlas), ImportAssetOptions.ForceUpdate);
                foreach (string skeleton in plan.Skeletons)
                    AssetDatabase.ImportAsset(plan.FinalPath(skeleton), ImportAssetOptions.ForceUpdate);

                stage = "设置材质";
                int materialCount = ConfigureMaterials(plan);
                string result = $"Alpha 工作流：{(plan.StraightAlpha ? "Straight Alpha" : "PMA")}\n版本标记修改：{plan.Patches.Count}\n后缀修正：{plan.Moves.Count}\n贴图修改：{textureCount}\n材质修改：{materialCount}\n\n备份：{backup}\n\n请检查 Console、SkeletonData 预览及游戏内 SkeletonGraphic，确认实际导入与播放效果。";
                Debug.Log($"[GrayUITool Spine] {folder}\n{result}");
                EditorUtility.DisplayDialog(Title, result, "确定");
            }
            catch (Exception exception)
            {
                // Backups retain original names and .meta files, including material/importer settings.
                // Unity import can create derived assets: never delete them blindly on a partial failure.
                string recovery = backup == null ? "尚未开始修改资源。" :
                    $"可能已部分完成。恢复时先按 rename-map.txt 将已改名资源及 .meta 改回原名，再将备份中的 Assets 内容复制回项目：\n{backup}";
                Debug.LogError($"[GrayUITool Spine] 文件夹：{folder}；阶段：{stage}\n{exception}\n{recovery}");
                EditorUtility.DisplayDialog(Title + "失败", $"阶段：{stage}\n{exception.Message}\n\n{recovery}", "确定");
            }
        }

        [MenuItem(MenuPath, true)]
        private static bool ValidateSetupSelectedFolder() { return SelectedFolder() != null; }

        private static string SelectedFolder()
        {
            if (Selection.assetGUIDs == null || Selection.assetGUIDs.Length != 1) return null;
            string path = AssetDatabase.GUIDToAssetPath(Selection.assetGUIDs[0]);
            return path.StartsWith("Assets/", StringComparison.Ordinal) && AssetDatabase.IsValidFolder(path)
                ? path : null;
        }

        [MenuItem("Assets/GrayUITool/Spine 3.8/仅修补版本标记 3.8.75 到 3.8.99", false, 2003)]
        private static void PatchSelectedVersionHeaders()
        {
            string folder = SelectedFolder();
            if (folder == null) return;
            Plan plan = BuildPlan(folder, true);
            if (plan.Patches.Count == 0)
            {
                EditorUtility.DisplayDialog(Title, "没有需要修补的 3.8.75 版本标记。", "确定");
                return;
            }
            if (!EditorUtility.DisplayDialog("Spine 特定版本兼容修补",
                $"仅修改 {plan.Patches.Count} 个文件的版本标记：3.8.75 → 3.8.99。\n这不是格式转换，不更改图片导入或文件后缀。请先确认数据兼容性。",
                "备份并修补", "取消")) return;
            string backup = Backup(plan);
            try
            {
                foreach (var patch in plan.Patches)
                {
                    File.WriteAllBytes(plan.FullPath(patch.Key), patch.Value);
                    AssetDatabase.ImportAsset(patch.Key, ImportAssetOptions.ForceUpdate);
                }
                Debug.Log("[GrayUITool Spine] Version headers patched. Backup: " + backup);
            }
            catch
            {
                foreach (var original in plan.Originals)
                {
                    File.WriteAllBytes(plan.FullPath(original.Key), original.Value);
                    AssetDatabase.ImportAsset(original.Key, ImportAssetOptions.ForceUpdate);
                }
                throw;
            }
        }

        [MenuItem("Assets/GrayUITool/Spine 3.8/仅修补版本标记 3.8.75 到 3.8.99", true)]
        private static bool ValidatePatchSelectedVersionHeaders() => SelectedFolder() != null;

        private static Plan BuildPlan(string folder, bool patchVersion = false)
        {
            var plan = new Plan(folder);
            string[] paths = AssetDatabase.FindAssets(string.Empty, new[] { folder })
                .Select(AssetDatabase.GUIDToAssetPath).Where(p => !AssetDatabase.IsValidFolder(p))
                .Distinct().OrderBy(p => p, StringComparer.Ordinal).ToArray();
            foreach (string path in paths)
            {
                if (!path.EndsWith(".atlas", StringComparison.OrdinalIgnoreCase)
                    && !path.EndsWith(".atlas.txt", StringComparison.OrdinalIgnoreCase)) continue;
                plan.Atlases.Add(path);
                plan.BackupPaths.Add(path);
                if (path.EndsWith(".atlas", StringComparison.OrdinalIgnoreCase)) plan.AddMove(path, path + ".txt");
                foreach (string page in SpineSetupUtility.ReadAtlasPages(File.ReadAllText(plan.FullPath(path))))
                {
                    string pageFullPath = SpineSetupUtility.ResolveWithinFolder(plan.FolderFullPath,
                        Path.Combine(Path.GetDirectoryName(path.Substring(folder.Length + 1)), page));
                    string texturePath = folder + "/" + pageFullPath.Substring(plan.FolderFullPath.Length + 1).Replace('\\', '/');
                    if (!(AssetImporter.GetAtPath(texturePath) is TextureImporter))
                        throw new InvalidDataException($"图集 {path} 引用的贴图不存在或未导入：{texturePath}");
                    plan.Textures.Add(texturePath);
                    plan.BackupPaths.Add(texturePath);
                }
            }

            foreach (string path in paths)
            {
                bool binary = path.EndsWith(".skel.bytes", StringComparison.OrdinalIgnoreCase)
                    || path.EndsWith(".skel", StringComparison.OrdinalIgnoreCase);
                bool json = path.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
                if (!binary && !json) continue;
                // Only paired JSON exports are candidates; unrelated game configuration stays untouched.
                if (json && !plan.Atlases.Any(a => AtlasStem(a) == path.Substring(0, path.Length - 5))) continue;
                plan.Skeletons.Add(path);
                plan.BackupPaths.Add(path);
                byte[] original = File.ReadAllBytes(plan.FullPath(path));
                byte[] patched;
                try { patched = patchVersion ? SpineSetupUtility.PatchVersion(original, binary) : null; }
                catch (Exception e) { throw new InvalidDataException("无法读取骨骼文件：" + path, e); }
                if (patched != null)
                {
                    plan.Patches.Add(path, patched);
                    plan.Originals.Add(path, original);
                }
                if (path.EndsWith(".skel", StringComparison.OrdinalIgnoreCase)) plan.AddMove(path, path + ".bytes");
            }

            foreach (string path in MaterialPaths(plan)) plan.BackupPaths.Add(path);
            // Snapshot pre-existing generated assets too, before the Spine importer can update them.
            foreach (string path in paths)
                if (path.EndsWith("_Atlas.asset", StringComparison.Ordinal)
                    || path.EndsWith("_SkeletonData.asset", StringComparison.Ordinal)) plan.BackupPaths.Add(path);
            foreach (string path in plan.BackupPaths)
            {
                plan.FullPath(path);
                if (File.Exists(plan.FullPath(path) + ".meta")) plan.FullPath(path + ".meta");
            }
            return plan;
        }

        private static string AtlasStem(string path)
        {
            return path.Substring(0, path.Length - (path.EndsWith(".atlas.txt", StringComparison.OrdinalIgnoreCase) ? 10 : 6));
        }

        private static string Backup(Plan plan)
        {
            string root = Path.Combine(Path.GetTempPath(), "GrayUITool", "SpineSetup",
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            foreach (string path in plan.BackupPaths)
            {
                string target = SpineSetupUtility.ResolveWithinFolder(root, path);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(plan.FullPath(path), target, false);
                string meta = plan.FullPath(path) + ".meta";
                if (File.Exists(meta)) File.Copy(meta, target + ".meta", false);
            }
            File.WriteAllLines(Path.Combine(root, "rename-map.txt"), plan.Moves.Select(m => m.Key + " -> " + m.Value));
            File.WriteAllText(Path.Combine(root, "README.txt"),
                "GrayUITool Spine backup\nProject: " + Directory.GetParent(Application.dataPath).FullName +
                "\nFolder: " + plan.Folder + "\nVersion marker only: 3.8.75 -> 3.8.99. No format conversion.\n" +
                "To restore: reverse rename-map.txt entries with their .meta first, then copy backed-up Assets into the project.\n" +
                "Generated assets created during import are not included in this backup.\n", Encoding.UTF8);
            return root;
        }

        private static void ApplySourceChanges(Plan plan)
        {
            foreach (var original in plan.Originals)
                if (!File.ReadAllBytes(plan.FullPath(original.Key)).SequenceEqual(original.Value))
                    throw new IOException("扫描后文件已变化，请重新执行：" + original.Key);
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var patch in plan.Patches) File.WriteAllBytes(plan.FullPath(patch.Key), patch.Value);
                foreach (var move in plan.Moves)
                {
                    string error = AssetDatabase.MoveAsset(move.Key, move.Value);
                    if (!string.IsNullOrEmpty(error)) throw new IOException($"改名失败 {move.Key}：{error}");
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
        }

        private static int ConfigureTextures(Plan plan)
        {
            int changed = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string path in plan.Textures)
                {
                    var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (importer == null) throw new InvalidOperationException("贴图导入器不可用：" + path);
                    bool differs = importer.textureType != TextureImporterType.Default || !importer.sRGBTexture
                        || importer.alphaSource != TextureImporterAlphaSource.FromInput || importer.alphaIsTransparency != plan.StraightAlpha
                        || importer.isReadable || importer.mipmapEnabled || importer.npotScale != TextureImporterNPOTScale.None
                        || importer.wrapModeU != TextureWrapMode.Clamp || importer.wrapModeV != TextureWrapMode.Clamp
                        || importer.filterMode != FilterMode.Bilinear || importer.maxTextureSize != 2048
                        || importer.textureCompression != TextureImporterCompression.Uncompressed || importer.crunchedCompression
                        || Platforms.Any(p => importer.GetPlatformTextureSettings(p).overridden);
                    var defaults = importer.GetDefaultPlatformTextureSettings();
                    differs |= defaults.format != TextureImporterFormat.Automatic;
                    if (!differs) continue;
                    Undo.RecordObject(importer, Title);
                    importer.textureType = TextureImporterType.Default;
                    importer.sRGBTexture = true;
                    importer.alphaSource = TextureImporterAlphaSource.FromInput;
                    importer.alphaIsTransparency = plan.StraightAlpha;
                    importer.isReadable = false;
                    importer.mipmapEnabled = false;
                    importer.npotScale = TextureImporterNPOTScale.None;
                    importer.wrapMode = TextureWrapMode.Clamp;
                    importer.filterMode = FilterMode.Bilinear;
                    importer.maxTextureSize = 2048;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.crunchedCompression = false;
                    defaults.maxTextureSize = 2048;
                    defaults.format = TextureImporterFormat.Automatic;
                    defaults.textureCompression = TextureImporterCompression.Uncompressed;
                    defaults.crunchedCompression = false;
                    importer.SetPlatformTextureSettings(defaults);
                    foreach (string platform in Platforms) importer.ClearPlatformTextureSettings(platform);
                    importer.SaveAndReimport();
                    changed++;
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            return changed;
        }

        private static IEnumerable<string> MaterialPaths(Plan plan)
        {
            return AssetDatabase.FindAssets("t:Material", new[] { plan.Folder })
                .Select(AssetDatabase.GUIDToAssetPath).Where(path =>
                {
                    Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                    return material != null && material.shader != null
                        && material.shader.name.StartsWith("Spine/", StringComparison.Ordinal)
                        && material.HasProperty("_MainTex")
                        && (plan.Textures.Contains(AssetDatabase.GetAssetPath(material.GetTexture("_MainTex")))
                            // SkeletonGraphic receives its atlas texture through CanvasRenderer.
                            || material.shader.name.StartsWith("Spine/SkeletonGraphic", StringComparison.Ordinal)
                                && material.GetTexture("_MainTex") == null);
                }).OrderBy(p => p, StringComparer.Ordinal).ToArray();
        }

        private static int ConfigureMaterials(Plan plan)
        {
            int changed = 0;
            foreach (string path in MaterialPaths(plan))
            {
                plan.FullPath(path);
                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!material.HasProperty("_StraightAlphaInput")) continue;
                float straightAlphaInput = plan.StraightAlpha ? 1 : 0;
                if (material.GetFloat("_StraightAlphaInput") == straightAlphaInput
                    && material.IsKeywordEnabled("_STRAIGHT_ALPHA_INPUT") == plan.StraightAlpha) continue;
                Undo.RecordObject(material, Title);
                material.SetFloat("_StraightAlphaInput", straightAlphaInput);
                if (plan.StraightAlpha) material.EnableKeyword("_STRAIGHT_ALPHA_INPUT");
                else material.DisableKeyword("_STRAIGHT_ALPHA_INPUT");
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
                changed++;
            }
            return changed;
        }

        private sealed class Plan
        {
            internal readonly string Folder;
            internal readonly string FolderFullPath;
            internal bool StraightAlpha;
            internal readonly List<string> Atlases = new List<string>();
            internal readonly List<string> Skeletons = new List<string>();
            internal readonly HashSet<string> Textures = new HashSet<string>(StringComparer.Ordinal);
            internal readonly HashSet<string> BackupPaths = new HashSet<string>(StringComparer.Ordinal);
            internal readonly Dictionary<string, byte[]> Patches = new Dictionary<string, byte[]>();
            internal readonly Dictionary<string, byte[]> Originals = new Dictionary<string, byte[]>();
            internal readonly Dictionary<string, string> Moves = new Dictionary<string, string>();

            internal Plan(string folder)
            {
                Folder = folder;
                FolderFullPath = SpineSetupUtility.ResolveWithinFolder(Application.dataPath, folder.Substring("Assets/".Length));
            }

            internal string FullPath(string assetPath)
            {
                if (!assetPath.StartsWith(Folder + "/", StringComparison.Ordinal))
                    throw new InvalidDataException("资源不在选中文件夹中：" + assetPath);
                return SpineSetupUtility.ResolveWithinFolder(FolderFullPath, assetPath.Substring(Folder.Length + 1));
            }

            internal string FinalPath(string path) { return Moves.TryGetValue(path, out string target) ? target : path; }

            internal void AddMove(string path, string target)
            {
                if (File.Exists(FullPath(target)) || File.Exists(FullPath(target) + ".meta"))
                    throw new IOException($"目标已存在，停止处理以避免覆盖：{path} -> {target}");
                Moves.Add(path, target);
            }
        }
    }
}
#endif
