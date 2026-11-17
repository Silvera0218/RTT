using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Rotation.Levels;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Rotation.LevelEditor
{
    public sealed class RotationLevelEditorWindow : EditorWindow
    {
        [SerializeField] private RotationLevelWorkspace workspace;
        [SerializeField] private string savedState, diskText, appliedState;
        [SerializeField] private bool draftStorageInitialized;
        [SerializeField] private int levelIndex, phaseIndex, brushSize = 1, generatorSource, previewColor;
        [SerializeField] private RotationPhaseCountMode phaseCountMode;
        [SerializeField] private int customPhaseCount = 7, rangeFirst = 1, rangeLast = 1, appendCount = 1;
        [SerializeField] private bool allowExpansion, appendCustom;
        [SerializeField] private bool brushEnabled, erase;
        [SerializeField] private bool axisEditing;
        [SerializeField] private int axisPreviewTurn;
        private bool axisPaintAdd;
        private static readonly string[] TurnNames = { "0°", "逆时针90°", "180°", "逆时针270°" };
        private ReorderableList levelList, phaseList;
        private Vector2 levelScroll, phaseScroll, propertiesScroll, validationScroll;
        private RotationContourTemplate[] templates;
        private Sprite[] sprites;
        private Sprite axis, pivot;
        private bool phaseFocused, painting;
        private int paintControl;
        private int paintUndoGroup;
        private RotationCell? lastPaint;
        private string status, error;
        private bool hasPendingApplication;
        private RotationLevelValidation validation;
        private RotationLevelDocument previewDocument;
        private RotationPhaseConfig[] previewPhases;
        private int previewIndex, previewLevelIndex;
        private string previewLevelId, previewPhaseId, previewBaseState;
        private bool showValidation = true;

        private RotationLevelDocument Document => workspace.document;
        private RotationLevelConfig Level => Document.levels[levelIndex];
        private RotationPhaseConfig Phase => Level.phases[phaseIndex];
        private int DesiredPhaseCount => RotationLevelEditorStorage.ResolvePhaseCount(phaseCountMode, levelIndex + 1, Level.phases.Length, customPhaseCount);
        private static string NewId(string prefix) => prefix + "-" + Guid.NewGuid().ToString("N");

        [MenuItem("MiniGameKit/Rotation/Level Editor")]
        public static void Open() => GetWindow<RotationLevelEditorWindow>("Rotation 关卡");
        private void OnEnable()
        {
            minSize = new Vector2(1050, 690);
            saveChangesMessage = "关卡草稿有未保存的修改，是否保存草稿？保存草稿不会应用到正式游戏。";
            Undo.undoRedoPerformed += OnUndo;
            try
            {
                templates = RotationLevelEditorStorage.LoadTemplates();
                string root = "Assets/YooAssets/DefaultPackage/UI/Block/";
                sprites = new[] { "lightblue", "deepblue", "orange", "yellow", "green", "purple", "pink" }
                    .Select(c => AssetDatabase.LoadAssetAtPath<Sprite>(root + "sq_" + c + ".png")).ToArray();
                axis = AssetDatabase.LoadAssetAtPath<Sprite>(root + "sq_center.png");
                pivot = AssetDatabase.LoadAssetAtPath<Sprite>(root + "sq_gear.png");
                if (workspace == null || (!draftStorageInitialized && File.Exists(RotationLevelEditorStorage.DraftPath))) Reload();
                else
                {
                    if (appliedState == null) appliedState = JsonUtility.ToJson(RotationLevelJson.Parse(diskText));
                    Changed();
                }
                draftStorageInitialized = true;
            }
            catch (Exception e) { error = e.Message; }
        }
        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndo;
            if (painting) GUIUtility.hotControl = 0;
            painting = false;
        }
        private void OnDestroy() { if (workspace != null) DestroyImmediate(workspace); }
        private void OnUndo()
        {
            if (painting) { painting = false; GUIUtility.hotControl = 0; }
            previewDocument = null; previewPhases = null; Changed();
        }
        private void Changed()
        {
            if (workspace?.document == null) return;
            levelIndex = Mathf.Clamp(levelIndex, 0, Document.levels.Length - 1);
            phaseIndex = Mathf.Clamp(phaseIndex, 0, Level.phases.Length - 1);
            validation = RotationLevelValidator.Validate(Document);
            string currentState = JsonUtility.ToJson(Document);
            hasUnsavedChanges = currentState != savedState;
            hasPendingApplication = currentState != appliedState;
            levelList = null; phaseList = null; Repaint();
        }
        private void Edit(string name, Action action)
        {
            Undo.RecordObject(workspace, name); action(); EditorUtility.SetDirty(workspace);
            previewDocument = null; previewPhases = null; Changed();
        }
        private void Reload()
        {
            var applied = RotationLevelEditorStorage.Load();
            bool hasDraft = File.Exists(RotationLevelEditorStorage.DraftPath);
            var loaded = hasDraft ? RotationLevelEditorStorage.LoadDraft() : applied.Clone();
            if (workspace == null) { workspace = CreateInstance<RotationLevelWorkspace>(); workspace.hideFlags = HideFlags.HideAndDontSave; }
            Undo.ClearUndo(workspace); workspace.document = loaded;
            diskText = File.ReadAllText(RotationLevelEditorStorage.AbsolutePath, Encoding.UTF8);
            savedState = JsonUtility.ToJson(loaded); appliedState = JsonUtility.ToJson(applied);
            error = null; status = hasDraft ? "已载入编辑草稿；应用此关 / 全部应用才会更新正式游戏。" : "已从正式配置建立工作副本；可保存草稿后继续编辑。";
            previewDocument = null; previewPhases = null; Changed();
        }
        private bool Save()
        {
            try
            {
                RotationLevelEditorStorage.SaveDraft(Document);
                savedState = JsonUtility.ToJson(Document); hasUnsavedChanges = false; error = null;
                status = "草稿已保存，关闭或重开编辑器可继续编辑；正式游戏配置未改变。"; return true;
            }
            catch (Exception e) { error = e.Message; return false; }
        }
        private void Apply(bool all)
        {
            try
            {
                var applied = all ? Document.Clone() : RotationLevelEditorStorage.MergeLevel(RotationLevelJson.Parse(diskText), Level);
                RotationLevelValidator.Validate(applied).ThrowIfInvalid();
                if (!Save()) return;
                RotationLevelEditorStorage.Save(applied, diskText);
                diskText = File.ReadAllText(RotationLevelEditorStorage.AbsolutePath, Encoding.UTF8);
                appliedState = JsonUtility.ToJson(applied); Changed(); error = null;
                status = all ? "全部关卡已应用到正式配置，下次加载生效。" : Level.name + "已应用，其他关卡的正式配置保持原样；下次加载生效。";
            }
            catch (Exception e) { error = e.Message; }
        }
        public override void SaveChanges() { if (Save()) base.SaveChanges(); }
        public override void DiscardChanges() { Reload(); base.DiscardChanges(); }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                using (new EditorGUI.DisabledScope(workspace?.document == null))
                {
                    if (GUILayout.Button(new GUIContent("保存草稿", "保存编辑草稿；不会更新正式游戏配置"), EditorStyles.toolbarButton)) Save();
                    if (GUILayout.Button(new GUIContent("应用此关", "按关卡ID更新正式配置中的此关；新关追加到末尾，其他关卡与顺序不变"), EditorStyles.toolbarButton)) Apply(false);
                    if (GUILayout.Button(new GUIContent("全部应用", "将整份草稿应用到正式配置，包括关卡排序、增加和删除"), EditorStyles.toolbarButton)) Apply(true);
                }
                if (GUILayout.Button("重新载入", EditorStyles.toolbarButton) && (!hasUnsavedChanges || EditorUtility.DisplayDialog("重新载入草稿", "放弃窗口中未保存的修改并重新载入草稿？", "重新载入", "取消"))) Try(Reload);
                if (GUILayout.Button("导入 JSON / JS", EditorStyles.toolbarButton)) Import();
                using (new EditorGUI.DisabledScope(workspace?.document == null))
                    if (GUILayout.Button("识图工具", EditorStyles.toolbarButton)) RotationImageWindow.Open(this);
                if (GUILayout.Button("校验", EditorStyles.toolbarButton) && workspace != null)
                { Changed(); error = null; showValidation = true; status = "校验完成：" + validation.Errors.Count + "个错误，" + validation.Warnings.Count + "条警告。"; }
                GUILayout.FlexibleSpace(); GUILayout.Label((hasUnsavedChanges ? "● 草稿未保存" : "草稿已保存") + (hasPendingApplication ? " · 待应用" : " · 已应用"), EditorStyles.miniLabel);
            }
            if (workspace?.document == null) { EditorGUILayout.HelpBox(error ?? "关卡数据尚未加载", MessageType.Error); return; }
            if (templates == null) { EditorGUILayout.HelpBox(error ?? "母版未加载，请重新打开窗口", MessageType.Error); return; }
            HandlePaste(); HandleKeys();
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawLists();
                using (new EditorGUILayout.VerticalScope(GUILayout.MinWidth(340), GUILayout.ExpandWidth(true))) DrawCanvas();
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(310))) DrawProperties();
            }
            if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Error);
            else if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, MessageType.Info);
        }
        private void Try(Action action) { try { action(); error = null; } catch (Exception e) { error = e.Message; } }
        private void Import()
        {
            string path = EditorUtility.OpenFilePanel("导入v5关卡数据", "", ""); if (string.IsNullOrEmpty(path)) return;
            Try(() =>
            {
                var imported = RotationLevelJson.Parse(File.ReadAllText(path, Encoding.UTF8), true);
                RotationLevelValidator.Validate(imported).ThrowIfInvalid();
                if (workspace == null)
                {
                    workspace = CreateInstance<RotationLevelWorkspace>(); workspace.hideFlags = HideFlags.HideAndDontSave;
                    diskText = File.Exists(RotationLevelEditorStorage.AbsolutePath) ? File.ReadAllText(RotationLevelEditorStorage.AbsolutePath, Encoding.UTF8) : null;
                }
                Edit("导入关卡", () => { workspace.document = imported; levelIndex = phaseIndex = 0; });
                status = "已导入工作副本；保存草稿后可继续编辑，应用此关 / 全部应用后才更新正式游戏。";
            });
        }
        private void BuildLists()
        {
            if (levelList == null)
            {
                levelList = new ReorderableList(Document.levels.ToList(), typeof(RotationLevelConfig), true, true, false, false) { index = levelIndex, elementHeight = 28 };
                levelList.drawHeaderCallback = r => GUI.Label(r, "关卡（" + Document.levels.Length + "）");
                levelList.drawElementCallback = (r, i, a, f) => GUI.Label(r, (i + 1) + ". " + Document.levels[i].name + "  / " + Document.levels[i].phases.Length + "阶");
                levelList.onSelectCallback = l => { levelIndex = l.index; phaseIndex = 0; phaseFocused = false; phaseList = null; previewPhases = null; Repaint(); };
                levelList.onReorderCallbackWithDetails = (l, from, to) => Edit("关卡排序", () => { workspace.document.levels = ((List<RotationLevelConfig>)l.list).ToArray(); levelIndex = to; });
            }
            if (phaseList == null)
            {
                phaseList = new ReorderableList(Level.phases.ToList(), typeof(RotationPhaseConfig), true, true, false, false) { index = phaseIndex, elementHeight = 28 };
                phaseList.drawHeaderCallback = r => GUI.Label(r, "当前关阶段（" + Level.phases.Length + "）");
                phaseList.drawElementCallback = (r, i, a, f) => GUI.Label(r, (i + 1) + ". " + Level.phases[i].name + " / " + Level.phases[i].cells.Length + "格");
                phaseList.onSelectCallback = l => { phaseIndex = l.index; phaseFocused = true; previewPhases = null; previewSingle = false; Repaint(); };
                phaseList.onReorderCallbackWithDetails = (l, from, to) => Edit("阶段排序", () => { Level.phases = ((List<RotationPhaseConfig>)l.list).ToArray(); phaseIndex = to; });
            }
        }
        private void DrawLists()
        {
            BuildLists();
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(225)))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("新增关")) Edit("新增关卡", () =>
                    {
                        var id = NewId("level");
                        var p = new RotationPhaseConfig { id = NewId("phase"), name = "阶段1", style = "geometry", goal = 40, drops = 24 };
                        workspace.document.levels = Document.levels.Concat(new[] { new RotationLevelConfig { id = id, name = "第" + (Document.levels.Length + 1) + "关", phases = new[] { p } } }).ToArray();
                        levelIndex = Document.levels.Length - 1; phaseIndex = 0;
                    });
                    if (GUILayout.Button("复制")) Edit("复制关卡", () =>
                    {
                        var copy = Level.Clone(); copy.id = NewId("level"); copy.name += " 副本";
                        foreach (var p in copy.phases) p.id = NewId("phase");
                        workspace.document.levels = Document.levels.Concat(new[] { copy }).ToArray(); levelIndex = Document.levels.Length - 1; phaseIndex = 0;
                    });
                    using (new EditorGUI.DisabledScope(Document.levels.Length <= 1))
                        if (GUILayout.Button("删除")) Edit("删除关卡", () => workspace.document.levels = Document.levels.Where((_, i) => i != levelIndex).ToArray());
                }
                // List callbacks may invalidate the cached lists; keep the current references for this GUI event.
                BuildLists(); var currentLevels = levelList;
                levelScroll = EditorGUILayout.BeginScrollView(levelScroll, GUILayout.Height(Mathf.Max(155, (position.height - 210) * .48f)));
                currentLevels.DoLayoutList(); EditorGUILayout.EndScrollView();
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("新增阶段")) AddPhase(false);
                    if (GUILayout.Button("复制")) AddPhase(true);
                    using (new EditorGUI.DisabledScope(Level.phases.Length <= 1))
                        if (GUILayout.Button("删除")) Edit("删除阶段", () => Level.phases = Level.phases.Where((_, i) => i != phaseIndex).ToArray());
                }
                BuildLists(); var currentPhases = phaseList;
                phaseScroll = EditorGUILayout.BeginScrollView(phaseScroll, GUILayout.ExpandHeight(true)); currentPhases.DoLayoutList(); EditorGUILayout.EndScrollView();
                GUILayout.Label("拖拽调整顺序 · Alt+↑ / ↓微调", EditorStyles.miniLabel);
            }
        }
        private void AddPhase(bool copy) => Edit(copy ? "复制阶段" : "新增阶段", () =>
        {
            var p = copy ? Phase.Clone() : new RotationPhaseConfig { style = "geometry", goal = Level.Goal, drops = Level.Drops };
            p.id = NewId("phase"); p.name = "阶段" + (Level.phases.Length + 1);
            Level.phases = Level.phases.Concat(new[] { p }).ToArray(); phaseIndex = Level.phases.Length - 1; phaseFocused = true;
        });
        private void HandleKeys()
        {
            var e = Event.current;
            if (EditorGUIUtility.editingTextField || e.type != EventType.KeyDown || !e.alt || (e.keyCode != KeyCode.UpArrow && e.keyCode != KeyCode.DownArrow)) return;
            int delta = e.keyCode == KeyCode.UpArrow ? -1 : 1;
            if (phaseFocused && phaseIndex + delta >= 0 && phaseIndex + delta < Level.phases.Length)
                Edit("阶段排序", () => { var list = Level.phases.ToList(); var p = list[phaseIndex]; list.RemoveAt(phaseIndex); phaseIndex += delta; list.Insert(phaseIndex, p); Level.phases = list.ToArray(); });
            else if (!phaseFocused && levelIndex + delta >= 0 && levelIndex + delta < Document.levels.Length)
                Edit("关卡排序", () => { var list = Document.levels.ToList(); var l = list[levelIndex]; list.RemoveAt(levelIndex); levelIndex += delta; list.Insert(levelIndex, l); workspace.document.levels = list.ToArray(); });
            e.Use();
        }
        private void DrawCanvas()
        {
            GUILayout.Label(Level.name + " · " + Phase.name, EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                bool nextBrush = GUILayout.Toggle(brushEnabled && !axisEditing, "笔刷", "Button");
                bool nextErase = GUILayout.Toggle(erase && !axisEditing, "擦除", "Button");
                if (nextBrush != (brushEnabled && !axisEditing)) { brushEnabled = nextBrush; if (nextBrush) axisEditing = false; }
                if (nextErase != (erase && !axisEditing)) { erase = nextErase; if (nextErase) { brushEnabled = true; axisEditing = false; } }
                brushSize = new[] { 1, 3, 5 }[EditorGUILayout.Popup(Array.IndexOf(new[] { 1, 3, 5 }, brushSize), new[] { "1×1", "3×3", "5×5" }, GUILayout.Width(65))];
                previewColor = EditorGUILayout.Popup(previewColor, new[] { "青", "蓝", "橙", "黄", "绿", "紫", "粉" }, GUILayout.Width(55));
            }
            int conflicts = AxisConflicts();
            using (new EditorGUILayout.HorizontalScope())
            {
                axisEditing = GUILayout.Toggle(axisEditing, new GUIContent("编辑转轴", "点击格子添加或移除转轴格（范围 -3～3）；编辑后转轴变为自定义"), "Button");
                GUILayout.Label("预览方向", GUILayout.Width(52));
                axisPreviewTurn = EditorGUILayout.Popup(axisPreviewTurn, TurnNames, GUILayout.Width(90));
                using (new EditorGUI.DisabledScope(conflicts == 0))
                    if (GUILayout.Button(new GUIContent("移除冲突轮廓格" + (conflicts > 0 ? "（" + conflicts + "）" : ""), "从本关所有阶段移除与当前转轴障碍重叠的轮廓格")))
                        StripAxisConflicts("移除冲突轮廓格");
            }
            float side = Mathf.Max(260, Mathf.Min(position.width - 565, position.height - 280));
            Rect area = GUILayoutUtility.GetRect(side, side, GUILayout.ExpandWidth(true));
            Rect rect = new Rect(area.center.x - side / 2, area.y, side, side);
            RotationGridPreview.Draw(rect, Phase.cells, sprites?[previewColor], axis, Level, axisPreviewTurn, axisEditing, pivot);
            Paint(rect);
            var m = RotationContourGenerator.ComputeMetrics(Phase.cells);
            GUILayout.Label(m.CellCount + "格  ·  转轴 " + RotationLevelEditorStorage.AxisLabel(Level)
                + (conflicts > 0 ? "（红色为冲突格）" : "") + "  ·  坐标 -6～6", EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("识图工具", "导入或粘贴图片，生成13×13轮廓"))) RotationImageWindow.Open(this);
                if (GUILayout.Button("特征外扩一步")) PreviewSingle(RotationLevelEditorStorage.StripAxis(RotationContourGenerator.Expand(Phase.cells, Phase.cells.Length + 6), Level));
                if (GUILayout.Button("清空")) Edit("清空轮廓", () => Phase.cells = Array.Empty<RotationCell>());
                if (GUILayout.Button("填充外框")) Edit("填充外框", () =>
                    Phase.cells = RotationLevelEditorStorage.StripAxis(Enumerable.Range(-3, 7).SelectMany(y => Enumerable.Range(-3, 7).Select(x => new RotationCell(x, y))).Where(c => Math.Max(Math.Abs(c.x), Math.Abs(c.y)) == 3).ToArray(), Level));
            }
            DrawValidation();
        }
        private void DrawValidation()
        {
            if (validation == null) return;
            showValidation = EditorGUILayout.Foldout(showValidation, "校验：" + validation.Errors.Count + "个错误 / " + validation.Warnings.Count + "条警告", true);
            if (!showValidation || validation.Errors.Count + validation.Warnings.Count == 0) return;
            using (var scroll = new EditorGUILayout.ScrollViewScope(validationScroll, GUILayout.Height(130)))
            {
                validationScroll = scroll.scrollPosition;
                foreach (var entry in validation.Errors.Select(message => (message, MessageType.Error))
                    .Concat(validation.Warnings.Select(message => (message, MessageType.Warning))))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.HelpBox(entry.message, entry.Item2);
                        var match = System.Text.RegularExpressions.Regex.Match(entry.message, @"^第(\d+)关(?: / 阶段(\d+))?");
                        if (match.Success && GUILayout.Button("定位", GUILayout.Width(42)))
                        {
                            levelIndex = Mathf.Clamp(int.Parse(match.Groups[1].Value) - 1, 0, Document.levels.Length - 1);
                            phaseIndex = match.Groups[2].Success ? Mathf.Clamp(int.Parse(match.Groups[2].Value) - 1, 0, Level.phases.Length - 1) : 0;
                            phaseFocused = match.Groups[2].Success; levelList = phaseList = null; ClearPreview(); Repaint();
                        }
                    }
                }
            }
        }
        private void Paint(Rect rect)
        {
            var e = Event.current; paintControl = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition))
            {
                GUIUtility.hotControl = paintControl; painting = true; lastPaint = null;
                Undo.IncrementCurrentGroup(); paintUndoGroup = Undo.GetCurrentGroup();
                Undo.RegisterCompleteObjectUndo(workspace, axisEditing ? "绘制转轴" : "绘制轮廓");
            }
            if (painting && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && rect.Contains(e.mousePosition))
            {
                int x = Mathf.FloorToInt((e.mousePosition.x - rect.x) / rect.width * 13) - 6;
                int y = 6 - Mathf.FloorToInt((e.mousePosition.y - rect.y) / rect.height * 13);
                var c = new RotationCell(x, y);
                if (axisEditing && (!lastPaint.HasValue || !lastPaint.Value.Equals(c)))
                {
                    PaintAxis(c, !lastPaint.HasValue); lastPaint = c;
                }
                else if (!lastPaint.HasValue || !lastPaint.Value.Equals(c))
                {
                    var set = new HashSet<RotationCell>(Phase.cells); int half = brushEnabled ? brushSize / 2 : 0;
                    var blocked = new HashSet<RotationCell>(Level.AxisCells(0));
                    bool remove = brushEnabled ? erase : set.Contains(c);
                    for (int dy = -half; dy <= half; dy++) for (int dx = -half; dx <= half; dx++)
                    {
                        var p = new RotationCell(x + dx, y + dy);
                        if (p.x == 0 && p.y == 0 || Math.Abs(p.x) > 6 || Math.Abs(p.y) > 6) continue;
                        if (remove) set.Remove(p);
                        else if (!blocked.Contains(p)) set.Add(p);
                    }
                    Phase.cells = RotationContourGenerator.Sanitize(set); lastPaint = c;
                    previewPhases = null; previewDocument = null; EditorUtility.SetDirty(workspace); Changed();
                }
                e.Use();
            }
            if (painting && (e.type == EventType.MouseUp || e.type == EventType.Ignore))
            { painting = false; GUIUtility.hotControl = 0; Undo.CollapseUndoOperations(paintUndoGroup); if (e.type == EventType.MouseUp) e.Use(); }
            if ((e.type == EventType.DragUpdated || e.type == EventType.DragPerform) && rect.Contains(e.mousePosition) && DragAndDrop.paths.Length > 0)
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                if (e.type == EventType.DragPerform) { DragAndDrop.AcceptDrag(); RotationImageWindow.Open(this, DragAndDrop.paths[0]); }
                e.Use();
            }
        }
        /// <summary>Toggles one shaft cell. The clicked cell is in the previewed orientation; storage stays in the initial one.</summary>
        private void PaintAxis(RotationCell shown, bool strokeStart)
        {
            var cell = shown;
            for (int i = 0; i < (axisPreviewTurn % 4 + 4) % 4; i++) cell = new RotationCell(cell.y, -cell.x);
            int r = RotationAxisGeometry.CustomRadius;
            if (Math.Abs(cell.x) > r || Math.Abs(cell.y) > r) return;
            var current = new List<RotationCell>(Level.HasCustomAxis ? Level.axisCells ?? Array.Empty<RotationCell>() : Level.AxisCells(0));
            if (strokeStart) axisPaintAdd = !current.Contains(cell);
            if (axisPaintAdd == current.Contains(cell)) return;
            if (axisPaintAdd) current.Add(cell); else current.Remove(cell);
            Level.axisShape = RotationAxisGeometry.Custom;
            // Always assign a new array: the level caches turned cells by array reference.
            Level.axisCells = current.OrderByDescending(c => c.y).ThenBy(c => c.x).ToArray();
            previewPhases = null; previewDocument = null; EditorUtility.SetDirty(workspace); Changed();
        }
        private int AxisConflicts()
        {
            var blocked = new HashSet<RotationCell>(Level.AxisCells(0)) { new RotationCell(0, 0) };
            return Level.phases.Sum(p => p.cells?.Count(blocked.Contains) ?? 0);
        }
        private void StripAxisConflicts(string undoName) => Edit(undoName, () =>
        {
            int removed = 0;
            foreach (var phase in Level.phases)
            {
                var kept = RotationLevelEditorStorage.StripAxis(phase.cells, Level);
                removed += phase.cells.Length - kept.Length; phase.cells = kept;
            }
            status = "已从各阶段移除" + removed + "个被转轴占用的轮廓格（可撤销）";
        });
        private void TransformAxis(string undoName, Func<RotationCell, RotationCell> transform) => Edit(undoName, () =>
        {
            var cells = Level.AxisCells(0).Select(transform).OrderByDescending(c => c.y).ThenBy(c => c.x).ToArray();
            Level.axisShape = RotationAxisGeometry.Custom; Level.axisCells = cells;
        });
        private void DrawProperties()
        {
            using (var scroll = new EditorGUILayout.ScrollViewScope(propertiesScroll))
            {
                propertiesScroll = scroll.scrollPosition;
                EditorGUI.BeginChangeCheck();
                string ln = EditorGUILayout.TextField("关卡名称", Level.name);
                string pn = EditorGUILayout.TextField("阶段名称", Phase.name);
                string id = EditorGUILayout.TextField("阶段 ID", Phase.id);
                int style = EditorGUILayout.Popup("风格", Phase.style == "object" ? 1 : 0, new[] { "经典几何", "实物轮廓" });
                EditorGUILayout.LabelField("整关目标格数（自动）", Level.TargetCount.ToString());
                EditorGUILayout.LabelField("当前图案格数", Phase.cells.Length.ToString());
                int goal = Level.Goal, drops = EditorGUILayout.IntField("整关投放次数", Level.Drops);
                if (EditorGUI.EndChangeCheck()) Edit("修改关卡属性", () => { Level.name = ln; Phase.name = pn; Phase.id = id; Phase.style = style == 1 ? "object" : "geometry"; Level.SetBudget(goal, drops); });
                EditorGUILayout.Space(); GUILayout.Label("转轴", EditorStyles.boldLabel);
                var axisNames = RotationAxisGeometry.DisplayNames.Concat(new[] { RotationAxisGeometry.DisplayName(RotationAxisGeometry.Custom) }).ToArray();
                int axisIndex = Level.HasCustomAxis ? axisNames.Length - 1 : Mathf.Max(0, Array.IndexOf(RotationAxisGeometry.Shapes, Level.axisShape));
                int axisChoice = EditorGUILayout.Popup(new GUIContent("转轴形状", "转轴以原点为中心随结构一起旋转；轮廓只需避开初始转轴障碍格与中心点"), axisIndex, axisNames);
                if (axisChoice != axisIndex)
                {
                    if (axisChoice == axisNames.Length - 1)
                    {
                        var start = Level.AxisCells(0);
                        Edit("自定义转轴", () => { Level.axisCells = (RotationCell[])start.Clone(); Level.axisShape = RotationAxisGeometry.Custom; });
                        axisEditing = true; status = "已从当前形状开始自定义；在画布上点击格子增删转轴格。";
                    }
                    else SetAxisShape(RotationAxisGeometry.Shapes[axisChoice]);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("逆时针转90°", "改变转轴初始方向（结果为自定义转轴）"))) TransformAxis("旋转转轴", c => new RotationCell(-c.y, c.x));
                    if (GUILayout.Button(new GUIContent("左右镜像", "结果为自定义转轴"))) TransformAxis("镜像转轴", c => new RotationCell(-c.x, c.y));
                }
                EditorGUILayout.LabelField("转轴格数", Level.AxisCells(0).Length.ToString(), EditorStyles.miniLabel);
                EditorGUILayout.LabelField("关卡 ID", Level.id, EditorStyles.miniLabel);
                EditorGUILayout.Space(); GUILayout.Label("程序化阶段生成", EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                var sources = new[] { "本关终态（空白时取母版）", "本关最后阶段", "当前选中阶段" }.Concat(templates.Select(t => "[母版] " + t.name)).ToArray();
                generatorSource = EditorGUILayout.Popup("终态来源", generatorSource, sources);
                phaseCountMode = (RotationPhaseCountMode)EditorGUILayout.Popup("阶段数量", (int)phaseCountMode,
                    new[] { "保持当前（" + Level.phases.Length + "）", "使用建议（" + RotationContourGenerator.PhaseCountForLevel(levelIndex + 1) + "）", "自定义" });
                if (phaseCountMode == RotationPhaseCountMode.Custom || appendCustom) customPhaseCount = EditorGUILayout.IntField("自定义阶段数", customPhaseCount);
                allowExpansion = EditorGUILayout.Toggle("允许扩展终态轮廓", allowExpansion);
                if (EditorGUI.EndChangeCheck()) ClearPreview();
                if (GUILayout.Button("生成本关阶段预览")) Try(GenerateCurrent);
                EditorGUILayout.Space(); GUILayout.Label("批量重新生成（各关终态）", EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                rangeFirst = EditorGUILayout.IntField("起始关号", rangeFirst);
                rangeLast = EditorGUILayout.IntField("结束关号", rangeLast);
                if (EditorGUI.EndChangeCheck()) ClearPreview();
                if (GUILayout.Button("生成所选范围预览")) Try(() =>
                {
                    ClearPreview();
                    SetDocumentPreview(RotationLevelEditorStorage.GenerateRange(Document, rangeFirst - 1, rangeLast - 1,
                        phaseCountMode, customPhaseCount, allowExpansion), rangeFirst - 1);
                });
                EditorGUILayout.Space(); GUILayout.Label("追加新关卡（轮换母版）", EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                appendCount = EditorGUILayout.IntField("新增关卡数", appendCount);
                appendCustom = EditorGUILayout.Toggle("使用自定义阶段数", appendCustom);
                if (EditorGUI.EndChangeCheck()) ClearPreview();
                if (GUILayout.Button("生成追加关卡预览")) Try(() =>
                {
                    ClearPreview();
                    SetDocumentPreview(RotationLevelEditorStorage.AppendLevels(Document, templates, appendCount,
                        appendCustom ? RotationPhaseCountMode.Custom : RotationPhaseCountMode.Suggested, customPhaseCount, allowExpansion), Document.levels.Length);
                });
                if (previewPhases != null || previewDocument != null) DrawGenerationPreview();
                EditorGUILayout.HelpBox("生成结果先预览，采用后更新草稿。保存草稿不会修改游戏；应用此关 / 全部应用才写入正式配置，下次加载生效。", MessageType.Info);
            }
        }
        private void SetAxisShape(string shape) => Edit("修改转轴形状", () =>
        {
            Level.axisShape = shape; Level.axisCells = Array.Empty<RotationCell>(); int removed = 0;
            foreach (var phase in Level.phases)
            {
                var kept = RotationLevelEditorStorage.StripAxis(phase.cells, Level);
                removed += phase.cells.Length - kept.Length; phase.cells = kept;
            }
            status = "转轴改为" + RotationAxisGeometry.DisplayName(shape) + (removed > 0 ? "，已从各阶段移除" + removed + "个被转轴占用的轮廓格（可撤销）" : "");
        });
        private void GenerateCurrent()
        {
            ClearPreview();
            var final = Level.phases.Last(); var template = templates[levelIndex % templates.Length];
            RotationCell[] cells; string style, shape;
            if (generatorSource == 1 || generatorSource == 2)
            { var p = generatorSource == 1 ? final : Phase; cells = p.cells; style = p.style; shape = p.name; }
            else if (generatorSource >= 3)
            { var t = templates[generatorSource - 3]; cells = t.cells; style = t.style; shape = t.name; }
            else
            { bool preserve = final.cells.Length > 0; cells = preserve ? final.cells : template.cells; style = preserve ? final.style : template.style; shape = preserve ? final.name : template.name; }
            SetGeneratedPreview(RotationContourGenerator.GeneratePhases(cells, DesiredPhaseCount, shape, allowExpansion), style);
        }
        private void ClearPreview()
        { previewDocument = null; previewPhases = null; previewSingle = false; previewBaseState = null; }
        private void SetDocumentPreview(RotationLevelDocument document, int first)
        {
            previewDocument = document; previewPhases = null; previewSingle = false;
            previewLevelIndex = first; previewIndex = 0; previewBaseState = JsonUtility.ToJson(Document); Repaint();
        }
        private void SetGeneratedPreview(RotationContourGenerator.GeneratedPhase[] generated, string style)
        {
            var phases = RotationLevelEditorStorage.CreatePhases(Level, generated, style, Level.Goal, Level.Drops);
            previewDocument = null; previewLevelId = Level.id; previewIndex = 0; previewSingle = false;
            previewPhases = phases; previewBaseState = JsonUtility.ToJson(Document); Repaint();
        }
        private void PreviewSingle(RotationCell[] cells)
        {
            previewDocument = null; previewLevelId = Level.id; previewPhaseId = Phase.id; previewIndex = 0;
            var phase = Phase.Clone(); phase.cells = cells; previewPhases = new[] { phase };
            // Single-result preview updates only this existing stage, retaining its ID.
            previewSingle = true; previewBaseState = JsonUtility.ToJson(Document);
        }
        private bool previewSingle;
        private void DrawGenerationPreview()
        {
            RotationPhaseConfig[] phases;
            int index;
            var previewAxis = Level;
            if (previewDocument != null)
            {
                var levels = previewDocument.levels;
                if (levels == null || levels.Length == 0) { EditorGUILayout.HelpBox("没有可预览的关卡", MessageType.Info); return; }
                int li = Mathf.Clamp(previewLevelIndex, 0, levels.Length - 1);
                li = Mathf.Clamp(EditorGUILayout.IntSlider("预览关卡", li + 1, 1, levels.Length), 1, levels.Length) - 1;
                if (li != previewLevelIndex) previewIndex = 0;
                previewLevelIndex = li;
                phases = levels[li].phases; previewAxis = levels[li];
                if (phases == null || phases.Length == 0) { EditorGUILayout.HelpBox("当前关卡没有可预览的阶段", MessageType.Info); return; }
                int pi = Mathf.Clamp(previewIndex, 0, phases.Length - 1);
                index = Mathf.Clamp(EditorGUILayout.IntSlider("预览阶段", pi + 1, 1, phases.Length), 1, phases.Length) - 1;
                previewIndex = index;
            }
            else
            {
                phases = previewPhases;
                if (phases == null || phases.Length == 0) { EditorGUILayout.HelpBox("没有可预览的阶段", MessageType.Info); return; }
                previewIndex = Mathf.Clamp(previewIndex, 0, phases.Length - 1);
                index = previewIndex = Mathf.Clamp(EditorGUILayout.IntSlider("预览阶段", previewIndex + 1, 1, phases.Length), 1, phases.Length) - 1;
            }
            var area = GUILayoutUtility.GetRect(245, 245); var rect = new Rect(area.x, area.y, 245, 245);
            RotationGridPreview.Draw(rect, phases[index].cells, sprites?[previewColor], axis, previewAxis);
            var original = previewDocument != null ? Document.levels.FirstOrDefault(l => l.id == previewDocument.levels[previewLevelIndex].id) : Level;
            GUILayout.Label(previewSingle ? "替换当前阶段轮廓" : "原" + (original?.phases.Length ?? 0) + "阶段 → 新" + phases.Length + "阶段");
            var oldCells = previewSingle ? Phase.cells : original?.phases.LastOrDefault()?.cells;
            bool sameContour = oldCells != null && new HashSet<RotationCell>(oldCells).SetEquals(phases.Last().cells);
            GUILayout.Label(sameContour ? "终态轮廓未改变" : "终态轮廓有变化（或新增）");
            if (previewDocument != null) GUILayout.Label("总关卡数：" + Document.levels.Length + " → " + previewDocument.levels.Length);
            GUILayout.Label(string.Join(" → ", phases.Select(p => p.cells.Length + "格")), EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("采用预览", "只更新工作草稿；正式生效请点击应用此关或全部应用")))
                {
                    if (previewBaseState != JsonUtility.ToJson(Document) || (previewDocument == null &&
                        (previewLevelId != Level.id || previewSingle && previewPhaseId != Phase.id)))
                    { ClearPreview(); error = "草稿或预览目标已变化，请重新生成预览。"; return; }
                    if (previewDocument != null)
                    {
                        var doc = previewDocument; int selected = previewLevelIndex;
                        Edit("批量生成关卡", () => { workspace.document = doc; levelIndex = selected; phaseIndex = 0; });
                        error = null; status = "批量预览已采用到草稿；请点击“全部应用”使整批修改生效。";
                    }
                    else if (previewLevelId == Level.id)
                    {
                        var ps = previewPhases; bool single = previewSingle;
                        Edit("应用生成阶段", () => { if (single) Phase.cells = ps[0].cells; else { Level.phases = ps; phaseIndex = 0; } });
                    }
                    previewSingle = false;
                }
                if (GUILayout.Button("取消")) ClearPreview();
            }
        }
        internal bool MatchesImageTarget(string expectedLevelId, string expectedPhaseId) =>
            workspace?.document != null && Level.id == expectedLevelId && Phase.id == expectedPhaseId;

        internal string ImageTargetLabel => Level.name + " · " + Phase.name;
        internal RotationLevelConfig SelectedLevelConfig => workspace?.document != null ? Level : null;

        public bool ApplyImage(RotationCell[] cells, int mode, string expectedLevelId, string expectedPhaseId, out string applyError)
        {
            applyError = null;
            try
            {
                if (!MatchesImageTarget(expectedLevelId, expectedPhaseId)) throw new InvalidOperationException("选中关卡或阶段已变化，请从当前阶段重新打开识图工具");
                if (cells == null || cells.Length == 0) throw new InvalidOperationException("图片未生成有效轮廓");
                if (mode == 2) { ClearPreview(); SetGeneratedPreview(RotationContourGenerator.GeneratePhases(cells, DesiredPhaseCount, Level.phases.Last().name, allowExpansion), "object"); error = null; return true; }
                cells = RotationLevelEditorStorage.StripAxis(cells, Level);
                if (cells.Length == 0) throw new InvalidOperationException("移除转轴占用格后轮廓为空");
                Edit("应用图片轮廓", () =>
                {
                    if (mode == 1) { var p = Phase.Clone(); p.id = NewId("phase"); p.name = "阶段" + (Level.phases.Length + 1); Level.phases = Level.phases.Concat(new[] { p }).ToArray(); phaseIndex = Level.phases.Length - 1; }
                    Phase.cells = (RotationCell[])cells.Clone(); Phase.style = "object";
                });
                error = null; return true;
            }
            catch (Exception e) { error = applyError = e.Message; return false; }
        }
        public string SelectedLevelId => Level.id;
        public string SelectedPhaseId => Phase.id;
        private void HandlePaste()
        {
            var e = Event.current;
            if (EditorGUIUtility.editingTextField || e.commandName != "Paste") return;
            if (e.type == EventType.ValidateCommand) e.Use();
            else if (e.type == EventType.ExecuteCommand) { RotationImageWindow.Open(this, paste: true); e.Use(); }
        }
    }

    internal static class RotationGridPreview
    {
        /// <summary>
        /// Draws the outline with the shaft in the requested orientation; the rest of its four-turn sweep is tinted
        /// orange and outline cells inside the sweep are marked red.
        /// </summary>
        public static void Draw(Rect rect, RotationCell[] cells, Sprite fill, Sprite axis, RotationLevelConfig level = null, int axisTurn = 0, bool axisEditing = false, Sprite pivot = null)
        {
            float side = Mathf.Min(rect.width, rect.height);
            rect = new Rect(rect.x + (rect.width - side) / 2, rect.y, side, side);
            EditorGUI.DrawRect(rect, new Color(.08f, .12f, .17f)); float size = rect.width / 13;
            var set = new HashSet<RotationCell>(cells ?? Array.Empty<RotationCell>());
            var shaft = new HashSet<RotationCell>(level?.AxisCells(axisTurn) ?? RotationAxisGeometry.Cells(RotationAxisGeometry.Point));
            var initialShaft = new HashSet<RotationCell>(level?.AxisCells(0) ?? RotationAxisGeometry.Cells(RotationAxisGeometry.Point)) { new RotationCell(0, 0) };
            int radius = RotationAxisGeometry.CustomRadius;
            for (int row = 0; row < 13; row++) for (int col = 0; col < 13; col++)
            {
                var c = new RotationCell(col - 6, 6 - row); var tile = new Rect(rect.x + col * size, rect.y + row * size, size, size);
                if (axisEditing && Math.Abs(c.x) <= radius && Math.Abs(c.y) <= radius) EditorGUI.DrawRect(tile, new Color(1, 1, 1, .06f));
                EditorGUI.DrawRect(new Rect(tile.x, tile.y, tile.width, 1), new Color(1, 1, 1, .12f));
                EditorGUI.DrawRect(new Rect(tile.x, tile.y, 1, tile.height), new Color(1, 1, 1, .12f));
                if (c.x == 0 && c.y == 0 && !shaft.Contains(c))
                    EditorGUI.DrawRect(new Rect(tile.center.x - size * .15f, tile.center.y - size * .15f, size * .3f, size * .3f), new Color(1, .6f, .15f, .8f));
                bool center = shaft.Contains(c);
                if (center || set.Contains(c))
                {
                    var sprite = center ? (c.x == 0 && c.y == 0 && pivot != null ? pivot : axis) : fill;
                    if (sprite != null)
                    {
                        var s = sprite.rect; float scale = Mathf.Min((size - 2) / s.width, (size - 2) / s.height);
                        var target = new Rect(tile.center.x - s.width * scale / 2, tile.center.y - s.height * scale / 2, s.width * scale, s.height * scale);
                        GUI.DrawTextureWithTexCoords(target, sprite.texture, new Rect(s.x / sprite.texture.width, s.y / sprite.texture.height, s.width / sprite.texture.width, s.height / sprite.texture.height));
                    }
                    else EditorGUI.DrawRect(new Rect(tile.x + 2, tile.y + 2, size - 4, size - 4), center ? new Color(1, .6f, .15f) : new Color(.2f, .8f, 1));
                    if (set.Contains(c) && initialShaft.Contains(c))
                        EditorGUI.DrawRect(new Rect(tile.x + 2, tile.y + 2, size - 4, size - 4), new Color(1, .15f, .15f, .55f));
                    if (!center)
                    {
                        Color line = new Color(.7f, .95f, 1);
                        if (!set.Contains(new RotationCell(c.x, c.y + 1))) EditorGUI.DrawRect(new Rect(tile.x, tile.y, size, 2), line);
                        if (!set.Contains(new RotationCell(c.x, c.y - 1))) EditorGUI.DrawRect(new Rect(tile.x, tile.yMax - 2, size, 2), line);
                        if (!set.Contains(new RotationCell(c.x - 1, c.y))) EditorGUI.DrawRect(new Rect(tile.x, tile.y, 2, size), line);
                        if (!set.Contains(new RotationCell(c.x + 1, c.y))) EditorGUI.DrawRect(new Rect(tile.xMax - 2, tile.y, 2, size), line);
                    }
                }
            }
            if (axisEditing)
            {
                // Editable shaft area boundary.
                var area = new Rect(rect.x + (6 - radius) * size, rect.y + (6 - radius) * size, (2 * radius + 1) * size, (2 * radius + 1) * size);
                Color edge = new Color(1, .6f, .15f, .9f);
                EditorGUI.DrawRect(new Rect(area.x, area.y, area.width, 2), edge); EditorGUI.DrawRect(new Rect(area.x, area.yMax - 2, area.width, 2), edge);
                EditorGUI.DrawRect(new Rect(area.x, area.y, 2, area.height), edge); EditorGUI.DrawRect(new Rect(area.xMax - 2, area.y, 2, area.height), edge);
            }
        }
    }
}
