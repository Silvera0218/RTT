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
        [SerializeField] private string savedState, diskText;
        [SerializeField] private int levelIndex, phaseIndex, brushSize = 1, generatorSource, phaseCountChoice, previewColor;
        [SerializeField] private bool brushEnabled, erase;
        private ReorderableList levelList, phaseList;
        private Vector2 levelScroll, phaseScroll, propertiesScroll;
        private RotationContourTemplate[] templates;
        private Sprite[] sprites;
        private Sprite axis;
        private bool phaseFocused, painting;
        private int paintControl;
        private int paintUndoGroup;
        private RotationCell? lastPaint;
        private string status, error;
        private RotationLevelValidation validation;
        private RotationLevelDocument previewDocument;
        private RotationPhaseConfig[] previewPhases;
        private int previewIndex;
        private string previewLevelId;

        private RotationLevelDocument Document => workspace.document;
        private RotationLevelConfig Level => Document.levels[levelIndex];
        private RotationPhaseConfig Phase => Level.phases[phaseIndex];
        private int DesiredPhaseCount => phaseCountChoice == 0 ? RotationContourGenerator.PhaseCountForLevel(levelIndex + 1) : new[] { 0, 3, 5, 7 }[phaseCountChoice];
        private static string NewId(string prefix) => prefix + "-" + Guid.NewGuid().ToString("N");

        [MenuItem("MiniGameKit/Rotation/Level Editor")]
        public static void Open() => GetWindow<RotationLevelEditorWindow>("Rotation 关卡");
        private void OnEnable()
        {
            minSize = new Vector2(1050, 690);
            saveChangesMessage = "关卡有未保存的修改，是否保存到正式JSON？";
            Undo.undoRedoPerformed += OnUndo;
            try
            {
                templates = RotationLevelEditorStorage.LoadTemplates();
                string root = "Assets/YooAssets/DefaultPackage/UI/Block/";
                sprites = new[] { "lightblue", "deepblue", "orange", "yellow", "green", "purple", "pink" }
                    .Select(c => AssetDatabase.LoadAssetAtPath<Sprite>(root + "sq_" + c + ".png")).ToArray();
                axis = AssetDatabase.LoadAssetAtPath<Sprite>(root + "sq_center.png");
                if (workspace == null) Reload(); else Changed();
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
            hasUnsavedChanges = JsonUtility.ToJson(Document) != savedState;
            levelList = null; phaseList = null; Repaint();
        }
        private void Edit(string name, Action action)
        {
            Undo.RecordObject(workspace, name); action(); EditorUtility.SetDirty(workspace);
            previewDocument = null; previewPhases = null; Changed();
        }
        private void Reload()
        {
            var loaded = RotationLevelEditorStorage.Load();
            if (workspace == null) { workspace = CreateInstance<RotationLevelWorkspace>(); workspace.hideFlags = HideFlags.HideAndDontSave; }
            Undo.ClearUndo(workspace); workspace.document = loaded;
            diskText = File.ReadAllText(RotationLevelEditorStorage.AbsolutePath, Encoding.UTF8);
            savedState = JsonUtility.ToJson(loaded); error = null; status = "已载入正式关卡数据";
            previewDocument = null; previewPhases = null; Changed();
        }
        private bool Save()
        {
            try
            {
                RotationLevelEditorStorage.Save(Document, diskText);
                diskText = File.ReadAllText(RotationLevelEditorStorage.AbsolutePath, Encoding.UTF8);
                savedState = JsonUtility.ToJson(Document); hasUnsavedChanges = false; error = null;
                status = "已保存。下次运行时加载使用此版本，当前对局快照不变。"; return true;
            }
            catch (Exception e) { error = e.Message; return false; }
        }
        public override void SaveChanges() { if (Save()) base.SaveChanges(); }
        public override void DiscardChanges() { Reload(); base.DiscardChanges(); }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("保存 JSON", EditorStyles.toolbarButton)) { if (workspace != null) Save(); }
                if (GUILayout.Button("重新载入", EditorStyles.toolbarButton) && (!hasUnsavedChanges || EditorUtility.DisplayDialog("重新载入", "放弃窗口中未保存的修改？", "重新载入", "取消"))) Try(Reload);
                if (GUILayout.Button("导入 JSON / JS", EditorStyles.toolbarButton)) Import();
                if (GUILayout.Button("校验", EditorStyles.toolbarButton) && workspace != null) { Changed(); status = validation.Errors.Count == 0 ? "数据校验通过" : "数据存在错误"; }
                GUILayout.FlexibleSpace(); GUILayout.Label(hasUnsavedChanges ? "● 未保存" : "已保存", EditorStyles.miniLabel);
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
                status = "已导入工作副本，保存后生效";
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
                brushEnabled = GUILayout.Toggle(brushEnabled, "笔刷", "Button"); erase = GUILayout.Toggle(erase, "擦除", "Button");
                brushSize = new[] { 1, 3, 5 }[EditorGUILayout.Popup(Array.IndexOf(new[] { 1, 3, 5 }, brushSize), new[] { "1×1", "3×3", "5×5" }, GUILayout.Width(65))];
                previewColor = EditorGUILayout.Popup(previewColor, new[] { "青", "蓝", "橙", "黄", "绿", "紫", "粉" }, GUILayout.Width(55));
            }
            float side = Mathf.Max(260, Mathf.Min(position.width - 565, position.height - 255));
            Rect area = GUILayoutUtility.GetRect(side, side, GUILayout.ExpandWidth(true));
            Rect rect = new Rect(area.center.x - side / 2, area.y, side, side);
            RotationGridPreview.Draw(rect, Phase.cells, sprites?[previewColor], axis);
            Paint(rect);
            var m = RotationContourGenerator.ComputeMetrics(Phase.cells);
            GUILayout.Label(m.CellCount + "格  ·  平均曼哈顿半径 " + m.AverageManhattanRadius.ToString("F2") + "  ·  坐标 -6～6", EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("图片生成轮廓")) RotationImageWindow.Open(this);
                if (GUILayout.Button("特征外扩一步")) PreviewSingle(RotationContourGenerator.Expand(Phase.cells, Phase.cells.Length + 6));
                if (GUILayout.Button("清空")) Edit("清空轮廓", () => Phase.cells = Array.Empty<RotationCell>());
                if (GUILayout.Button("填充外框")) Edit("填充外框", () => Phase.cells = Enumerable.Range(-3, 7).SelectMany(y => Enumerable.Range(-3, 7).Select(x => new RotationCell(x, y))).Where(c => Math.Max(Math.Abs(c.x), Math.Abs(c.y)) == 3).ToArray());
            }
            if (validation != null && validation.Errors.Count + validation.Warnings.Count > 0)
                EditorGUILayout.HelpBox(string.Join("\n", validation.Errors.Concat(validation.Warnings).Take(4)), validation.Errors.Count > 0 ? MessageType.Error : MessageType.Warning);
        }
        private void Paint(Rect rect)
        {
            var e = Event.current; paintControl = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition))
            {
                GUIUtility.hotControl = paintControl; painting = true; lastPaint = null;
                Undo.IncrementCurrentGroup(); paintUndoGroup = Undo.GetCurrentGroup();
                Undo.RegisterCompleteObjectUndo(workspace, "绘制轮廓");
            }
            if (painting && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && rect.Contains(e.mousePosition))
            {
                int x = Mathf.FloorToInt((e.mousePosition.x - rect.x) / rect.width * 13) - 6;
                int y = 6 - Mathf.FloorToInt((e.mousePosition.y - rect.y) / rect.height * 13);
                var c = new RotationCell(x, y);
                if (!lastPaint.HasValue || !lastPaint.Value.Equals(c))
                {
                    var set = new HashSet<RotationCell>(Phase.cells); int half = brushEnabled ? brushSize / 2 : 0;
                    bool remove = brushEnabled ? erase : set.Contains(c);
                    for (int dy = -half; dy <= half; dy++) for (int dx = -half; dx <= half; dx++)
                    {
                        var p = new RotationCell(x + dx, y + dy);
                        if (p.x == 0 && p.y == 0 || Math.Abs(p.x) > 6 || Math.Abs(p.y) > 6) continue;
                        if (remove) set.Remove(p); else set.Add(p);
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
        private void DrawProperties()
        {
            propertiesScroll = EditorGUILayout.BeginScrollView(propertiesScroll);
            EditorGUI.BeginChangeCheck();
            string ln = EditorGUILayout.TextField("关卡名称", Level.name);
            string pn = EditorGUILayout.TextField("阶段名称", Phase.name);
            string id = EditorGUILayout.TextField("阶段 ID", Phase.id);
            int style = EditorGUILayout.Popup("风格", Phase.style == "object" ? 1 : 0, new[] { "经典几何", "实物轮廓" });
            int goal = EditorGUILayout.IntField("整关目标分", Level.Goal), drops = EditorGUILayout.IntField("整关投放次数", Level.Drops);
            if (EditorGUI.EndChangeCheck()) Edit("修改关卡属性", () => { Level.name = ln; Phase.name = pn; Phase.id = id; Phase.style = style == 1 ? "object" : "geometry"; Level.SetBudget(goal, drops); });
            EditorGUILayout.LabelField("关卡 ID", Level.id, EditorStyles.miniLabel);
            EditorGUILayout.Space(); GUILayout.Label("程序化阶段生成", EditorStyles.boldLabel);
            var sources = new[] { "按当前关号自动", "本关最后阶段", "当前选中阶段" }.Concat(templates.Select(t => "[母版] " + t.name)).ToArray();
            generatorSource = EditorGUILayout.Popup("终态来源", generatorSource, sources);
            phaseCountChoice = EditorGUILayout.Popup("阶段数", phaseCountChoice, new[] { "自动（" + RotationContourGenerator.PhaseCountForLevel(levelIndex + 1) + "）", "3", "5", "7" });
            if (GUILayout.Button("生成本关阶段预览")) Try(GenerateCurrent);
            if (GUILayout.Button("生成1～20关预览")) Try(() => { previewDocument = RotationLevelEditorStorage.GenerateAll(Document, templates); previewPhases = null; previewIndex = 0; });
            if (previewPhases != null || previewDocument != null) DrawGenerationPreview();
            EditorGUILayout.HelpBox("当前只预览轮廓。手绘与排序不会自动重建阶段或改变ID。保存JSON后，下次加载生效。", MessageType.Info);
            EditorGUILayout.EndScrollView();
        }
        private void GenerateCurrent()
        {
            var final = Level.phases.Last(); var template = templates[levelIndex % templates.Length];
            RotationCell[] cells; string style, shape;
            if (generatorSource == 1 || generatorSource == 2)
            { var p = generatorSource == 1 ? final : Phase; cells = p.cells; style = p.style; shape = p.name; }
            else if (generatorSource >= 3)
            { var t = templates[generatorSource - 3]; cells = t.cells; style = t.style; shape = t.name; }
            else
            { bool preserve = final.cells.Length >= 20; cells = preserve ? final.cells : template.cells; style = preserve ? final.style : template.style; shape = preserve && !System.Text.RegularExpressions.Regex.IsMatch(final.name, @"^阶段\d+$") ? final.name : template.name; }
            SetGeneratedPreview(RotationContourGenerator.GeneratePhases(cells, DesiredPhaseCount, shape), style);
        }
        private void SetGeneratedPreview(RotationContourGenerator.GeneratedPhase[] generated, string style)
        {
            previewDocument = null; previewLevelId = Level.id; previewIndex = 0; previewSingle = false;
            previewPhases = RotationLevelEditorStorage.CreatePhases(Level, generated, style, Level.Goal, Level.Drops); Repaint();
        }
        private void PreviewSingle(RotationCell[] cells)
        {
            previewDocument = null; previewLevelId = Level.id; previewIndex = 0;
            var phase = Phase.Clone(); phase.cells = cells; previewPhases = new[] { phase };
            // Single-result preview updates only this existing stage, retaining its ID.
            previewSingle = true;
        }
        private bool previewSingle;
        private void DrawGenerationPreview()
        {
            var phases = previewDocument != null ? previewDocument.levels[previewIndex / 100].phases : previewPhases;
            if (previewDocument != null)
            {
                int li = EditorGUILayout.IntSlider("预览关卡", previewIndex / 100 + 1, 1, previewDocument.levels.Length) - 1;
                int pi = EditorGUILayout.IntSlider("预览阶段", previewIndex % 100 + 1, 1, previewDocument.levels[li].phases.Length) - 1;
                previewIndex = li * 100 + pi; phases = previewDocument.levels[li].phases;
            }
            else previewIndex = EditorGUILayout.IntSlider("预览阶段", previewIndex + 1, 1, phases.Length) - 1;
            int index = previewDocument != null ? previewIndex % 100 : previewIndex;
            var area = GUILayoutUtility.GetRect(245, 245); var rect = new Rect(area.x, area.y, 245, 245);
            RotationGridPreview.Draw(rect, phases[index].cells, sprites?[previewColor], axis);
            GUILayout.Label(string.Join(" → ", phases.Select(p => p.cells.Length + "格")), EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("应用预览"))
                {
                    if (previewDocument != null) { var doc = previewDocument; Edit("批量生成关卡", () => { workspace.document = doc; levelIndex = phaseIndex = 0; }); }
                    else if (previewLevelId == Level.id)
                    {
                        var ps = previewPhases; bool single = previewSingle;
                        Edit("应用生成阶段", () => { if (single) Phase.cells = ps[0].cells; else { Level.phases = ps; phaseIndex = 0; } });
                    }
                    previewSingle = false;
                }
                if (GUILayout.Button("取消")) { previewPhases = null; previewDocument = null; previewSingle = false; }
            }
        }
        public bool ApplyImage(RotationCell[] cells, int mode, string expectedLevelId, string expectedPhaseId)
        {
            try
            {
                if (Level.id != expectedLevelId || Phase.id != expectedPhaseId) throw new InvalidOperationException("选中关卡或阶段已变化，请重新打开图片窗口");
                if (cells == null || cells.Length == 0) throw new InvalidOperationException("图片未生成有效轮廓");
                if (mode == 2) { previewSingle = false; SetGeneratedPreview(RotationContourGenerator.GeneratePhases(cells, DesiredPhaseCount, Level.phases.Last().name), "object"); return true; }
                Edit("应用图片轮廓", () =>
                {
                    if (mode == 1) { var p = Phase.Clone(); p.id = NewId("phase"); p.name = "阶段" + (Level.phases.Length + 1); Level.phases = Level.phases.Concat(new[] { p }).ToArray(); phaseIndex = Level.phases.Length - 1; }
                    Phase.cells = (RotationCell[])cells.Clone(); Phase.style = "object";
                });
                error = null; return true;
            }
            catch (Exception e) { error = e.Message; return false; }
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
        public static void Draw(Rect rect, RotationCell[] cells, Sprite fill, Sprite axis)
        {
            float side = Mathf.Min(rect.width, rect.height);
            rect = new Rect(rect.x + (rect.width - side) / 2, rect.y, side, side);
            EditorGUI.DrawRect(rect, new Color(.08f, .12f, .17f)); float size = rect.width / 13;
            var set = new HashSet<RotationCell>(cells ?? Array.Empty<RotationCell>());
            for (int row = 0; row < 13; row++) for (int col = 0; col < 13; col++)
            {
                var c = new RotationCell(col - 6, 6 - row); var tile = new Rect(rect.x + col * size, rect.y + row * size, size, size);
                EditorGUI.DrawRect(new Rect(tile.x, tile.y, tile.width, 1), new Color(1, 1, 1, .12f));
                EditorGUI.DrawRect(new Rect(tile.x, tile.y, 1, tile.height), new Color(1, 1, 1, .12f));
                bool center = c.x == 0 && c.y == 0;
                if (center || set.Contains(c))
                {
                    var sprite = center ? axis : fill;
                    if (sprite != null)
                    {
                        var s = sprite.rect; float scale = Mathf.Min((size - 2) / s.width, (size - 2) / s.height);
                        var target = new Rect(tile.center.x - s.width * scale / 2, tile.center.y - s.height * scale / 2, s.width * scale, s.height * scale);
                        GUI.DrawTextureWithTexCoords(target, sprite.texture, new Rect(s.x / sprite.texture.width, s.y / sprite.texture.height, s.width / sprite.texture.width, s.height / sprite.texture.height));
                    }
                    else EditorGUI.DrawRect(new Rect(tile.x + 2, tile.y + 2, size - 4, size - 4), center ? new Color(1, .6f, .15f) : new Color(.2f, .8f, 1));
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
        }
    }
}
