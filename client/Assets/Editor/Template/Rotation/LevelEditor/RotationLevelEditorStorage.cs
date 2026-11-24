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
        internal const int FirstEditableIndex = Rotation.Battle.RotationBattleSimulation.OnboardingLevelCount;
        internal const int FirstEditableNumber = FirstEditableIndex + 1;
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
            // Use SerializeDraft instead of JsonUtility.ToJson so null/default optional deck fields are preserved cleanly.
            string json = RotationLevelJson.SerializeDraft(document);
            Directory.CreateDirectory(Path.GetDirectoryName(DraftPath));
            WriteJson(DraftPath, json);
        }
        public static RotationLevelDocument MergeLevel(RotationLevelDocument applied, RotationLevelConfig level)
        {
            var result = applied.Clone();
            int index = Array.FindIndex(result.levels, l => l.id == level.id);
            if (index >= 0 && index < FirstEditableIndex)
                throw new InvalidOperationException("该 ID 属于前五关，请选择第六关及以后的关卡。");
            if (index >= 0) result.levels[index] = level.Clone();
            else result.levels = result.levels.Concat(new[] { level.Clone() }).ToArray();
            RotationLevelValidator.Validate(result).ThrowIfInvalid();
            return result;
        }
        // Imports and older drafts contain the entire table. Only the suffix belongs to this editor.
        internal static RotationLevelDocument MergeEditableLevels(RotationLevelDocument applied, RotationLevelDocument edited)
        {
            if (applied.levels.Length < FirstEditableIndex || edited.levels.Length <= FirstEditableIndex)
                throw new FormatException("请使用包含第六关的完整关卡表。");
            var result = edited.Clone();
            for (int i = 0; i < FirstEditableIndex; i++)
                result.levels[i] = applied.levels[i].Clone();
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

        /// <summary>Removes cells covered by the initial shaft and origin pivot.</summary>
        public static RotationCell[] StripAxis(RotationCell[] cells, RotationLevelConfig level)
        {
            if (cells == null) return Array.Empty<RotationCell>();
            var blocked = new System.Collections.Generic.HashSet<RotationCell>(level?.AxisCells(0) ?? RotationAxisGeometry.Cells(RotationAxisGeometry.Point))
            {
                new RotationCell(0, 0)
            };
            return cells.Where(c => !blocked.Contains(c)).ToArray();
        }
        /// <summary>Removes pre-placed initial board cells that overlap the initial shaft or origin pivot.</summary>
        public static RotationInitialBoardCell[] StripInitialBoardAxis(RotationInitialBoardCell[] cells, RotationLevelConfig level)
        {
            if (cells == null || cells.Length == 0) return Array.Empty<RotationInitialBoardCell>();
            var blocked = new System.Collections.Generic.HashSet<RotationCell>(level?.AxisCells(0) ?? RotationAxisGeometry.Cells(RotationAxisGeometry.Point))
            {
                new RotationCell(0, 0)
            };
            return cells.Where(c => !blocked.Contains(c.Position)).ToArray();
        }
        /// <summary>Removes mines whose positions are no longer inside the phase outline.</summary>
        public static RotationMineCell[] StripOutOfBoundsMines(RotationMineCell[] mines, RotationCell[] phaseCells)
        {
            if (mines == null || mines.Length == 0) return Array.Empty<RotationMineCell>();
            var inside = new System.Collections.Generic.HashSet<RotationCell>(phaseCells ?? Array.Empty<RotationCell>());
            return mines.Where(m => inside.Contains(m.Position)).ToArray();
        }
        public static string AxisLabel(RotationLevelConfig level) => level == null ? RotationAxisGeometry.DisplayName(RotationAxisGeometry.Point)
            : level.HasCustomAxis ? "自定义（" + (level.axisCells?.Length ?? 0) + "格）" : RotationAxisGeometry.DisplayName(level.axisShape);

        public static RotationPhaseConfig[] CreatePhases(RotationLevelConfig level, RotationContourGenerator.GeneratedPhase[] generated, string style, int goal, int drops)
        {
            var phases = generated.Select((p, i) =>
            {
                var stripped = StripAxis(p.Cells, level);
                var keptMines = i < level.phases.Length ? StripOutOfBoundsMines(level.phases[i]?.mines, stripped) : Array.Empty<RotationMineCell>();
                return new RotationPhaseConfig
                {
                    id = i < level.phases.Length && !string.IsNullOrWhiteSpace(level.phases[i].id)
                        ? level.phases[i].id : "phase-" + Guid.NewGuid().ToString("N"),
                    name = p.Name, style = style, goal = goal, drops = drops, cells = stripped, mines = keptMines
                };
            }).ToArray();
            RotationLevelValidator.Validate(new RotationLevelDocument { levels = new[] {
                new RotationLevelConfig { id = level.id, name = level.name, axisShape = level.axisShape, axisCells = level.axisCells, phases = phases }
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
            if (first < FirstEditableIndex || last < first || last >= existing.levels.Length) throw new ArgumentOutOfRangeException(nameof(first), "请选择从第六关起的有效关卡范围。");
            var result = existing.Clone();
            for (int i = first; i <= last; i++)
            {
                var level = result.levels[i]; var final = level.phases.Last();
                try
                {
                    level.phases = CreatePhases(level, RotationContourGenerator.GeneratePhases(final.cells,
                        ResolvePhaseCount(mode, i + 1, level.phases.Length, customCount), final.name, allowExpansion),
                        final.style, level.Goal, level.Drops);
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
