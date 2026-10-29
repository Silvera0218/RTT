using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Rotation.Levels;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Rotation.LevelEditor
{
    [Serializable]
    public sealed class RotationContourTemplate
    {
        public string id, name, style;
        public int goal, drops;
        public RotationCell[] cells;
    }

    public static class RotationLevelEditorStorage
    {
        public const string TemplatePath = "Assets/Editor/Template/Rotation/LevelEditor/ContourTemplates.json";
        [Serializable] private sealed class Templates { public RotationContourTemplate[] templates = Array.Empty<RotationContourTemplate>(); }
        public static string AbsolutePath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", RotationLevelDocument.AssetPath));
        public static string DraftPath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "UserSettings/RotationLevelEditor.draft.json"));
        public static RotationLevelDocument Load()
        {
            var document = RotationLevelJson.Parse(File.ReadAllText(AbsolutePath, Encoding.UTF8));
            RotationLevelValidator.Validate(document).ThrowIfInvalid();
            return document;
        }
        public static RotationLevelDocument LoadDraft()
        {
            var document = RotationLevelJson.Parse(File.ReadAllText(DraftPath, Encoding.UTF8));
            if (document.levels.Length == 0 || document.levels.Any(l => l.phases.Length == 0))
                throw new FormatException("草稿至少需要一关，每关至少需要一个阶段");
            return document;
        }
        public static void SaveDraft(RotationLevelDocument document)
        {
            // Drafts may contain unfinished contours; full validation happens on application.
            string json = JsonUtility.ToJson(document, true) + "\n";
            Directory.CreateDirectory(Path.GetDirectoryName(DraftPath));
            WriteJson(DraftPath, json);
        }
        public static RotationLevelDocument MergeLevel(RotationLevelDocument applied, RotationLevelConfig level)
        {
            var result = applied.Clone();
            int index = Array.FindIndex(result.levels, l => l.id == level.id);
            if (index >= 0) result.levels[index] = level.Clone();
            else result.levels = result.levels.Concat(new[] { level.Clone() }).ToArray();
            RotationLevelValidator.Validate(result).ThrowIfInvalid();
            return result;
        }
        public static RotationContourTemplate[] LoadTemplates()
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", TemplatePath));
            var result = JsonUtility.FromJson<Templates>(File.ReadAllText(path, Encoding.UTF8))?.templates;
            if (result == null || result.Length != 26 || result.Select(t => t.id).Distinct(StringComparer.Ordinal).Count() != result.Length)
                throw new FormatException("v5的26个轮廓母版缺失或ID重复");
            return result;
        }
        public static void Save(RotationLevelDocument document, string expectedDiskText)
        {
            // Validate before any filesystem write. Replace only the JSON bytes, preserving its Unity GUID.
            string json = RotationLevelJson.Serialize(document);
            string path = AbsolutePath;
            string current = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
            if (current != expectedDiskText) throw new IOException("关卡文件已被外部修改，请先重新载入后再保存。");
            WriteJson(path, json);
            AssetDatabase.ImportAsset(RotationLevelDocument.AssetPath);
        }
        private static void WriteJson(string path, string json)
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, json, new UTF8Encoding(false));
                RotationLevelJson.Parse(File.ReadAllText(temporary, Encoding.UTF8));
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        [MenuItem("MiniGameKit/Rotation/Validate Level Data")]
        public static void ValidateSaved()
        {
            var document = Load();
            var validation = RotationLevelValidator.Validate(document);
            foreach (var warning in validation.Warnings) Debug.LogWarning("[Rotation关卡] " + warning);
        }

        public static RotationColorTarget[] FilterTargets(RotationColorTarget[] targets, RotationCell[] cells)
        {
            var footprint = new System.Collections.Generic.HashSet<RotationCell>(cells ?? Array.Empty<RotationCell>());
            return (targets ?? Array.Empty<RotationColorTarget>()).Where(t => footprint.Contains(new RotationCell(t.x, t.y))).ToArray();
        }

        public static RotationPhaseConfig[] CreatePhases(RotationLevelConfig level, RotationContourGenerator.GeneratedPhase[] generated, string style, int goal, int drops,
            RotationColorTarget[] colorTargets = null)
        {
            return generated.Select((p, i) => new RotationPhaseConfig { id = i == 0 ? level.id : level.id + "-phase-" + (i + 1),
                name = p.Name, style = style, goal = goal, drops = drops, cells = p.Cells,
                colorTargets = FilterTargets(colorTargets, p.Cells) }).ToArray();
        }

        /// <summary>Matches v5 generateProceduralLevels({levelCount:20,preserveExistingFinal:true}). It is never called on import.</summary>
        public static RotationLevelDocument GenerateAll(RotationLevelDocument existing, RotationContourTemplate[] templates)
        {
            var result = new RotationLevelDocument { levels = new RotationLevelConfig[20] };
            for (int i = 0; i < result.levels.Length; i++)
            {
                var template = templates[i % templates.Length];
                var old = i < existing.levels.Length ? existing.levels[i] : null;
                var final = old?.phases?.LastOrDefault(); bool preserve = final?.cells != null && final.cells.Length >= 20;
                string style = preserve ? final.style : template.style;
                string shape = preserve && !string.IsNullOrEmpty(final.name) && !Regex.IsMatch(final.name, @"^阶段\d+$") ? final.name : template.name;
                var level = new RotationLevelConfig { id = old?.id ?? template.id, name = "第" + (i + 1) + "关" };
                level.phases = CreatePhases(level, RotationContourGenerator.GeneratePhases(preserve ? final.cells : template.cells, RotationContourGenerator.PhaseCountForLevel(i + 1), shape),
                    style, preserve ? final.goal : template.goal, preserve ? final.drops : template.drops,
                    preserve ? final.colorTargets : null);
                result.levels[i] = level;
            }
            return result;
        }
    }

    public sealed class RotationLevelBuildGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder => -90;
        public void OnPreprocessBuild(BuildReport report)
        {
            try { RotationLevelEditorStorage.ValidateSaved(); }
            catch (Exception e) { throw new BuildFailedException("Rotation关卡校验失败：" + e.Message); }
        }
    }
}
