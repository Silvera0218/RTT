#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace MiniGameKit.Editor.UI
{
    internal static class FolderImageDeduplicateMenu
    {
        private const string MenuPath = "Assets/GrayUITool/文件夹图片去重";
        private const int MenuPriority = 2000;

        [MenuItem(MenuPath, false, MenuPriority)]
        private static void DeduplicateSelectedFolder()
        {
            string folderPath = GetSingleSelectedFolder();
            if (string.IsNullOrWhiteSpace(folderPath))
            {
                EditorUtility.DisplayDialog(
                    "文件夹图片去重",
                    $"请在 Project 窗口中只选择 {UiEditorPathPolicy.UiImageRoot} 下的一个非隔离文件夹。",
                    "确定");
                return;
            }

            try
            {
                FolderImageDeduplicateReport report = BuildReport(folderPath);
                if (report.ImageFileCount == 0)
                {
                    EditorUtility.DisplayDialog("文件夹图片去重", $"该文件夹下没有支持的图片文件：\n{folderPath}", "确定");
                    return;
                }

                if (report.DuplicateGroups.Count == 0)
                {
                    EditorUtility.DisplayDialog("文件夹图片去重", $"未发现重复图片。\n\n扫描图片数：{report.ImageFileCount}", "确定");
                    return;
                }

                report.PrefabReferencePlan = BuildPrefabReferencePlan(report);
                if (report.PrefabReferencePlan.IncompatibleReferences.Count > 0)
                {
                    EditorUtility.DisplayDialog(
                        "文件夹图片去重",
                        BuildIncompatibleReferenceMessage(report.PrefabReferencePlan),
                        "确定");
                    return;
                }

                if (!UiEditorPathPolicy.TryBuildDuplicateRoot(folderPath, out string duplicateRoot))
                {
                    throw new InvalidOperationException($"选择的文件夹不在允许的 UI 图片目录内：{folderPath}");
                }

                if (!EditorUtility.DisplayDialog(
                        "文件夹图片去重",
                        $"文件夹：{folderPath}\n扫描图片数：{report.ImageFileCount}\n文件完全相同组数：{report.FileIdenticalGroupCount}\n像素完全相同组数：{report.PixelIdenticalGroupCount}\n将移动文件数：{report.DuplicateFileCount}\nUI prefab 引用替换数：{report.PrefabReferencePlan.Replacements.Count}\n\n重复文件将移动到：\n{duplicateRoot}\n并写入恢复清单。是否继续？",
                        "移动重复文件",
                        "取消"))
                {
                    return;
                }

                ApplyReport(folderPath, report);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("文件夹图片去重失败", exception.Message, "确定");
            }
        }

        [MenuItem(MenuPath, true)]
        private static bool ValidateDeduplicateSelectedFolder()
        {
            return !string.IsNullOrWhiteSpace(GetSingleSelectedFolder());
        }

        private static FolderImageDeduplicateReport BuildReport(string folderPath)
        {
            List<ImageFileInfo> imageFiles = ScanImageFiles(folderPath);
            List<DuplicateImageGroup> duplicateGroups = FindExactDuplicateGroups(folderPath, imageFiles);
            var byteDuplicatePaths = new HashSet<string>(
                duplicateGroups.SelectMany(group => group.DuplicatePaths),
                StringComparer.Ordinal);
            List<ImageFileInfo> pixelCandidates = imageFiles
                .Where(file => !byteDuplicatePaths.Contains(file.AssetPath) && IsPixelComparableImagePath(file.AssetPath))
                .ToList();
            duplicateGroups.AddRange(FindPixelDuplicateGroups(folderPath, pixelCandidates));

            return new FolderImageDeduplicateReport
            {
                FolderPath = folderPath,
                ImageFileCount = imageFiles.Count,
                DuplicateGroups = duplicateGroups
                    .OrderBy(group => group.CanonicalPath, StringComparer.Ordinal)
                    .ThenBy(group => group.Reason)
                    .ToList()
            };
        }

        private static List<ImageFileInfo> ScanImageFiles(string folderPath)
        {
            var files = new List<ImageFileInfo>();
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folderPath }))
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                if (!IsSupportedImagePath(assetPath)
                    || !UiEditorPathPolicy.IsAllowedUiImagePath(assetPath)
                    || IsInsideDuplicateFolder(assetPath))
                {
                    continue;
                }

                string fullPath = ToFullPath(assetPath);
                var info = new FileInfo(fullPath);
                if (!info.Exists)
                {
                    continue;
                }

                files.Add(new ImageFileInfo
                {
                    AssetPath = NormalizeAssetPath(assetPath),
                    Length = info.Length
                });
            }

            return files.OrderBy(file => file.AssetPath, StringComparer.Ordinal).ToList();
        }

        private static List<DuplicateImageGroup> FindExactDuplicateGroups(string folderPath, List<ImageFileInfo> imageFiles)
        {
            var result = new List<DuplicateImageGroup>();
            foreach (var lengthGroup in imageFiles.GroupBy(file => file.Length).Where(group => group.Count() > 1))
            {
                foreach (ImageFileInfo file in lengthGroup)
                {
                    file.Sha256 = ComputeSha256(ToFullPath(file.AssetPath));
                }

                foreach (var hashGroup in lengthGroup.GroupBy(file => file.Sha256).Where(group => group.Count() > 1))
                {
                    var buckets = new List<List<ImageFileInfo>>();
                    foreach (ImageFileInfo file in hashGroup)
                    {
                        List<ImageFileInfo> bucket = buckets.FirstOrDefault(existing => FilesEqual(existing[0].AssetPath, file.AssetPath));
                        if (bucket == null)
                        {
                            bucket = new List<ImageFileInfo>();
                            buckets.Add(bucket);
                        }

                        bucket.Add(file);
                    }

                    foreach (List<ImageFileInfo> bucket in buckets.Where(bucket => bucket.Count > 1))
                    {
                        ImageFileInfo canonical = ChooseCanonical(folderPath, bucket);
                        result.Add(new DuplicateImageGroup
                        {
                            Reason = DuplicateReason.FileBytesIdentical,
                            CanonicalPath = canonical.AssetPath,
                            DuplicatePaths = bucket
                                .Where(file => !string.Equals(file.AssetPath, canonical.AssetPath, StringComparison.Ordinal))
                                .Select(file => file.AssetPath)
                                .OrderBy(path => path, StringComparer.Ordinal)
                                .ToList()
                        });
                    }
                }
            }

            return result.OrderBy(group => group.CanonicalPath, StringComparer.Ordinal).ToList();
        }

        private static List<DuplicateImageGroup> FindPixelDuplicateGroups(string folderPath, List<ImageFileInfo> imageFiles)
        {
            var pixelFiles = new List<ImageFileInfo>();
            foreach (ImageFileInfo file in imageFiles)
            {
                PixelData pixelData = TryLoadPixelData(file.AssetPath);
                if (pixelData == null)
                {
                    continue;
                }

                file.PixelData = pixelData;
                pixelFiles.Add(file);
            }

            var result = new List<DuplicateImageGroup>();
            foreach (var hashGroup in pixelFiles.GroupBy(file => file.PixelData.Sha256).Where(group => group.Count() > 1))
            {
                var buckets = new List<List<ImageFileInfo>>();
                foreach (ImageFileInfo file in hashGroup)
                {
                    List<ImageFileInfo> bucket = buckets.FirstOrDefault(existing => PixelDataEquals(existing[0].PixelData, file.PixelData));
                    if (bucket == null)
                    {
                        bucket = new List<ImageFileInfo>();
                        buckets.Add(bucket);
                    }

                    bucket.Add(file);
                }

                foreach (List<ImageFileInfo> bucket in buckets.Where(bucket => bucket.Count > 1))
                {
                    ImageFileInfo canonical = ChooseCanonical(folderPath, bucket);
                    result.Add(new DuplicateImageGroup
                    {
                        Reason = DuplicateReason.PixelsIdentical,
                        CanonicalPath = canonical.AssetPath,
                        DuplicatePaths = bucket
                            .Where(file => !string.Equals(file.AssetPath, canonical.AssetPath, StringComparison.Ordinal))
                            .Select(file => file.AssetPath)
                            .OrderBy(path => path, StringComparer.Ordinal)
                            .ToList()
                    });
                }
            }

            return result.OrderBy(group => group.CanonicalPath, StringComparer.Ordinal).ToList();
        }

        private static ImageFileInfo ChooseCanonical(string folderPath, List<ImageFileInfo> bucket)
        {
            string normalizedFolder = NormalizeAssetPath(folderPath).TrimEnd('/');
            return bucket
                .OrderBy(file => GetRelativeDepth(normalizedFolder, file.AssetPath))
                .ThenBy(file => file.AssetPath, StringComparer.Ordinal)
                .First();
        }

        private static PrefabReferencePlan BuildPrefabReferencePlan(FolderImageDeduplicateReport report)
        {
            var plan = new PrefabReferencePlan();
            Dictionary<string, string> canonicalByDuplicate = BuildCanonicalLookup(report.DuplicateGroups);
            if (canonicalByDuplicate.Count == 0 || !AssetDatabase.IsValidFolder(UiEditorPathPolicy.UiPrefabRoot))
            {
                return plan;
            }

            string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { UiEditorPathPolicy.UiPrefabRoot });
            foreach (string prefabGuid in prefabGuids)
            {
                string prefabPath = NormalizeAssetPath(AssetDatabase.GUIDToAssetPath(prefabGuid));
                GameObject root = null;
                try
                {
                    root = PrefabUtility.LoadPrefabContents(prefabPath);
                    foreach (Image image in root.GetComponentsInChildren<Image>(true))
                    {
                        Sprite sourceSprite = image.sprite;
                        if (sourceSprite == null)
                        {
                            continue;
                        }

                        string sourcePath = NormalizeAssetPath(AssetDatabase.GetAssetPath(sourceSprite));
                        if (!canonicalByDuplicate.TryGetValue(sourcePath, out string canonicalPath))
                        {
                            continue;
                        }

                        Sprite replacement = ResolveReplacementSprite(sourceSprite, canonicalPath);
                        if (replacement == null || replacement == sourceSprite)
                        {
                            plan.IncompatibleReferences.Add(new PrefabSpriteReference
                            {
                                PrefabPath = prefabPath,
                                TransformPath = GetTransformPath(image.transform, root.transform),
                                SourcePath = sourcePath,
                                CanonicalPath = canonicalPath,
                                SpriteName = sourceSprite.name
                            });
                            continue;
                        }

                        plan.Replacements.Add(new PrefabSpriteReference
                        {
                            PrefabPath = prefabPath,
                            TransformPath = GetTransformPath(image.transform, root.transform),
                            SourcePath = sourcePath,
                            CanonicalPath = canonicalPath,
                            SpriteName = sourceSprite.name
                        });
                    }
                }
                finally
                {
                    if (root != null)
                    {
                        PrefabUtility.UnloadPrefabContents(root);
                    }
                }
            }

            return plan;
        }

        private static Dictionary<string, string> BuildCanonicalLookup(List<DuplicateImageGroup> duplicateGroups)
        {
            var lookup = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (DuplicateImageGroup group in duplicateGroups)
            {
                foreach (string duplicatePath in group.DuplicatePaths)
                {
                    lookup[duplicatePath] = group.CanonicalPath;
                }
            }

            return lookup;
        }

        private static string BuildIncompatibleReferenceMessage(PrefabReferencePlan plan)
        {
            var builder = new StringBuilder();
            builder.AppendLine("发现被 UI prefab 引用的重复图片，但无法安全替换到保留图片。");
            builder.AppendLine("本次去重已中止，避免 prefab 指向备份目录。");
            builder.AppendLine();
            foreach (PrefabSpriteReference item in plan.IncompatibleReferences.Take(10))
            {
                builder.AppendLine($"{item.PrefabPath} :: {item.TransformPath}");
                builder.AppendLine($"  Sprite: {item.SpriteName}");
                builder.AppendLine($"  重复: {item.SourcePath}");
                builder.AppendLine($"  保留: {item.CanonicalPath}");
            }

            if (plan.IncompatibleReferences.Count > 10)
            {
                builder.AppendLine($"还有 {plan.IncompatibleReferences.Count - 10} 条未显示。");
            }

            return builder.ToString();
        }

        private static void ApplyReport(string folderPath, FolderImageDeduplicateReport report)
        {
            if (!UiEditorPathPolicy.TryBuildDuplicateRoot(folderPath, out string duplicateRoot))
            {
                throw new InvalidOperationException($"选择的文件夹不在允许的 UI 图片目录内：{folderPath}");
            }

            EnsureAssetPathWithinUiRoot(folderPath);
            EnsureAssetPathWithinUiRoot(duplicateRoot);

            var log = new StringBuilder();
            log.AppendLine($"[文件夹图片去重] 扫描文件夹：{folderPath}");
            log.AppendLine($"扫描图片数：{report.ImageFileCount}");
            log.AppendLine($"文件完全相同组数：{report.FileIdenticalGroupCount}");
            log.AppendLine($"像素完全相同组数：{report.PixelIdenticalGroupCount}");
            log.AppendLine($"移动重复文件数：{report.DuplicateFileCount}");

            int prefabReplacementCount = RewritePrefabReferences(report);
            log.AppendLine($"UI prefab 引用替换数：{prefabReplacementCount}");

            EnsureFolder(duplicateRoot);

            int movedCount = 0;
            var manifest = new DeduplicationManifest
            {
                CreatedAtUtc = DateTime.UtcNow.ToString("O"),
                SelectedFolder = folderPath
            };
            foreach (DuplicateImageGroup group in report.DuplicateGroups)
            {
                log.AppendLine(string.Empty);
                log.AppendLine("重复原因：" + GetReasonLabel(group.Reason));
                log.AppendLine("保留：" + group.CanonicalPath);
                foreach (string duplicatePath in group.DuplicatePaths)
                {
                    string targetPath = BuildDuplicateTargetPath(folderPath, duplicateRoot, duplicatePath);
                    EnsureAssetPathWithinUiRoot(duplicatePath);
                    EnsureAssetPathWithinUiRoot(targetPath);
                    EnsureFolder(Path.GetDirectoryName(targetPath).Replace('\\', '/'));
                    targetPath = AssetDatabase.GenerateUniqueAssetPath(targetPath);

                    string error = AssetDatabase.MoveAsset(duplicatePath, targetPath);
                    if (!string.IsNullOrEmpty(error))
                    {
                        throw new InvalidOperationException($"移动资源失败：{duplicatePath} -> {targetPath}。{error}");
                    }

                    movedCount++;
                    manifest.Entries.Add(new DeduplicationManifestEntry
                    {
                        OriginalPath = duplicatePath,
                        MovedPath = targetPath,
                        CanonicalPath = group.CanonicalPath,
                        PrefabPaths = report.PrefabReferencePlan.Replacements
                            .Where(item => string.Equals(item.SourcePath, duplicatePath, StringComparison.Ordinal))
                            .Select(item => item.PrefabPath)
                            .Distinct(StringComparer.Ordinal)
                            .OrderBy(path => path, StringComparer.Ordinal)
                            .ToList()
                    });
                    log.AppendLine($"移动：{duplicatePath} -> {targetPath}");
                }
            }

            string manifestPath = WriteRecoveryManifest(duplicateRoot, manifest);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            log.AppendLine(string.Empty);
            log.AppendLine($"完成。已移动 {movedCount} 个重复图片文件。");
            log.AppendLine($"恢复清单：{manifestPath}");
            Debug.Log(log.ToString());
            EditorUtility.DisplayDialog(
                "文件夹图片去重",
                $"已替换 {prefabReplacementCount} 处 UI prefab 引用。\n已移动 {movedCount} 个重复图片文件到：\n{duplicateRoot}\n\n恢复清单：\n{manifestPath}",
                "确定");
        }

        private static int RewritePrefabReferences(FolderImageDeduplicateReport report)
        {
            Dictionary<string, string> canonicalByDuplicate = BuildCanonicalLookup(report.DuplicateGroups);
            if (canonicalByDuplicate.Count == 0 || !AssetDatabase.IsValidFolder(UiEditorPathPolicy.UiPrefabRoot))
            {
                return 0;
            }

            int replacementCount = 0;
            IEnumerable<string> prefabPaths = report.PrefabReferencePlan.Replacements
                .Select(item => item.PrefabPath)
                .Distinct(StringComparer.Ordinal);

            foreach (string prefabPath in prefabPaths)
            {
                GameObject root = null;
                bool changed = false;
                try
                {
                    root = PrefabUtility.LoadPrefabContents(prefabPath);
                    foreach (Image image in root.GetComponentsInChildren<Image>(true))
                    {
                        Sprite sourceSprite = image.sprite;
                        if (sourceSprite == null)
                        {
                            continue;
                        }

                        string sourcePath = NormalizeAssetPath(AssetDatabase.GetAssetPath(sourceSprite));
                        if (!canonicalByDuplicate.TryGetValue(sourcePath, out string canonicalPath))
                        {
                            continue;
                        }

                        Sprite replacement = ResolveReplacementSprite(sourceSprite, canonicalPath);
                        if (replacement == null || replacement == sourceSprite)
                        {
                            throw new InvalidOperationException($"无法安全替换 UI prefab 图片引用：{prefabPath} :: {GetTransformPath(image.transform, root.transform)}，{sourcePath} -> {canonicalPath}");
                        }

                        Undo.RecordObject(image, "Deduplicate UI Images");
                        image.sprite = replacement;
                        EditorUtility.SetDirty(image);
                        changed = true;
                        replacementCount++;
                    }

                    if (changed)
                    {
                        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                    }
                }
                finally
                {
                    if (root != null)
                    {
                        PrefabUtility.UnloadPrefabContents(root);
                    }
                }
            }

            return replacementCount;
        }

        private static string BuildDuplicateTargetPath(string folderPath, string duplicateRoot, string duplicatePath)
        {
            string normalizedFolder = NormalizeAssetPath(folderPath).TrimEnd('/');
            string normalizedDuplicate = NormalizeAssetPath(duplicatePath);
            string relative = normalizedDuplicate.StartsWith(normalizedFolder + "/", StringComparison.Ordinal)
                ? normalizedDuplicate.Substring(normalizedFolder.Length + 1)
                : Path.GetFileName(normalizedDuplicate);
            return $"{duplicateRoot}/{relative}";
        }

        private static string GetSingleSelectedFolder()
        {
            string[] selectedGuids = Selection.assetGUIDs;
            if (selectedGuids == null || selectedGuids.Length != 1)
            {
                return null;
            }

            string path = AssetDatabase.GUIDToAssetPath(selectedGuids[0]);
            if (string.IsNullOrWhiteSpace(path) || !AssetDatabase.IsValidFolder(path))
            {
                return null;
            }

            string normalized = NormalizeAssetPath(path);
            return UiEditorPathPolicy.IsAllowedUiImagePath(normalized) ? normalized : null;
        }

        private static bool IsInsideDuplicateFolder(string assetPath)
        {
            return UiEditorPathPolicy.IsQuarantinePath(assetPath);
        }

        private static int GetRelativeDepth(string normalizedFolder, string assetPath)
        {
            string normalizedAssetPath = NormalizeAssetPath(assetPath);
            string relative = normalizedAssetPath.StartsWith(normalizedFolder + "/", StringComparison.Ordinal)
                ? normalizedAssetPath.Substring(normalizedFolder.Length + 1)
                : normalizedAssetPath;
            string directory = Path.GetDirectoryName(relative)?.Replace('\\', '/') ?? string.Empty;
            if (string.IsNullOrEmpty(directory))
            {
                return 0;
            }

            return directory.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries).Length;
        }

        private static bool IsSupportedImagePath(string path)
        {
            string extension = Path.GetExtension(path);
            return string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(extension, ".psd", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(extension, ".tga", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsPixelComparableImagePath(string path)
        {
            string extension = Path.GetExtension(path);
            return string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase);
        }

        private static PixelData TryLoadPixelData(string assetPath)
        {
            byte[] sourceBytes = File.ReadAllBytes(ToFullPath(assetPath));
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(texture, sourceBytes, false))
                {
                    return null;
                }

                Color32[] pixels = texture.GetPixels32();
                byte[] rgbaBytes = new byte[pixels.Length * 4];
                for (int i = 0; i < pixels.Length; i++)
                {
                    int offset = i * 4;
                    rgbaBytes[offset] = pixels[i].r;
                    rgbaBytes[offset + 1] = pixels[i].g;
                    rgbaBytes[offset + 2] = pixels[i].b;
                    rgbaBytes[offset + 3] = pixels[i].a;
                }

                return new PixelData
                {
                    Width = texture.width,
                    Height = texture.height,
                    RgbaBytes = rgbaBytes,
                    Sha256 = ComputePixelSha256(texture.width, texture.height, rgbaBytes)
                };
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static string ComputePixelSha256(int width, int height, byte[] rgbaBytes)
        {
            using (SHA256 sha256 = SHA256.Create())
            {
                byte[] widthBytes = BitConverter.GetBytes(width);
                byte[] heightBytes = BitConverter.GetBytes(height);
                sha256.TransformBlock(widthBytes, 0, widthBytes.Length, null, 0);
                sha256.TransformBlock(heightBytes, 0, heightBytes.Length, null, 0);
                sha256.TransformFinalBlock(rgbaBytes, 0, rgbaBytes.Length);
                return BitConverter.ToString(sha256.Hash).Replace("-", string.Empty);
            }
        }

        private static bool PixelDataEquals(PixelData left, PixelData right)
        {
            if (left.Width != right.Width || left.Height != right.Height || left.RgbaBytes.Length != right.RgbaBytes.Length)
            {
                return false;
            }

            for (int i = 0; i < left.RgbaBytes.Length; i++)
            {
                if (left.RgbaBytes[i] != right.RgbaBytes[i])
                {
                    return false;
                }
            }

            return true;
        }

        private static string GetReasonLabel(DuplicateReason reason)
        {
            return reason == DuplicateReason.PixelsIdentical ? "像素完全相同" : "文件完全相同";
        }

        private static Sprite ResolveReplacementSprite(Sprite sourceSprite, string canonicalPath)
        {
            List<Sprite> sourceSprites = LoadSpritesAtPath(AssetDatabase.GetAssetPath(sourceSprite));
            List<Sprite> canonicalSprites = LoadSpritesAtPath(canonicalPath);
            if (canonicalSprites.Count == 0)
            {
                return null;
            }

            if (sourceSprites.Count == 1 && canonicalSprites.Count == 1)
            {
                return AreSpritesCompatible(sourceSprite, canonicalSprites[0]) ? canonicalSprites[0] : null;
            }

            Sprite namedMatch = canonicalSprites.FirstOrDefault(sprite => string.Equals(sprite.name, sourceSprite.name, StringComparison.Ordinal));
            if (namedMatch != null && AreSpritesCompatible(sourceSprite, namedMatch))
            {
                return namedMatch;
            }

            return null;
        }

        private static List<Sprite> LoadSpritesAtPath(string assetPath)
        {
            var sprites = new List<Sprite>();
            Sprite mainSprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            if (mainSprite != null)
            {
                sprites.Add(mainSprite);
            }

            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetRepresentationsAtPath(assetPath))
            {
                if (asset is Sprite sprite && !sprites.Contains(sprite))
                {
                    sprites.Add(sprite);
                }
            }

            return sprites;
        }

        private static bool AreSpritesCompatible(Sprite left, Sprite right)
        {
            if (left == null || right == null)
            {
                return false;
            }

            return Approximately(left.rect, right.rect)
                   && Approximately(left.pivot, right.pivot)
                   && Approximately(left.border, right.border)
                   && Mathf.Approximately(left.pixelsPerUnit, right.pixelsPerUnit);
        }

        private static bool Approximately(Rect left, Rect right)
        {
            return Mathf.Approximately(left.x, right.x)
                   && Mathf.Approximately(left.y, right.y)
                   && Mathf.Approximately(left.width, right.width)
                   && Mathf.Approximately(left.height, right.height);
        }

        private static bool Approximately(Vector2 left, Vector2 right)
        {
            return Mathf.Approximately(left.x, right.x) && Mathf.Approximately(left.y, right.y);
        }

        private static bool Approximately(Vector4 left, Vector4 right)
        {
            return Mathf.Approximately(left.x, right.x)
                   && Mathf.Approximately(left.y, right.y)
                   && Mathf.Approximately(left.z, right.z)
                   && Mathf.Approximately(left.w, right.w);
        }

        private static string ComputeSha256(string fullPath)
        {
            using (FileStream stream = File.OpenRead(fullPath))
            using (SHA256 sha256 = SHA256.Create())
            {
                return BitConverter.ToString(sha256.ComputeHash(stream)).Replace("-", string.Empty);
            }
        }

        private static bool FilesEqual(string leftAssetPath, string rightAssetPath)
        {
            const int BufferSize = 1024 * 64;
            byte[] leftBuffer = new byte[BufferSize];
            byte[] rightBuffer = new byte[BufferSize];

            using (FileStream left = File.OpenRead(ToFullPath(leftAssetPath)))
            using (FileStream right = File.OpenRead(ToFullPath(rightAssetPath)))
            {
                if (left.Length != right.Length)
                {
                    return false;
                }

                while (true)
                {
                    int leftRead = left.Read(leftBuffer, 0, leftBuffer.Length);
                    int rightRead = right.Read(rightBuffer, 0, rightBuffer.Length);
                    if (leftRead != rightRead)
                    {
                        return false;
                    }

                    if (leftRead == 0)
                    {
                        return true;
                    }

                    for (int i = 0; i < leftRead; i++)
                    {
                        if (leftBuffer[i] != rightBuffer[i])
                        {
                            return false;
                        }
                    }
                }
            }
        }

        private static string GetTransformPath(Transform transform, Transform root)
        {
            var names = new Stack<string>();
            Transform current = transform;
            while (current != null && current != root)
            {
                names.Push(current.name);
                current = current.parent;
            }

            return string.Join("/", names.ToArray());
        }

        private static string WriteRecoveryManifest(string duplicateRoot, DeduplicationManifest manifest)
        {
            EnsureFolder(duplicateRoot);
            string manifestPath = AssetDatabase.GenerateUniqueAssetPath(
                UiEditorPathPolicy.BuildManifestPath(duplicateRoot));
            EnsureAssetPathWithinUiRoot(manifestPath);

            string json = JsonUtility.ToJson(manifest, true);
            File.WriteAllText(ToFullPath(manifestPath), json, new UTF8Encoding(false));
            AssetDatabase.ImportAsset(manifestPath, ImportAssetOptions.ForceSynchronousImport);
            return manifestPath;
        }

        private static void EnsureAssetPathWithinUiRoot(string assetPath)
        {
            if (!UiEditorPathPolicy.IsWithinUiImageRoot(assetPath))
            {
                throw new InvalidOperationException(
                    $"资源路径超出允许的 UI 图片目录：{assetPath}；允许根目录：{UiEditorPathPolicy.UiImageRoot}");
            }

            string rootFullPath = ToFullPath(UiEditorPathPolicy.UiImageRoot)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string targetFullPath = ToFullPath(assetPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            bool insideRoot = string.Equals(targetFullPath, rootFullPath, StringComparison.OrdinalIgnoreCase)
                              || targetFullPath.StartsWith(
                                  rootFullPath + Path.DirectorySeparatorChar,
                                  StringComparison.OrdinalIgnoreCase);
            if (!insideRoot)
            {
                throw new InvalidOperationException(
                    $"解析后的资源路径超出允许的 UI 图片目录：{targetFullPath}；允许根目录：{rootFullPath}");
            }
        }

        private static void EnsureFolder(string folderPath)
        {
            string normalized = NormalizeAssetPath(folderPath).Trim('/');
            if (string.IsNullOrWhiteSpace(normalized))
            {
                throw new InvalidOperationException("文件夹路径为空。");
            }

            string[] parts = normalized.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }

        private static string NormalizeAssetPath(string path)
        {
            return (path ?? string.Empty).Replace('\\', '/').Trim();
        }

        private static string ToFullPath(string assetPath)
        {
            string projectRoot = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
            return Path.GetFullPath(Path.Combine(projectRoot, assetPath));
        }

        [Serializable]
        private sealed class DeduplicationManifest
        {
            public int Version = 1;
            public string CreatedAtUtc;
            public string SelectedFolder;
            public List<DeduplicationManifestEntry> Entries = new List<DeduplicationManifestEntry>();
        }

        [Serializable]
        private sealed class DeduplicationManifestEntry
        {
            public string OriginalPath;
            public string MovedPath;
            public string CanonicalPath;
            public List<string> PrefabPaths = new List<string>();
        }

        private sealed class FolderImageDeduplicateReport
        {
            public string FolderPath;
            public int ImageFileCount;
            public List<DuplicateImageGroup> DuplicateGroups = new List<DuplicateImageGroup>();
            public PrefabReferencePlan PrefabReferencePlan = new PrefabReferencePlan();
            public int DuplicateFileCount => DuplicateGroups.Sum(group => group.DuplicatePaths.Count);
            public int FileIdenticalGroupCount => DuplicateGroups.Count(group => group.Reason == DuplicateReason.FileBytesIdentical);
            public int PixelIdenticalGroupCount => DuplicateGroups.Count(group => group.Reason == DuplicateReason.PixelsIdentical);
        }

        private sealed class PrefabReferencePlan
        {
            public List<PrefabSpriteReference> Replacements = new List<PrefabSpriteReference>();
            public List<PrefabSpriteReference> IncompatibleReferences = new List<PrefabSpriteReference>();
        }

        private sealed class PrefabSpriteReference
        {
            public string PrefabPath;
            public string TransformPath;
            public string SourcePath;
            public string CanonicalPath;
            public string SpriteName;
        }

        private sealed class DuplicateImageGroup
        {
            public DuplicateReason Reason;
            public string CanonicalPath;
            public List<string> DuplicatePaths = new List<string>();
        }

        private sealed class ImageFileInfo
        {
            public string AssetPath;
            public long Length;
            public string Sha256;
            public PixelData PixelData;
        }

        private sealed class PixelData
        {
            public int Width;
            public int Height;
            public byte[] RgbaBytes;
            public string Sha256;
        }

        private enum DuplicateReason
        {
            FileBytesIdentical,
            PixelsIdentical
        }
    }
}
#endif
