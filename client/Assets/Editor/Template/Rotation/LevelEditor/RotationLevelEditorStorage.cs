using System;
using System.IO;
using System.Linq;
using System.Text;
using Rotation.Levels;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Rotation.LevelEditor
{
    public enum RotationPhaseCountMode { KeepCurrent, Suggested, Custom }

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
            if (result == null || result.Length == 0 || result.Any(t => t == null || string.IsNullOrWhiteSpace(t.id))
                || result.Select(t => t.id).Distinct(StringComparer.Ordinal).Count() != result.Length)
                throw new FormatException("轮廓母版缺失或ID重复");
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
            var phases = generated.Select((p, i) => new RotationPhaseConfig
            {
                id = i < level.phases.Length && !string.IsNullOrWhiteSpace(level.phases[i].id)
                    ? level.phases[i].id : "phase-" + Guid.NewGuid().ToString("N"),
                name = p.Name, style = style, goal = goal, drops = drops, cells = (RotationCell[])p.Cells.Clone(),
                colorTargets = FilterTargets(colorTargets, p.Cells)
            }).ToArray();
            RotationLevelValidator.Validate(new RotationLevelDocument { levels = new[] {
                new RotationLevelConfig { id = level.id, name = level.name, phases = phases }
            } }).ThrowIfInvalid();
            return phases;
        }

        public static int ResolvePhaseCount(RotationPhaseCountMode mode, int levelNumber, int currentCount, int customCount)
        {
            switch (mode)
            {
                case RotationPhaseCountMode.KeepCurrent: return currentCount;
                case RotationPhaseCountMode.Suggested: return RotationContourGenerator.PhaseCountForLevel(levelNumber);
                case RotationPhaseCountMode.Custom: return customCount;
                default: throw new ArgumentOutOfRangeException(nameof(mode));
            }
        }

        public static RotationLevelDocument GenerateRange(RotationLevelDocument existing, int first, int last,
            RotationPhaseCountMode mode, int customCount, bool allowExpansion)
        {
            if (first < 0 || last < first || last >= existing.levels.Length) throw new ArgumentOutOfRangeException(nameof(first), "请选择有效的关卡范围。");
            var result = existing.Clone();
            for (int i = first; i <= last; i++)
            {
                var level = result.levels[i]; var final = level.phases.Last();
                try
                {
                    level.phases = CreatePhases(level, RotationContourGenerator.GeneratePhases(final.cells,
                        ResolvePhaseCount(mode, i + 1, level.phases.Length, customCount), final.name, allowExpansion),
                        final.style, level.Goal, level.Drops, final.colorTargets);
                }
                catch (Exception e) { throw new InvalidOperationException("第" + (i + 1) + "关生成失败：" + e.Message, e); }
            }
            return result;
        }

        public static RotationLevelDocument AppendLevels(RotationLevelDocument existing, RotationContourTemplate[] templates,
            int count, RotationPhaseCountMode mode, int customCount, bool allowExpansion)
        {
            if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count), "新增关卡数必须为正整数。");
            if (mode == RotationPhaseCountMode.KeepCurrent) throw new ArgumentException("新增关卡请选择建议数量或自定义数量。", nameof(mode));
            if (templates == null || templates.Length == 0) throw new ArgumentException("没有可用母版。", nameof(templates));
            var result = existing.Clone(); var levels = result.levels.ToList();
            checked { _ = levels.Count + count; }
            for (int n = 0; n < count; n++)
            {
                int i = levels.Count; var template = templates[i % templates.Length];
                var level = new RotationLevelConfig { id = "level-" + Guid.NewGuid().ToString("N"), name = "第" + (i + 1) + "关" };
                try
                {
                    level.phases = CreatePhases(level, RotationContourGenerator.GeneratePhases(template.cells,
                        ResolvePhaseCount(mode, i + 1, 0, customCount), template.name, allowExpansion),
                        template.style, template.goal, template.drops);
                }
                catch (Exception e) { throw new InvalidOperationException("新增第" + (i + 1) + "关失败：" + e.Message, e); }
                levels.Add(level);
            }
            result.levels = levels.ToArray();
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
