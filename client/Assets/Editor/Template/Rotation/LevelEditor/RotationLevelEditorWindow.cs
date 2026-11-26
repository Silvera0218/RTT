using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Rotation.Levels;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using static Rotation.LevelEditor.RotationLevelEditorStorage;

namespace Rotation.LevelEditor
{
    internal enum RotationCanvasTool { Outline, Axis, InitialBoard, Mine, Laser }

    internal struct RotationGridSprites
    {
        public Sprite OutlineFill;
        public Sprite AxisArm;
        public Sprite Pivot;
        public Sprite AxisLock;
        public Sprite Water;
        public Sprite Cement;
        public Sprite Crate;
        public Sprite Mine;
        public Sprite Laser;
        public Sprite LaserHorizontal;
        public Sprite Ice1;
        public Sprite Ice2;
        public Dictionary<string, Sprite> ColorSprites;

        public Sprite ResolveInitial(RotationInitialBoardCell cell)
        {
            if (cell.crate || cell.color == "crate") return Crate;
            if (cell.color == "water") return Water;
            if (cell.color == "cement") return Cement;
            if (ColorSprites != null && !string.IsNullOrEmpty(cell.color) && ColorSprites.TryGetValue(cell.color, out var sp))
                return sp;
            return null;
        }
    }

    public sealed partial class RotationLevelEditorWindow : EditorWindow
    {
        [SerializeField] private RotationLevelWorkspace workspace;
        [SerializeField] private RotationEditorScheme scheme;
        public static readonly string[] SchemeLabels = { "当前主线", "续篇副本 · 21～40", "多阶段方案 · 16～40" };
        private static string SchemePreference => "RotationLevelEditor.SelectedScheme." + Application.dataPath;
        internal RotationEditorScheme SelectedScheme => scheme;
        [SerializeField] private string savedState, diskText, appliedState;
        [SerializeField] private bool draftStorageInitialized;
        [SerializeField] private int levelIndex, phaseIndex, brushSize = 1, generatorSource, previewColor;
        [SerializeField] private RotationPhaseCountMode phaseCountMode;
        [SerializeField] private int customPhaseCount = 1, rangeFirst = FirstEditableNumber, rangeLast = FirstEditableNumber, appendCount = 1;
        [SerializeField] private bool allowExpansion, appendCustom;
        [SerializeField] private bool brushEnabled, erase;
        [SerializeField] private int canvasTool;
        [SerializeField] private int axisPreviewTurn;
        [SerializeField] private bool showMechanics = true;
        [SerializeField] private int initialBrushIndex;
        [SerializeField] private int initialIceLayers;
        [SerializeField] private bool editPhaseSpawnBoard;
        [SerializeField] private bool initialErase;
        [SerializeField] private int mineRadius = 1;
        [SerializeField] private bool mineErase;
        [SerializeField] private int laserKindIndex;
        [SerializeField] private int laserIceLayers;
        [SerializeField] private bool laserErase;
        [SerializeField] private bool foldMechanics = true, foldDeck = true, foldPhaseDeck, foldBoardItems = true, foldGeneration;

        private bool axisPaintAdd, initialPaintRemove, minePaintRemove, laserPaintRemove;
        private static readonly string[] ToolNames = { "轮廓", "转轴", "预置块", "引爆雷", "激光砖" };
        private static readonly string[] TurnNames = { "0°", "逆时针90°", "180°", "逆时针270°" };
        private static readonly string[] TorqueModeValues = { "", "cwOnly", "ccwOnly" };
        private static readonly string[] TorqueModeNames = { "双向自由旋转（默认）", "单向顺时针（cwOnly）", "单向逆时针（ccwOnly）" };
        private static readonly string[] PhaseTorqueValues = { "", "normal", "cwOnly", "ccwOnly", "locked" };
        private static readonly string[] PhaseTorqueNames = { "继承整关设置", "双向自由（normal）", "单向顺时针（cwOnly）", "单向逆时针（ccwOnly）", "本阶段全程锁轴（locked）" };
        private static readonly string[] IceLayerLabels = { "无冰", "1层薄冰", "2层厚冰" };
        private static readonly string[] LaserKindValues = { "cross", "h", "v" };
        private static readonly string[] LaserKindLabels = { "十字 (cross)", "横向 (h)", "纵向 (v)" };
        private static readonly string[] PieceTypes = { "I", "O", "T", "L", "J", "S", "Z" };
        private static readonly string[] PieceLabels = { "I 青", "O 黄", "T 紫", "L 橙", "J 蓝", "S 绿", "Z 粉" };
        private static readonly string[] InitialBrushLabels = { "木箱", "水玻璃", "水泥", "I 青", "O 黄", "T 紫", "L 橙", "J 蓝", "S 绿", "Z 粉" };
        private static readonly string[] FirstPieceValues = { "", "water", "cement", "I", "O", "T", "L", "J", "S", "Z" };
        private static readonly string[] FirstPieceLabels = { "无（默认随机）", "水玻璃 (water)", "水泥 (cement)", "I 青", "O 黄", "T 紫", "L 橙", "J 蓝", "S 绿", "Z 粉" };
        private static readonly string[] MineRadiusLabels = { "3×3 (r=1)", "5×5 (r=2)", "7×7 (r=3)" };

        private ReorderableList levelList, phaseList;
        private Vector2 levelScroll, phaseScroll, propertiesScroll, validationScroll;
        private RotationContourTemplate[] templates;
        private Sprite[] sprites;
        private Dictionary<string, Sprite> colorSpriteMap;
        private Sprite axis, pivot, axisLockSprite, waterSprite, cementSprite, crateSprite, mineSprite, laserSprite, laserHorizontalSprite, ice1Sprite, ice2Sprite;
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

        private RotationCanvasTool ActiveTool
        {
            get => (RotationCanvasTool)Mathf.Clamp(canvasTool, 0, ToolNames.Length - 1);
            set => canvasTool = (int)value;
        }
        private RotationLevelDocument Document => workspace.document;
        private bool HasEditableLevels => workspace?.document?.levels?.Length > FirstEditableIndex;
        private RotationLevelConfig Level => Document.levels[levelIndex];
        private RotationPhaseConfig Phase => Level.phases[phaseIndex];
        private int DesiredPhaseCount => RotationLevelEditorStorage.ResolvePhaseCount(phaseCountMode, levelIndex + 1, Level.phases.Length, customPhaseCount);
        private static string NewId(string prefix) => prefix + "-" + Guid.NewGuid().ToString("N");

        [MenuItem("MiniGameKit/Rotation/Level Editor")]
        public static void Open() => GetWindow<RotationLevelEditorWindow>("Rotation 关卡");

        private void OnEnable()
        {
            minSize = new Vector2(1100, 720);
            saveChangesMessage = "当前方案有未保存的修改，是否保存草稿？";
            Undo.undoRedoPerformed += OnUndo;
            try
            {
                rangeFirst = Mathf.Max(FirstEditableNumber, rangeFirst);
                rangeLast = Mathf.Max(FirstEditableNumber, rangeLast);
                templates = RotationLevelEditorStorage.LoadTemplates();
                LoadBlockSprites();
                if (workspace == null)
                {
                    int pref = Mathf.Clamp(EditorPrefs.GetInt(SchemePreference, 0), 0, SchemeLabels.Length - 1);
                    var remembered = (RotationEditorScheme)pref;
                    if (!File.Exists(SourcePathFor(remembered))) remembered = RotationEditorScheme.Main;
                    ReloadScheme(remembered, true);
                }
                else if (!draftStorageInitialized && File.Exists(DraftPathFor(scheme))) Reload();
                else
                {
                    NormalizeDocument(workspace.document);
                    if (string.IsNullOrEmpty(appliedState) && !string.IsNullOrEmpty(diskText))
                        appliedState = RotationLevelJson.SerializeDraft(RotationLevelJson.Parse(diskText));
                    Changed();
                }
                draftStorageInitialized = true;
            }
            catch (Exception e) { error = e.Message; }
        }

        private void LoadBlockSprites()
        {
            string blockRoot = "Assets/YooAssets/DefaultPackage/UI/Block/";
            string itemRoot = "Assets/YooAssets/DefaultPackage/UI/Item/";
            sprites = new[] { "lightblue", "deepblue", "orange", "yellow", "green", "purple", "pink" }
                .Select(c => AssetDatabase.LoadAssetAtPath<Sprite>(blockRoot + "sq_" + c + ".png")).ToArray();
            colorSpriteMap = new Dictionary<string, Sprite>(StringComparer.Ordinal)
            {
                ["I"] = AssetDatabase.LoadAssetAtPath<Sprite>(blockRoot + "sq_lightblue.png"),
                ["O"] = AssetDatabase.LoadAssetAtPath<Sprite>(blockRoot + "sq_yellow.png"),
                ["T"] = AssetDatabase.LoadAssetAtPath<Sprite>(blockRoot + "sq_purple.png"),
                ["L"] = AssetDatabase.LoadAssetAtPath<Sprite>(blockRoot + "sq_orange.png"),
                ["J"] = AssetDatabase.LoadAssetAtPath<Sprite>(blockRoot + "sq_deepblue.png"),
                ["S"] = AssetDatabase.LoadAssetAtPath<Sprite>(blockRoot + "sq_green.png"),
                ["Z"] = AssetDatabase.LoadAssetAtPath<Sprite>(blockRoot + "sq_pink.png"),
            };
            axis = AssetDatabase.LoadAssetAtPath<Sprite>(blockRoot + "sq_axis.png")
                ?? AssetDatabase.LoadAssetAtPath<Sprite>(blockRoot + "sq_center.png");
            pivot = AssetDatabase.LoadAssetAtPath<Sprite>(blockRoot + "sq_gear.png");
            axisLockSprite = AssetDatabase.LoadAssetAtPath<Sprite>(blockRoot + "sq_axis_lock.png");
            waterSprite = AssetDatabase.LoadAssetAtPath<Sprite>(blockRoot + "sq_water.png");
            cementSprite = AssetDatabase.LoadAssetAtPath<Sprite>(blockRoot + "sq_cement.png");
            crateSprite = AssetDatabase.LoadAssetAtPath<Sprite>(blockRoot + "sq_crate.png");
            mineSprite = AssetDatabase.LoadAssetAtPath<Sprite>(itemRoot + "square_baozha.png");
            laserSprite = AssetDatabase.LoadAssetAtPath<Sprite>(itemRoot + "square_laser_cross.png")
                ?? AssetDatabase.LoadAssetAtPath<Sprite>(itemRoot + "square_zuanshi.png");
            laserHorizontalSprite = AssetDatabase.LoadAssetAtPath<Sprite>(itemRoot + "square_laser_h.png") ?? laserSprite;
            ice1Sprite = AssetDatabase.LoadAssetAtPath<Sprite>(itemRoot + "fx_ice_shell_1.png");
            ice2Sprite = AssetDatabase.LoadAssetAtPath<Sprite>(itemRoot + "fx_ice_shell_2.png");
        }

        private RotationGridSprites BuildGridSprites(Sprite outlineFill) => new RotationGridSprites
        {
            OutlineFill = outlineFill,
            AxisArm = axis,
            Pivot = pivot,
            AxisLock = axisLockSprite,
            Water = waterSprite,
            Cement = cementSprite,
            Crate = crateSprite,
            Mine = mineSprite,
            Laser = laserSprite,
            LaserHorizontal = laserHorizontalSprite,
            Ice1 = ice1Sprite,
            Ice2 = ice2Sprite,
            ColorSprites = colorSpriteMap,
        };

        /// <summary>
        /// Ensures optional nested objects exist with explicit -1 default sentinels so Unity's ScriptableObject
        /// Undo/domain-reload serializer never zero-initializes a null deck into waterPercent=0 / cementPercent=0.
        /// </summary>
        private static void NormalizeDeck(ref RotationLevelDeckConfig deck)
        {
            if (deck == null) deck = new RotationLevelDeckConfig();
            if (deck.colors == null) deck.colors = Array.Empty<string>();
            if (deck.excludeShapes == null) deck.excludeShapes = Array.Empty<string>();
            if (deck.firstPieceColor == null) deck.firstPieceColor = string.Empty;
        }

        private static void NormalizeDocument(RotationLevelDocument doc)
        {
            if (doc?.levels == null) return;
            foreach (var lv in doc.levels)
            {
                if (lv == null) continue;
                NormalizeDeck(ref lv.deck);
                if (lv.torqueMode == null) lv.torqueMode = string.Empty;
                if (lv.axisCells == null) lv.axisCells = Array.Empty<RotationCell>();
                if (lv.initialBoard == null) lv.initialBoard = Array.Empty<RotationInitialBoardCell>();
                if (lv.phases == null) continue;
                foreach (var p in lv.phases)
                {
                    if (p == null) continue;
                    NormalizeDeck(ref p.deck);
                    if (p.torqueMode == null) p.torqueMode = string.Empty;
                    if (p.spawnBoard == null) p.spawnBoard = Array.Empty<RotationInitialBoardCell>();
                    if (p.cells == null) p.cells = Array.Empty<RotationCell>();
                    if (p.mines == null) p.mines = Array.Empty<RotationMineCell>();
                    if (p.lasers == null) p.lasers = Array.Empty<RotationLaserCell>();
                }
            }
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
            NormalizeDocument(workspace.document);
            if (!HasEditableLevels) { error = "请使用包含第六关的完整关卡表。"; return; }
            if (levelIndex < FirstEditableIndex) phaseIndex = 0;
            levelIndex = Mathf.Clamp(levelIndex, FirstEditableIndex, Document.levels.Length - 1);
            phaseIndex = Mathf.Clamp(phaseIndex, 0, Level.phases.Length - 1);
            validation = RotationLevelValidator.Validate(Document);
            string currentState = RotationLevelJson.SerializeDraft(Document);
            hasUnsavedChanges = currentState != savedState;
            hasPendingApplication = currentState != appliedState;
            levelList = null; phaseList = null; Repaint();
        }
        private void Edit(string name, Action action)
        {
            Undo.RecordObject(workspace, name); action(); NormalizeDocument(workspace.document); EditorUtility.SetDirty(workspace);
            previewDocument = null; previewPhases = null; Changed();
        }
        private void Reload() => ReloadScheme(scheme, false);

        private void ReloadScheme(RotationEditorScheme target, bool selectStart)
        {
            string source = File.ReadAllText(SourcePathFor(target), Encoding.UTF8);
            var applied = RotationLevelJson.Parse(source);
            RotationLevelValidator.Validate(applied).ThrowIfInvalid();
            bool hasDraft = File.Exists(DraftPathFor(target));
            var loaded = MergeEditableLevels(applied, hasDraft ? LoadDraft(target) : applied);
            NormalizeDocument(loaded);
            if (workspace == null) { workspace = CreateInstance<RotationLevelWorkspace>(); workspace.hideFlags = HideFlags.HideAndDontSave; }
            Undo.ClearUndo(workspace); workspace.document = loaded;
            scheme = target;
            if (selectStart)
            {
                levelIndex = target == RotationEditorScheme.AfterHours ? Math.Min(20, loaded.levels.Length - 1)
                    : target == RotationEditorScheme.MultiStage16To40 ? Math.Min(15, loaded.levels.Length - 1)
                    : FirstEditableIndex;
                phaseIndex = 0; phaseFocused = false;
                levelScroll = new Vector2(0, (levelIndex - FirstEditableIndex) * 28);
                propertiesScroll = phaseScroll = validationScroll = Vector2.zero;
                rangeFirst = rangeLast = levelIndex + 1;
            }
            diskText = source;
            savedState = RotationLevelJson.SerializeDraft(loaded);
            appliedState = RotationLevelJson.SerializeDraft(applied);
            error = null; status = SchemeLabels[(int)scheme] + (hasDraft ? " · 已载入本机草稿。" : " · 已载入方案。");
            previewDocument = null; previewPhases = null; Changed();
        }
        private void SwitchScheme(RotationEditorScheme target)
        {
            if (hasUnsavedChanges)
            {
                int choice = EditorUtility.DisplayDialogComplex("切换关卡方案", "当前方案有未保存的修改。", "保存草稿并切换", "取消", "放弃修改并切换");
                if (choice == 1 || choice == 0 && !Save()) return;
            }
            Try(() =>
            {
                ReloadScheme(target, true);
                EditorPrefs.SetInt(SchemePreference, (int)target);
                GUI.FocusControl(null);
            });
        }
        private bool Save()
        {
            try
            {
                RotationLevelEditorStorage.SaveDraft(Document, scheme);
                savedState = RotationLevelJson.SerializeDraft(Document); hasUnsavedChanges = false; error = null;
                status = SchemeLabels[(int)scheme] + " · 本机草稿已保存。"; return true;
            }
            catch (Exception e) { error = e.Message; return false; }
        }
        private void Apply(bool all)
        {
            try
            {
                var baseline = RotationLevelJson.Parse(diskText);
                var applied = all ? MergeEditableLevels(baseline, Document) : RotationLevelEditorStorage.MergeLevel(baseline, Level);
                RotationLevelValidator.Validate(applied).ThrowIfInvalid();
                if (!Save()) return;
                RotationLevelEditorStorage.Save(applied, diskText, scheme);
                diskText = File.ReadAllText(SourcePathFor(scheme), Encoding.UTF8);
                appliedState = RotationLevelJson.SerializeDraft(applied); Changed(); error = null;
                status = (all ? "整套关卡" : Level.name) + "已写入" + SchemeLabels[(int)scheme] + "。";
            }
            catch (Exception e) { error = e.Message; }
        }
        public override void SaveChanges() { if (Save()) base.SaveChanges(); }
        public override void DiscardChanges() { Reload(); base.DiscardChanges(); }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var selected = (RotationEditorScheme)EditorGUILayout.Popup((int)scheme, SchemeLabels, EditorStyles.toolbarPopup, GUILayout.Width(158));
                if (selected != scheme) SwitchScheme(selected);
                using (new EditorGUI.DisabledScope(!HasEditableLevels))
                {
                    bool isCopy = scheme != RotationEditorScheme.Main;
                    if (GUILayout.Button(new GUIContent("保存草稿", "保存当前方案的本机编辑草稿"), EditorStyles.toolbarButton)) Save();
                    if (GUILayout.Button(new GUIContent(isCopy ? "此关存入副本" : "应用此关", "按关卡 ID 更新所选方案，新关追加到末尾"), EditorStyles.toolbarButton)) Apply(false);
                    if (GUILayout.Button(new GUIContent(isCopy ? "整套存入副本" : "全部应用", "将第六关起的修改、排序、增加和删除写入所选方案"), EditorStyles.toolbarButton)) Apply(true);
                }
                if (GUILayout.Button("重新载入", EditorStyles.toolbarButton) && (!hasUnsavedChanges || EditorUtility.DisplayDialog("重新载入草稿", "放弃窗口中未保存的修改并重新载入草稿？", "重新载入", "取消"))) Try(Reload);
                if (GUILayout.Button("导入 JSON / JS", EditorStyles.toolbarButton)) Import();
                using (new EditorGUI.DisabledScope(!HasEditableLevels))
                    if (GUILayout.Button("识图工具", EditorStyles.toolbarButton)) RotationImageWindow.Open(this);
                if (GUILayout.Button("校验", EditorStyles.toolbarButton) && HasEditableLevels)
                { Changed(); error = null; showValidation = true; status = "校验完成：" + validation.Errors.Count + "个错误，" + validation.Warnings.Count + "条警告。"; }
                GUILayout.FlexibleSpace(); GUILayout.Label((hasUnsavedChanges ? "● 草稿未保存" : "草稿已保存") + (hasPendingApplication ? " · 待应用" : " · 已应用"), EditorStyles.miniLabel);
            }
            if (!HasEditableLevels) { EditorGUILayout.HelpBox(error ?? "请载入包含第六关的完整关卡表。", MessageType.Error); return; }
            if (templates == null) { EditorGUILayout.HelpBox(error ?? "母版未加载，请重新打开窗口", MessageType.Error); return; }
            HandlePaste(); HandleKeys();
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawLists();
                using (new EditorGUILayout.VerticalScope(GUILayout.MinWidth(350), GUILayout.ExpandWidth(true))) DrawCanvas();
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(340))) DrawProperties();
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
                string source = diskText ?? File.ReadAllText(SourcePathFor(scheme), Encoding.UTF8);
                imported = MergeEditableLevels(RotationLevelJson.Parse(source), imported);
                RotationLevelValidator.Validate(imported).ThrowIfInvalid();
                NormalizeDocument(imported);
                if (workspace == null)
                {
                    workspace = CreateInstance<RotationLevelWorkspace>(); workspace.hideFlags = HideFlags.HideAndDontSave;
                    diskText = source;
                }
                Edit("导入关卡", () => { workspace.document = imported; levelIndex = FirstEditableIndex; phaseIndex = 0; });
                status = "数据已导入" + SchemeLabels[(int)scheme] + "的工作草稿。";
            });
        }
        private void BuildLists()
        {
            if (levelList == null)
            {
                var editable = Document.levels.Skip(FirstEditableIndex).ToList();
                levelList = new ReorderableList(editable, typeof(RotationLevelConfig), true, true, false, false) { index = levelIndex - FirstEditableIndex, elementHeight = 28 };
                levelList.drawHeaderCallback = r => GUI.Label(r, "关卡（第" + FirstEditableNumber + "关起）");
                levelList.drawElementCallback = (r, i, a, f) =>
                {
                    var lv = editable[i];
                    string tags = LevelSummaryTags(lv);
                    GUI.Label(r, (i + FirstEditableNumber) + ". " + lv.name + "  (" + lv.phases.Length + "阶" + tags + ")");
                };
                levelList.onSelectCallback = l => { levelIndex = FirstEditableIndex + l.index; phaseIndex = 0; phaseFocused = false; phaseList = null; previewPhases = null; Repaint(); };
                levelList.onReorderCallbackWithDetails = (l, from, to) => Edit("关卡排序", () =>
                {
                    editable.CopyTo(workspace.document.levels, FirstEditableIndex);
                    levelIndex = FirstEditableIndex + to;
                });
            }
            if (phaseList == null)
            {
                phaseList = new ReorderableList(Level.phases.ToList(), typeof(RotationPhaseConfig), true, true, false, false) { index = phaseIndex, elementHeight = 28 };
                phaseList.drawHeaderCallback = r => GUI.Label(r, "当前关阶段（" + Level.phases.Length + "）");
                phaseList.drawElementCallback = (r, i, a, f) =>
                {
                    var ph = Level.phases[i];
                    string mineTag = ph.mines != null && ph.mines.Length > 0 ? " · 雷" + ph.mines.Length : "";
                    string laserTag = ph.lasers != null && ph.lasers.Length > 0 ? " · 光" + ph.lasers.Length : "";
                    GUI.Label(r, (i + 1) + ". " + ph.name + " / " + ph.cells.Length + "格" + mineTag + laserTag);
                };
                phaseList.onSelectCallback = l => { phaseIndex = l.index; phaseFocused = true; previewPhases = null; previewSingle = false; Repaint(); };
                phaseList.onReorderCallbackWithDetails = (l, from, to) => Edit("阶段排序", () => { Level.phases = ((List<RotationPhaseConfig>)l.list).ToArray(); phaseIndex = to; });
            }
        }
        private static string LevelSummaryTags(RotationLevelConfig lv)
        {
            var sb = new StringBuilder();
            if (lv.IsCwOnly) sb.Append(" 顺");
            else if (lv.IsCcwOnly) sb.Append(" 逆");
            else if (lv.phases != null && lv.phases.Any(p => p?.torqueMode == "cwOnly" || p?.torqueMode == "ccwOnly")) sb.Append(" 变");
            if (lv.lockTorqueDrops > 0 || (lv.phases != null && lv.phases.Any(p => p?.lockTorqueDrops > 0 || p?.torqueMode == "locked"))) sb.Append(" 锁");
            if (lv.HasIce) sb.Append(" 冰");
            if (lv.HasCrates) sb.Append(" 箱");
            if (lv.phases != null && lv.phases.Any(p => p?.lasers != null && p.lasers.Length > 0)) sb.Append(" 光");
            if (lv.phases != null && lv.phases.Any(p => p?.mines != null && p.mines.Length > 0)) sb.Append(" 雷");
            if (lv.AllowsDot) sb.Append(" 豆");
            return sb.ToString();
        }
        private void DrawLists()
        {
            BuildLists();
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(235)))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("新增关")) Edit("新增关卡", () =>
                    {
                        var id = NewId("level");
                        var p = new RotationPhaseConfig { id = NewId("phase"), name = "阶段1", style = "geometry", goal = 40, drops = 24 };
                        var lv = new RotationLevelConfig { id = id, name = "第" + (Document.levels.Length + 1) + "关", phases = new[] { p } };
                        workspace.document.levels = Document.levels.Concat(new[] { lv }).ToArray();
                        levelIndex = Document.levels.Length - 1; phaseIndex = 0;
                    });
                    if (GUILayout.Button("复制")) Edit("复制关卡", () =>
                    {
                        var copy = Level.Clone(); copy.id = NewId("level"); copy.name += " 副本";
                        foreach (var p in copy.phases) p.id = NewId("phase");
                        workspace.document.levels = Document.levels.Concat(new[] { copy }).ToArray(); levelIndex = Document.levels.Length - 1; phaseIndex = 0;
                    });
                    using (new EditorGUI.DisabledScope(Document.levels.Length <= FirstEditableNumber))
                        if (GUILayout.Button("删除")) Edit("删除关卡", () => workspace.document.levels = Document.levels.Where((_, i) => i != levelIndex).ToArray());
                }
                // List callbacks may invalidate the cached lists; keep the current references for this GUI event.
                BuildLists(); var currentLevels = levelList;
                levelScroll = EditorGUILayout.BeginScrollView(levelScroll, GUILayout.Height(Mathf.Max(155, (position.height - 210) * .54f)));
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
            else if (!phaseFocused && levelIndex + delta >= FirstEditableIndex && levelIndex + delta < Document.levels.Length)
                Edit("关卡排序", () => { var list = Document.levels.ToList(); var l = list[levelIndex]; list.RemoveAt(levelIndex); levelIndex += delta; list.Insert(levelIndex, l); workspace.document.levels = list.ToArray(); });
            e.Use();
        }

        private void DrawCanvas()
        {
            GUILayout.Label(Level.name + " · " + Phase.name, EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                int nextTool = GUILayout.Toolbar(canvasTool, ToolNames);
                if (nextTool != canvasTool)
                {
                    canvasTool = nextTool;
                    if (ActiveTool == RotationCanvasTool.InitialBoard || ActiveTool == RotationCanvasTool.Mine || ActiveTool == RotationCanvasTool.Laser)
                        showMechanics = true;
                }
                GUILayout.Space(6);
                GUILayout.Label("预览", GUILayout.Width(28));
                axisPreviewTurn = EditorGUILayout.Popup(axisPreviewTurn, TurnNames, GUILayout.Width(82));
                showMechanics = GUILayout.Toggle(showMechanics, new GUIContent("机制层", "叠加显示预置方块、冰封、引爆雷与激光砖"), "Button", GUILayout.Width(54));
            }

            int totalConflicts = TotalConflicts();
            bool targetPhaseSpawn = phaseIndex > 0 || editPhaseSpawnBoard;
            using (new EditorGUILayout.HorizontalScope())
            {
                switch (ActiveTool)
                {
                    case RotationCanvasTool.Outline:
                        brushEnabled = GUILayout.Toggle(brushEnabled, "笔刷", "Button", GUILayout.Width(48));
                        bool nextErase = GUILayout.Toggle(erase, "擦除", "Button", GUILayout.Width(48));
                        if (nextErase != erase) { erase = nextErase; if (erase) brushEnabled = true; }
                        brushSize = new[] { 1, 3, 5 }[EditorGUILayout.Popup(Array.IndexOf(new[] { 1, 3, 5 }, brushSize), new[] { "1×1", "3×3", "5×5" }, GUILayout.Width(58))];
                        previewColor = EditorGUILayout.Popup(previewColor, new[] { "青", "蓝", "橙", "黄", "绿", "紫", "粉" }, GUILayout.Width(46));
                        break;
                    case RotationCanvasTool.Axis:
                        GUILayout.Label("点击格子增删转轴（范围 -3～3）", EditorStyles.miniLabel);
                        break;
                    case RotationCanvasTool.InitialBoard:
                        if (phaseIndex == 0 && Level.phases.Length > 1)
                            editPhaseSpawnBoard = GUILayout.Toggle(editPhaseSpawnBoard, new GUIContent("阶段刷入", "开启后写入阶段1的spawnBoard，关闭则写入关卡initialBoard"), "Button", GUILayout.Width(62));
                        initialBrushIndex = EditorGUILayout.Popup(initialBrushIndex, InitialBrushLabels, GUILayout.Width(72));
                        initialIceLayers = EditorGUILayout.Popup(initialIceLayers, IceLayerLabels, GUILayout.Width(68));
                        initialErase = GUILayout.Toggle(initialErase, "擦除", "Button", GUILayout.Width(44));
                        var activeSeed = targetPhaseSpawn ? Phase.spawnBoard : Level.initialBoard;
                        using (new EditorGUI.DisabledScope(activeSeed == null || activeSeed.Length == 0))
                            if (GUILayout.Button("清空", GUILayout.Width(44)))
                                Edit("清空预置方块", () => { if (targetPhaseSpawn) Phase.spawnBoard = Array.Empty<RotationInitialBoardCell>(); else Level.initialBoard = Array.Empty<RotationInitialBoardCell>(); });
                        break;
                    case RotationCanvasTool.Mine:
                        GUILayout.Label("爆炸范围", GUILayout.Width(54));
                        mineRadius = EditorGUILayout.Popup(Mathf.Clamp(mineRadius - 1, 0, 2), MineRadiusLabels, GUILayout.Width(86)) + 1;
                        mineErase = GUILayout.Toggle(mineErase, "擦除", "Button", GUILayout.Width(46));
                        using (new EditorGUI.DisabledScope(Phase.mines == null || Phase.mines.Length == 0))
                            if (GUILayout.Button("清空引爆雷", GUILayout.Width(76)))
                                Edit("清空引爆雷", () => Phase.mines = Array.Empty<RotationMineCell>());
                        break;
                    case RotationCanvasTool.Laser:
                        laserKindIndex = EditorGUILayout.Popup(laserKindIndex, LaserKindLabels, GUILayout.Width(86));
                        laserIceLayers = EditorGUILayout.Popup(laserIceLayers, IceLayerLabels, GUILayout.Width(68));
                        laserErase = GUILayout.Toggle(laserErase, "擦除", "Button", GUILayout.Width(44));
                        using (new EditorGUI.DisabledScope(Phase.lasers == null || Phase.lasers.Length == 0))
                            if (GUILayout.Button("清空激光", GUILayout.Width(64)))
                                Edit("清空激光砖", () => Phase.lasers = Array.Empty<RotationLaserCell>());
                        break;
                }
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(totalConflicts == 0))
                    if (GUILayout.Button(new GUIContent("清理冲突" + (totalConflicts > 0 ? "（" + totalConflicts + "）" : ""),
                        "移除与初始转轴重叠的轮廓格/预置块/激光砖，以及轮廓外的引爆雷")))
                        CleanAllConflicts("清理冲突项");
            }

            float side = Mathf.Max(260, Mathf.Min(position.width - 610, position.height - 290));
            Rect area = GUILayoutUtility.GetRect(side, side, GUILayout.ExpandWidth(true));
            Rect rect = new Rect(area.center.x - side / 2, area.y, side, side);
            RotationGridPreview.Draw(rect, Phase.cells, BuildGridSprites(sprites?[previewColor]), Level, axisPreviewTurn,
                ActiveTool, showMechanics || ActiveTool == RotationCanvasTool.InitialBoard || ActiveTool == RotationCanvasTool.Mine || ActiveTool == RotationCanvasTool.Laser,
                Phase.mines, phaseIndex, Phase.spawnBoard, Phase.lasers);
            Paint(rect);

            var m = RotationContourGenerator.ComputeMetrics(Phase.cells);
            int initCount = (phaseIndex == 0 ? Level.initialBoard?.Length ?? 0 : 0) + (Phase.spawnBoard?.Length ?? 0);
            int crateCount = (phaseIndex == 0 ? Level.initialBoard?.Count(c => c.crate) ?? 0 : 0) + (Phase.spawnBoard?.Count(c => c.crate) ?? 0);
            int mineCount = Phase.mines?.Length ?? 0;
            int laserCount = Phase.lasers?.Length ?? 0;
            int uncovered = UncoveredCrateCount();
            GUILayout.Label(m.CellCount + "格 · 转轴 " + RotationLevelEditorStorage.AxisLabel(Level)
                + " · 预置 " + initCount + (crateCount > 0 ? "(箱" + crateCount + ")" : "")
                + " · 雷 " + mineCount
                + (laserCount > 0 ? " · 激光 " + laserCount : "")
                + (totalConflicts > 0 ? " · 红底=冲突" : "")
                + (uncovered > 0 ? " · 红框=未覆盖木箱(" + uncovered + ")" : ""), EditorStyles.miniLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("识图工具", "导入或粘贴图片，生成13×13轮廓"))) RotationImageWindow.Open(this);
                if (GUILayout.Button("特征外扩一步")) PreviewSingle(RotationLevelEditorStorage.StripAxis(RotationContourGenerator.Expand(Phase.cells, Phase.cells.Length + 6), Level));
                if (GUILayout.Button("清空轮廓")) Edit("清空轮廓", () => { Phase.cells = Array.Empty<RotationCell>(); Phase.mines = Array.Empty<RotationMineCell>(); });
                if (GUILayout.Button("填充外框")) Edit("填充外框", () =>
                {
                    Phase.cells = RotationLevelEditorStorage.StripAxis(Enumerable.Range(-3, 7).SelectMany(y => Enumerable.Range(-3, 7).Select(x => new RotationCell(x, y))).Where(c => Math.Max(Math.Abs(c.x), Math.Abs(c.y)) == 3).ToArray(), Level);
                    Phase.mines = RotationLevelEditorStorage.StripOutOfBoundsMines(Phase.mines, Phase.cells);
                });
            }
            DrawValidation();
        }

        private void DrawValidation()
        {
            if (validation == null) return;
            showValidation = EditorGUILayout.Foldout(showValidation, "校验：" + validation.Errors.Count + "个错误 / " + validation.Warnings.Count + "条警告", true);
            if (!showValidation || validation.Errors.Count + validation.Warnings.Count == 0) return;
            using (var scroll = new EditorGUILayout.ScrollViewScope(validationScroll, GUILayout.Height(125)))
            {
                validationScroll = scroll.scrollPosition;
                foreach (var entry in validation.Errors.Select(message => (message, MessageType.Error))
                    .Concat(validation.Warnings.Select(message => (message, MessageType.Warning))))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.HelpBox(entry.message, entry.Item2);
                        var match = System.Text.RegularExpressions.Regex.Match(entry.message, @"^第(\d+)关(?: / 阶段(\d+))?");
                        if (match.Success && int.Parse(match.Groups[1].Value) >= FirstEditableNumber && GUILayout.Button("定位", GUILayout.Width(42)))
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
                string undoName = ActiveTool == RotationCanvasTool.Axis ? "绘制转轴"
                    : ActiveTool == RotationCanvasTool.InitialBoard ? "绘制预置方块"
                    : ActiveTool == RotationCanvasTool.Mine ? "绘制引爆雷"
                    : ActiveTool == RotationCanvasTool.Laser ? "绘制激光砖" : "绘制轮廓";
                Undo.RegisterCompleteObjectUndo(workspace, undoName);
            }
            if (painting && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && rect.Contains(e.mousePosition))
            {
                int x = Mathf.FloorToInt((e.mousePosition.x - rect.x) / rect.width * 13) - 6;
                int y = 6 - Mathf.FloorToInt((e.mousePosition.y - rect.y) / rect.height * 13);
                var c = new RotationCell(x, y);
                if (!lastPaint.HasValue || !lastPaint.Value.Equals(c))
                {
                    bool start = !lastPaint.HasValue;
                    switch (ActiveTool)
                    {
                        case RotationCanvasTool.Axis: PaintAxis(c, start); break;
                        case RotationCanvasTool.InitialBoard: PaintInitialBoard(c, start); break;
                        case RotationCanvasTool.Mine: PaintMine(c, start); break;
                        case RotationCanvasTool.Laser: PaintLaser(c, start); break;
                        default: PaintOutline(c); break;
                    }
                    lastPaint = c;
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

        private void PaintOutline(RotationCell c)
        {
            var set = new HashSet<RotationCell>(Phase.cells); int half = brushEnabled ? brushSize / 2 : 0;
            var blocked = new HashSet<RotationCell>(Level.AxisCells(0));
            bool remove = brushEnabled ? erase : set.Contains(c);
            for (int dy = -half; dy <= half; dy++) for (int dx = -half; dx <= half; dx++)
            {
                var p = new RotationCell(c.x + dx, c.y + dy);
                if (p.x == 0 && p.y == 0 || Math.Abs(p.x) > 6 || Math.Abs(p.y) > 6) continue;
                if (remove) set.Remove(p);
                else if (!blocked.Contains(p)) set.Add(p);
            }
            Phase.cells = RotationContourGenerator.Sanitize(set);
            previewPhases = null; previewDocument = null; EditorUtility.SetDirty(workspace); Changed();
        }

        private RotationCell InversePreviewCell(RotationCell shown)
        {
            var cell = shown;
            for (int i = 0; i < (axisPreviewTurn % 4 + 4) % 4; i++) cell = new RotationCell(cell.y, -cell.x);
            return cell;
        }

        /// <summary>Toggles one shaft cell. The clicked cell is in the previewed orientation; storage stays in the initial one.</summary>
        private void PaintAxis(RotationCell shown, bool strokeStart)
        {
            var cell = InversePreviewCell(shown);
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

        private RotationInitialBoardCell BuildInitialCell(RotationCell cell)
        {
            int ice = Mathf.Clamp(initialIceLayers, 0, 2);
            if (initialBrushIndex == 0) return new RotationInitialBoardCell(cell.x, cell.y, "crate", true, ice);
            if (initialBrushIndex == 1) return new RotationInitialBoardCell(cell.x, cell.y, "water", false, ice);
            if (initialBrushIndex == 2) return new RotationInitialBoardCell(cell.x, cell.y, "cement", false, 0);
            int typeIdx = Mathf.Clamp(initialBrushIndex - 3, 0, PieceTypes.Length - 1);
            return new RotationInitialBoardCell(cell.x, cell.y, PieceTypes[typeIdx], false, ice);
        }

        /// <summary>Places, updates, or erases one initialBoard / phase.spawnBoard cell (stored in initial orientation).</summary>
        private void PaintInitialBoard(RotationCell shown, bool strokeStart)
        {
            var cell = InversePreviewCell(shown);
            if (Math.Abs(cell.x) > 6 || Math.Abs(cell.y) > 6) return;
            var blocked = new HashSet<RotationCell>(Level.AxisCells(0)) { new RotationCell(0, 0) };
            bool targetPhaseSpawn = phaseIndex > 0 || editPhaseSpawnBoard;
            var source = targetPhaseSpawn ? Phase.spawnBoard : Level.initialBoard;
            var list = new List<RotationInitialBoardCell>(source ?? Array.Empty<RotationInitialBoardCell>());
            int existing = list.FindIndex(b => b.x == cell.x && b.y == cell.y);
            var desired = BuildInitialCell(cell);
            if (strokeStart)
                initialPaintRemove = initialErase || (existing >= 0 && list[existing].Equals(desired));
            if (initialPaintRemove)
            {
                if (existing < 0) return;
                list.RemoveAt(existing);
            }
            else
            {
                if (blocked.Contains(cell)) return;
                if (existing >= 0) list[existing] = desired;
                else list.Add(desired);
            }
            var updated = list.OrderByDescending(b => b.y).ThenBy(b => b.x).ToArray();
            if (targetPhaseSpawn) Phase.spawnBoard = updated;
            else Level.initialBoard = updated;
            previewPhases = null; previewDocument = null; EditorUtility.SetDirty(workspace); Changed();
        }

        /// <summary>Places, updates radius, or erases one mine on an outline cell (fixed outline coordinates).</summary>
        private void PaintMine(RotationCell cell, bool strokeStart)
        {
            if (Math.Abs(cell.x) > 6 || Math.Abs(cell.y) > 6) return;
            var outline = new HashSet<RotationCell>(Phase.cells ?? Array.Empty<RotationCell>());
            var list = new List<RotationMineCell>(Phase.mines ?? Array.Empty<RotationMineCell>());
            int existing = list.FindIndex(m => m.x == cell.x && m.y == cell.y);
            var desired = new RotationMineCell(cell.x, cell.y, Mathf.Clamp(mineRadius, 1, 3));
            if (strokeStart)
                minePaintRemove = mineErase || (existing >= 0 && list[existing].Equals(desired));
            if (minePaintRemove)
            {
                if (existing < 0) return;
                list.RemoveAt(existing);
            }
            else
            {
                if (!outline.Contains(cell)) { status = "引爆雷必须放置在虚线轮廓格子内。"; return; }
                if (existing >= 0) list[existing] = desired;
                else list.Add(desired);
            }
            Phase.mines = list.OrderByDescending(m => m.y).ThenBy(m => m.x).ToArray();
            previewPhases = null; previewDocument = null; EditorUtility.SetDirty(workspace); Changed();
        }

        /// <summary>Places, updates kind/ice, or erases one laser brick on the board (stored in initial orientation).</summary>
        private void PaintLaser(RotationCell shown, bool strokeStart)
        {
            var cell = InversePreviewCell(shown);
            if (Math.Abs(cell.x) > 6 || Math.Abs(cell.y) > 6) return;
            var blocked = new HashSet<RotationCell>(Level.AxisCells(0)) { new RotationCell(0, 0) };
            string baseKind = LaserKindValues[Mathf.Clamp(laserKindIndex, 0, LaserKindValues.Length - 1)];
            string storedKind = RotationLaserCell.RotateKind(baseKind, -axisPreviewTurn);
            var desired = new RotationLaserCell(cell.x, cell.y, storedKind, Mathf.Clamp(laserIceLayers, 0, 2));
            var list = new List<RotationLaserCell>(Phase.lasers ?? Array.Empty<RotationLaserCell>());
            int existing = list.FindIndex(l => l.x == cell.x && l.y == cell.y);
            if (strokeStart)
                laserPaintRemove = laserErase || (existing >= 0 && list[existing].Equals(desired));
            if (laserPaintRemove)
            {
                if (existing < 0) return;
                list.RemoveAt(existing);
            }
            else
            {
                if (blocked.Contains(cell)) { status = "激光砖不能占用转轴格或轴心。"; return; }
                if (existing >= 0) list[existing] = desired;
                else list.Add(desired);
            }
            Phase.lasers = list.OrderByDescending(l => l.y).ThenBy(l => l.x).ToArray();
            previewPhases = null; previewDocument = null; EditorUtility.SetDirty(workspace); Changed();
        }

        private int AxisConflicts()
        {
            var blocked = new HashSet<RotationCell>(Level.AxisCells(0)) { new RotationCell(0, 0) };
            return Level.phases.Sum(p => p.cells?.Count(blocked.Contains) ?? 0);
        }
        private int InitialBoardAxisConflicts()
        {
            var blocked = new HashSet<RotationCell>(Level.AxisCells(0)) { new RotationCell(0, 0) };
            int init = Level.initialBoard?.Count(c => blocked.Contains(c.Position)) ?? 0;
            int spawn = Level.phases.Sum(p => p.spawnBoard?.Count(c => blocked.Contains(c.Position)) ?? 0);
            return init + spawn;
        }
        private int LaserAxisConflicts()
        {
            var blocked = new HashSet<RotationCell>(Level.AxisCells(0)) { new RotationCell(0, 0) };
            return Level.phases.Sum(p => p.lasers?.Count(l => blocked.Contains(l.Position)) ?? 0);
        }
        private int OutOfBoundsMineConflicts()
        {
            int count = 0;
            foreach (var p in Level.phases)
            {
                if (p.mines == null || p.mines.Length == 0) continue;
                var inside = new HashSet<RotationCell>(p.cells ?? Array.Empty<RotationCell>());
                count += p.mines.Count(m => !inside.Contains(m.Position));
            }
            return count;
        }
        private int TotalConflicts() => AxisConflicts() + InitialBoardAxisConflicts() + OutOfBoundsMineConflicts() + LaserAxisConflicts();
        private int UncoveredCrateCount()
        {
            var crates = (Level.initialBoard ?? Array.Empty<RotationInitialBoardCell>())
                .Concat(Level.phases.SelectMany(p => p.spawnBoard ?? Array.Empty<RotationInitialBoardCell>()))
                .Where(c => c.crate)
                .ToArray();
            if (crates.Length == 0) return 0;
            var mines = Level.phases.SelectMany(p => p.mines ?? Array.Empty<RotationMineCell>()).ToArray();
            var lasers = Level.phases.SelectMany(p => p.lasers ?? Array.Empty<RotationLaserCell>()).ToArray();
            if (mines.Length == 0 && lasers.Length == 0) return crates.Length;
            return crates.Count(c =>
                !mines.Any(m => Math.Max(Math.Abs(c.x - m.x), Math.Abs(c.y - m.y)) <= m.radius)
                && !lasers.Any(ls => ((ls.kind == "h" || ls.kind == "cross") && ls.y == c.y)
                    || ((ls.kind == "v" || ls.kind == "cross") && ls.x == c.x)));
        }

        private void CleanAllConflicts(string undoName) => Edit(undoName, () =>
        {
            int removedCells = 0, removedMines = 0, removedSpawn = 0, removedLasers = 0;
            foreach (var phase in Level.phases)
            {
                var kept = RotationLevelEditorStorage.StripAxis(phase.cells, Level);
                removedCells += phase.cells.Length - kept.Length; phase.cells = kept;
                var keptMines = RotationLevelEditorStorage.StripOutOfBoundsMines(phase.mines, phase.cells);
                removedMines += (phase.mines?.Length ?? 0) - keptMines.Length; phase.mines = keptMines;
                var keptSpawn = RotationLevelEditorStorage.StripInitialBoardAxis(phase.spawnBoard, Level);
                removedSpawn += (phase.spawnBoard?.Length ?? 0) - keptSpawn.Length; phase.spawnBoard = keptSpawn;
                var keptLasers = RotationLevelEditorStorage.StripLasersAxis(phase.lasers, Level);
                removedLasers += (phase.lasers?.Length ?? 0) - keptLasers.Length; phase.lasers = keptLasers;
            }
            var keptInit = RotationLevelEditorStorage.StripInitialBoardAxis(Level.initialBoard, Level);
            int removedInit = (Level.initialBoard?.Length ?? 0) - keptInit.Length;
            Level.initialBoard = keptInit;
            status = "已清理冲突项：轮廓格 " + removedCells + "、预置块 " + (removedInit + removedSpawn)
                + "、轮廓外引爆雷 " + removedMines + "、激光砖 " + removedLasers + "（可撤销）";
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
                int axisChoice = EditorGUILayout.Popup(new GUIContent("转轴形状", "转轴以原点为中心随结构一起旋转；轮廓与预置块需避开初始转轴障碍格与中心点"), axisIndex, axisNames);
                if (axisChoice != axisIndex)
                {
                    if (axisChoice == axisNames.Length - 1)
                    {
                        var start = Level.AxisCells(0);
                        Edit("自定义转轴", () => { Level.axisCells = (RotationCell[])start.Clone(); Level.axisShape = RotationAxisGeometry.Custom; });
                        ActiveTool = RotationCanvasTool.Axis; status = "已从当前形状开始自定义；在画布上点击格子增删转轴格。";
                    }
                    else SetAxisShape(RotationAxisGeometry.Shapes[axisChoice]);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("逆时针转90°", "改变转轴初始方向（结果为自定义转轴）"))) TransformAxis("旋转转轴", c => new RotationCell(-c.y, c.x));
                    if (GUILayout.Button(new GUIContent("左右镜像", "结果为自定义转轴"))) TransformAxis("镜像转轴", c => new RotationCell(-c.x, c.y));
                }
                EditorGUILayout.LabelField("转轴格数 / 关卡ID", Level.AxisCells(0).Length + " 格 · " + Level.id, EditorStyles.miniLabel);

                EditorGUILayout.Space();
                foldMechanics = EditorGUILayout.Foldout(foldMechanics, "关卡与阶段旋转机制 / 背景", true, EditorStyles.foldoutHeader);
                if (foldMechanics) DrawLevelMechanicsProperties();

                EditorGUILayout.Space();
                foldDeck = EditorGUILayout.Foldout(foldDeck, "发牌与特殊块规则 (deck)" + (Level.HasCustomDeck || Phase.HasCustomDeck ? " ●" : ""), true, EditorStyles.foldoutHeader);
                if (foldDeck) DrawDeckProperties();

                EditorGUILayout.Space();
                foldBoardItems = EditorGUILayout.Foldout(foldBoardItems, "预置残局、冰封、地雷与激光砖", true, EditorStyles.foldoutHeader);
                if (foldBoardItems) DrawBoardItemsSummary();

                EditorGUILayout.Space();
                foldGeneration = EditorGUILayout.Foldout(foldGeneration, "程序化阶段生成 / 批量工具", true, EditorStyles.foldoutHeader);
                if (foldGeneration) DrawGenerationTools();

                if (previewPhases != null || previewDocument != null) DrawGenerationPreview();
                EditorGUILayout.Space();
                EditorGUILayout.HelpBox(scheme != RotationEditorScheme.Main
                    ? "此关存入副本 / 整套存入副本会写入独立方案副本（不改动正式主线）。"
                    : "应用此关 / 全部应用会写入正式主线。修改玩法配置时需同步存档校验。", MessageType.Info);
            }
        }

        private void DrawLevelMechanicsProperties()
        {
            using (new EditorGUI.IndentLevelScope())
            {
                DrawBackgroundProperties();
                EditorGUILayout.Space();
                int curTorque = Mathf.Max(0, Array.IndexOf(TorqueModeValues, Level.torqueMode ?? string.Empty));
                int curPhaseTorque = Mathf.Max(0, Array.IndexOf(PhaseTorqueValues, Phase.torqueMode ?? string.Empty));
                EditorGUI.BeginChangeCheck();
                int nextTorque = EditorGUILayout.Popup("整关旋转模式", curTorque, TorqueModeNames);
                int nextLock = Mathf.Max(0, EditorGUILayout.IntField(new GUIContent("整关锁轴步数", "0=不锁轴；N>0=开局前N次有效投放锁死力矩旋转"), Level.lockTorqueDrops));
                int nextPhaseTorque = EditorGUILayout.Popup("当前阶段旋转覆写", curPhaseTorque, PhaseTorqueNames);
                int nextPhaseLock = Mathf.Max(0, EditorGUILayout.IntField(new GUIContent("当前阶段锁轴步数", "0=不额外锁轴；N>0=进入本阶段后前N次投放锁轴"), Phase.lockTorqueDrops));
                if (EditorGUI.EndChangeCheck())
                {
                    Edit("修改关卡与阶段机制", () =>
                    {
                        Level.torqueMode = TorqueModeValues[Mathf.Clamp(nextTorque, 0, TorqueModeValues.Length - 1)];
                        Level.lockTorqueDrops = nextLock;
                        Phase.torqueMode = PhaseTorqueValues[Mathf.Clamp(nextPhaseTorque, 0, PhaseTorqueValues.Length - 1)];
                        Phase.lockTorqueDrops = nextPhaseLock;
                    });
                }
            }
        }

        private void DrawDeckProperties()
        {
            using (new EditorGUI.IndentLevelScope())
            {
                GUILayout.Label("整关默认发牌规则 (level.deck)", EditorStyles.boldLabel);
                DrawDeckEditor(Level.deck ?? new RotationLevelDeckConfig(), Level.HasCustomDeck, () => Level.deck = new RotationLevelDeckConfig());
                if (Level.phases.Length > 1 || Phase.HasCustomDeck)
                {
                    EditorGUILayout.Space(4);
                    foldPhaseDeck = EditorGUILayout.Foldout(foldPhaseDeck,
                        "当前阶段独立覆写 (phase.deck)" + (Phase.HasCustomDeck ? " ● 已启用" : "（未覆写，继承整关）"), true);
                    if (foldPhaseDeck)
                        DrawDeckEditor(Phase.deck ?? new RotationLevelDeckConfig(), Phase.HasCustomDeck, () => Phase.deck = new RotationLevelDeckConfig());
                }
            }
        }

        private void DrawDeckEditor(RotationLevelDeckConfig deck, bool hasCustom, Action resetDeck)
        {
            // Water percentage
            bool customWater = deck.waterPercent >= 0;
            int nextWater = deck.waterPercent;
            using (new EditorGUILayout.HorizontalScope())
            {
                bool toggleWater = EditorGUILayout.ToggleLeft("自定义水玻璃%", customWater, GUILayout.Width(115));
                if (toggleWater != customWater) nextWater = toggleWater ? 20 : -1;
                using (new EditorGUI.DisabledScope(!toggleWater))
                    nextWater = toggleWater ? EditorGUILayout.IntSlider(Mathf.Clamp(nextWater, 0, 100), 0, 100) : -1;
            }
            if (nextWater != deck.waterPercent)
                Edit("修改水玻璃概率", () => { deck.waterPercent = nextWater; });

            // Cement percentage
            bool customCement = deck.cementPercent >= 0;
            int nextCement = deck.cementPercent;
            using (new EditorGUILayout.HorizontalScope())
            {
                bool toggleCement = EditorGUILayout.ToggleLeft("自定义水泥%", customCement, GUILayout.Width(115));
                if (toggleCement != customCement) nextCement = toggleCement ? 10 : -1;
                using (new EditorGUI.DisabledScope(!toggleCement))
                    nextCement = toggleCement ? EditorGUILayout.IntSlider(Mathf.Clamp(nextCement, 0, 100), 0, 100) : -1;
            }
            if (nextCement != deck.cementPercent)
                Edit("修改水泥概率", () => { deck.cementPercent = nextCement; });

            if (deck.waterPercent >= 0 && deck.cementPercent >= 0 && deck.waterPercent + deck.cementPercent > 100)
                EditorGUILayout.HelpBox("水玻璃与水泥概率之和不能超过 100%。", MessageType.Error);

            // First piece color
            int firstIdx = Mathf.Max(0, Array.IndexOf(FirstPieceValues, deck.firstPieceColor ?? string.Empty));
            int nextFirst = EditorGUILayout.Popup("首块固定色", firstIdx, FirstPieceLabels);
            if (nextFirst != firstIdx)
                Edit("修改首块颜色", () => { deck.firstPieceColor = FirstPieceValues[nextFirst]; });

            // Restricted colors
            GUILayout.Label("限定颜色池（全不选=默认7色）", EditorStyles.miniLabel);
            var currentColors = new HashSet<string>(deck.colors ?? Array.Empty<string>(), StringComparer.Ordinal);
            bool colorsChanged = false;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(12);
                for (int i = 0; i < PieceTypes.Length; i++)
                {
                    bool on = currentColors.Contains(PieceTypes[i]);
                    bool nextOn = GUILayout.Toggle(on, PieceTypes[i], "Button", GUILayout.Height(20));
                    if (nextOn != on) { if (nextOn) currentColors.Add(PieceTypes[i]); else currentColors.Remove(PieceTypes[i]); colorsChanged = true; }
                }
            }
            if (colorsChanged)
                Edit("修改发牌颜色池", () => { deck.colors = PieceTypes.Where(currentColors.Contains).ToArray(); });

            // Excluded shapes
            GUILayout.Label("排除基础形状（全不选=标准7-bag）", EditorStyles.miniLabel);
            var currentExcl = new HashSet<string>(deck.excludeShapes ?? Array.Empty<string>(), StringComparer.Ordinal);
            bool exclChanged = false;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(12);
                for (int i = 0; i < PieceTypes.Length; i++)
                {
                    bool on = currentExcl.Contains(PieceTypes[i]);
                    bool nextOn = GUILayout.Toggle(on, PieceTypes[i], "Button", GUILayout.Height(20));
                    if (nextOn != on) { if (nextOn) currentExcl.Add(PieceTypes[i]); else currentExcl.Remove(PieceTypes[i]); exclChanged = true; }
                }
            }
            if (exclChanged)
                Edit("修改排除形状", () => { deck.excludeShapes = PieceTypes.Where(currentExcl.Contains).ToArray(); });

            // 1x1 Dot settings
            EditorGUI.BeginChangeCheck();
            int nextDotInterval = Mathf.Max(0, EditorGUILayout.IntField(new GUIContent("小豆固定间隔", "0=关闭；每N块必出1颗1×1补洞小豆"), deck.dotInterval));
            int nextEndgameDot = Mathf.Max(0, EditorGUILayout.IntField(new GUIContent("终局小豆阈值", "0=关闭；轮廓未占空位≤N时55%概率出1×1小豆"), deck.endgameDotThreshold));
            if (EditorGUI.EndChangeCheck())
                Edit("修改小豆发牌参数", () => { deck.dotInterval = nextDotInterval; deck.endgameDotThreshold = nextEndgameDot; });

            using (new EditorGUI.DisabledScope(!hasCustom))
                if (GUILayout.Button("重置此发牌规则为默认"))
                    Edit("重置发牌规则", resetDeck);
        }

        private void DrawBoardItemsSummary()
        {
            using (new EditorGUI.IndentLevelScope())
            {
                int initCount = Level.initialBoard?.Length ?? 0;
                int initCrate = Level.initialBoard?.Count(c => c.crate) ?? 0;
                int initIce = Level.initialBoard?.Count(c => c.ice > 0) ?? 0;
                int spawnCount = Phase.spawnBoard?.Length ?? 0;
                int spawnCrate = Phase.spawnBoard?.Count(c => c.crate) ?? 0;
                int spawnIce = Phase.spawnBoard?.Count(c => c.ice > 0) ?? 0;
                int mineCount = Phase.mines?.Length ?? 0;
                int laserCount = Phase.lasers?.Length ?? 0;
                int uncovered = UncoveredCrateCount();
                EditorGUILayout.LabelField("开局预置块", initCount + " 格（木箱 " + initCrate + " / 冰封 " + initIce + "）");
                if (Level.phases.Length > 1 || spawnCount > 0)
                    EditorGUILayout.LabelField("本阶段增量刷入", spawnCount + " 格（木箱 " + spawnCrate + " / 冰封 " + spawnIce + "）");
                EditorGUILayout.LabelField("当前阶段引爆雷 / 激光砖", "地雷 " + mineCount + " 颗 · 激光砖 " + laserCount + " 块");
                if (uncovered > 0)
                    EditorGUILayout.HelpBox("有 " + uncovered + " 个木箱在初始角度未落入任何引爆雷或激光覆盖范围内（画布已红框标出），请调整木箱、引爆雷或激光砖位置。", MessageType.Warning);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("编辑预置块")) { ActiveTool = RotationCanvasTool.InitialBoard; showMechanics = true; }
                    if (GUILayout.Button("编辑引爆雷")) { ActiveTool = RotationCanvasTool.Mine; showMechanics = true; }
                    if (GUILayout.Button("编辑激光砖")) { ActiveTool = RotationCanvasTool.Laser; showMechanics = true; }
                }
            }
        }

        private void DrawGenerationTools()
        {
            using (new EditorGUI.IndentLevelScope())
            {
                GUILayout.Label("单关阶段生成", EditorStyles.boldLabel);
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
            }
        }

        private void SetAxisShape(string shape) => Edit("修改转轴形状", () =>
        {
            Level.axisShape = shape; Level.axisCells = Array.Empty<RotationCell>(); int removedCells = 0, removedMines = 0, removedSpawn = 0, removedLasers = 0;
            foreach (var phase in Level.phases)
            {
                var kept = RotationLevelEditorStorage.StripAxis(phase.cells, Level);
                removedCells += phase.cells.Length - kept.Length; phase.cells = kept;
                var keptMines = RotationLevelEditorStorage.StripOutOfBoundsMines(phase.mines, phase.cells);
                removedMines += (phase.mines?.Length ?? 0) - keptMines.Length; phase.mines = keptMines;
                var keptSpawn = RotationLevelEditorStorage.StripInitialBoardAxis(phase.spawnBoard, Level);
                removedSpawn += (phase.spawnBoard?.Length ?? 0) - keptSpawn.Length; phase.spawnBoard = keptSpawn;
                var keptLasers = RotationLevelEditorStorage.StripLasersAxis(phase.lasers, Level);
                removedLasers += (phase.lasers?.Length ?? 0) - keptLasers.Length; phase.lasers = keptLasers;
            }
            var keptInit = RotationLevelEditorStorage.StripInitialBoardAxis(Level.initialBoard, Level);
            int removedInit = (Level.initialBoard?.Length ?? 0) - keptInit.Length;
            Level.initialBoard = keptInit;
            status = "转轴改为" + RotationAxisGeometry.DisplayName(shape)
                + (removedCells + removedInit + removedSpawn + removedMines + removedLasers > 0
                    ? "，已移除冲突轮廓格 " + removedCells + "、预置块 " + (removedInit + removedSpawn) + "、引爆雷 " + removedMines + "、激光砖 " + removedLasers + "（可撤销）" : "");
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
            previewLevelIndex = first; previewIndex = 0; previewBaseState = RotationLevelJson.SerializeDraft(Document); Repaint();
        }
        private void SetGeneratedPreview(RotationContourGenerator.GeneratedPhase[] generated, string style)
        {
            var phases = RotationLevelEditorStorage.CreatePhases(Level, generated, style, Level.Goal, Level.Drops);
            previewDocument = null; previewLevelId = Level.id; previewIndex = 0; previewSingle = false;
            previewPhases = phases; previewBaseState = RotationLevelJson.SerializeDraft(Document); Repaint();
        }
        private void PreviewSingle(RotationCell[] cells)
        {
            previewDocument = null; previewLevelId = Level.id; previewPhaseId = Phase.id; previewIndex = 0;
            var phase = Phase.Clone(); phase.cells = cells;
            phase.mines = RotationLevelEditorStorage.StripOutOfBoundsMines(phase.mines, cells);
            previewPhases = new[] { phase };
            // Single-result preview updates only this existing stage, retaining its ID.
            previewSingle = true; previewBaseState = RotationLevelJson.SerializeDraft(Document);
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
                int li = Mathf.Clamp(previewLevelIndex, FirstEditableIndex, levels.Length - 1);
                li = EditorGUILayout.IntSlider("预览关卡", li + 1, FirstEditableNumber, levels.Length) - 1;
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
            RotationGridPreview.Draw(rect, phases[index].cells, BuildGridSprites(sprites?[previewColor]), previewAxis, 0,
                RotationCanvasTool.Outline, true, phases[index].mines, index, phases[index].spawnBoard, phases[index].lasers);
            var original = previewDocument != null ? Document.levels.FirstOrDefault(l => l.id == previewDocument.levels[previewLevelIndex].id) : Level;
            GUILayout.Label(previewSingle ? "替换当前阶段轮廓" : "原" + (original?.phases.Length ?? 0) + "阶段 → 新" + phases.Length + "阶段");
            var oldCells = previewSingle ? Phase.cells : original?.phases.LastOrDefault()?.cells;
            bool sameContour = oldCells != null && new HashSet<RotationCell>(oldCells).SetEquals(phases.Last().cells);
            GUILayout.Label(sameContour ? "终态轮廓未改变" : "终态轮廓有变化（或新增）");
            if (previewDocument != null) GUILayout.Label("总关卡数：" + Document.levels.Length + " → " + previewDocument.levels.Length);
            GUILayout.Label(string.Join(" → ", phases.Select(p => p.cells.Length + "格")), EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("采用预览", "将预览放入当前方案的工作草稿")))
                {
                    if (previewBaseState != RotationLevelJson.SerializeDraft(Document) || (previewDocument == null &&
                        (previewLevelId != Level.id || previewSingle && previewPhaseId != Phase.id)))
                    { ClearPreview(); error = "草稿或预览目标已变化，请重新生成预览。"; return; }
                    if (previewDocument != null)
                    {
                        var doc = previewDocument; int selected = previewLevelIndex;
                        Edit("批量生成关卡", () => { workspace.document = doc; levelIndex = selected; phaseIndex = 0; });
                        error = null; status = "批量预览已采用到当前方案的草稿。";
                    }
                    else if (previewLevelId == Level.id)
                    {
                        var ps = previewPhases; bool single = previewSingle;
                        Edit("应用生成阶段", () =>
                        {
                            if (single) { Phase.cells = ps[0].cells; Phase.mines = ps[0].mines; }
                            else { Level.phases = ps; phaseIndex = 0; }
                        });
                    }
                    previewSingle = false;
                }
                if (GUILayout.Button("取消")) ClearPreview();
            }
        }
        internal bool MatchesImageTarget(string expectedLevelId, string expectedPhaseId) =>
            HasEditableLevels && Level.id == expectedLevelId && Phase.id == expectedPhaseId;

        internal string ImageTargetLabel => SchemeLabels[(int)scheme] + " · " + Level.name + " · " + Phase.name;
        internal RotationLevelConfig SelectedLevelConfig => HasEditableLevels ? Level : null;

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
                    Phase.mines = RotationLevelEditorStorage.StripOutOfBoundsMines(Phase.mines, Phase.cells);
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
        private static GUIStyle badgeStyle;
        private static GUIStyle BadgeStyle => badgeStyle ?? (badgeStyle = new GUIStyle(EditorStyles.miniBoldLabel)
        {
            alignment = TextAnchor.LowerRight,
            fontSize = 9,
            normal = { textColor = new Color(1f, .96f, .82f) },
        });

        public static void Draw(Rect rect, RotationCell[] cells, Sprite fill, Sprite axis, RotationLevelConfig level = null, int axisTurn = 0, bool axisEditing = false, Sprite pivot = null)
        {
            var sprites = new RotationGridSprites { OutlineFill = fill, AxisArm = axis, Pivot = pivot };
            Draw(rect, cells, sprites, level, axisTurn, axisEditing ? RotationCanvasTool.Axis : RotationCanvasTool.Outline, false, null);
        }

        public static void Draw(Rect rect, RotationCell[] cells, RotationGridSprites sprites, RotationLevelConfig level,
            int axisTurn, RotationCanvasTool activeTool, bool showMechanics, RotationMineCell[] phaseMines,
            int phaseIndex = 0, RotationInitialBoardCell[] phaseSpawnBoard = null, RotationLaserCell[] phaseLasers = null)
        {
            float side = Mathf.Min(rect.width, rect.height);
            rect = new Rect(rect.x + (rect.width - side) / 2, rect.y, side, side);
            RotationLevelBackgroundPreview.Draw(rect, level);
            float size = rect.width / 13f;

            var set = new HashSet<RotationCell>(cells ?? Array.Empty<RotationCell>());
            var shaft = new HashSet<RotationCell>(level?.AxisCells(axisTurn) ?? RotationAxisGeometry.Cells(RotationAxisGeometry.Point));
            var initialShaft = new HashSet<RotationCell>(level?.AxisCells(0) ?? RotationAxisGeometry.Cells(RotationAxisGeometry.Point)) { new RotationCell(0, 0) };
            int radius = RotationAxisGeometry.CustomRadius;

            var mines = showMechanics && phaseMines != null ? phaseMines : Array.Empty<RotationMineCell>();
            var mineMap = new Dictionary<RotationCell, RotationMineCell>();
            var blastSet = new HashSet<RotationCell>();
            foreach (var m in mines)
            {
                mineMap[m.Position] = m;
                for (int dy = -m.radius; dy <= m.radius; dy++)
                    for (int dx = -m.radius; dx <= m.radius; dx++)
                        blastSet.Add(new RotationCell(m.x + dx, m.y + dy));
            }

            var lasers = showMechanics && phaseLasers != null ? phaseLasers : Array.Empty<RotationLaserCell>();
            var laserMap = new Dictionary<RotationCell, RotationLaserCell>();
            var laserBeamSet = new HashSet<RotationCell>();
            var conflictLaserDisplay = new HashSet<RotationCell>();
            foreach (var ls in lasers)
            {
                var disp = RotateCell(ls.Position, axisTurn);
                string rotatedKind = RotationLaserCell.RotateKind(ls.kind, axisTurn);
                laserMap[disp] = new RotationLaserCell(disp.x, disp.y, rotatedKind, ls.ice);
                if (initialShaft.Contains(ls.Position)) conflictLaserDisplay.Add(disp);
                if (rotatedKind == "h" || rotatedKind == "cross")
                    for (int x = -6; x <= 6; x++) laserBeamSet.Add(new RotationCell(x, disp.y));
                if (rotatedKind == "v" || rotatedKind == "cross")
                    for (int y = -6; y <= 6; y++) laserBeamSet.Add(new RotationCell(disp.x, y));
            }

            var allLevelMines = level?.phases != null ? level.phases.SelectMany(p => p?.mines ?? Array.Empty<RotationMineCell>()).ToArray() : mines;
            var allLevelLasers = level?.phases != null ? level.phases.SelectMany(p => p?.lasers ?? Array.Empty<RotationLaserCell>()).ToArray() : lasers;

            var initMap = new Dictionary<RotationCell, RotationInitialBoardCell>();
            var uncoveredCrateDisplay = new HashSet<RotationCell>();
            var conflictInitDisplay = new HashSet<RotationCell>();
            if (showMechanics)
            {
                var seeded = Enumerable.Empty<RotationInitialBoardCell>();
                if (phaseIndex == 0 && level?.initialBoard != null) seeded = seeded.Concat(level.initialBoard);
                if (phaseSpawnBoard != null) seeded = seeded.Concat(phaseSpawnBoard);
                foreach (var b in seeded)
                {
                    var disp = RotateCell(b.Position, axisTurn);
                    initMap[disp] = b;
                    if (initialShaft.Contains(b.Position)) conflictInitDisplay.Add(disp);
                    if (b.crate
                        && !allLevelMines.Any(m => Math.Max(Math.Abs(b.x - m.x), Math.Abs(b.y - m.y)) <= m.radius)
                        && !allLevelLasers.Any(ls => ((ls.kind == "h" || ls.kind == "cross") && ls.y == b.y)
                            || ((ls.kind == "v" || ls.kind == "cross") && ls.x == b.x)))
                        uncoveredCrateDisplay.Add(disp);
                }
            }

            bool axisEditing = activeTool == RotationCanvasTool.Axis;
            bool mineEditing = activeTool == RotationCanvasTool.Mine;
            bool laserEditing = activeTool == RotationCanvasTool.Laser;

            for (int row = 0; row < 13; row++) for (int col = 0; col < 13; col++)
            {
                var c = new RotationCell(col - 6, 6 - row);
                var tile = new Rect(rect.x + col * size, rect.y + row * size, size, size);
                if (axisEditing && Math.Abs(c.x) <= radius && Math.Abs(c.y) <= radius)
                    EditorGUI.DrawRect(tile, new Color(1, 1, 1, .06f));
                EditorGUI.DrawRect(new Rect(tile.x, tile.y, tile.width, 1), new Color(1, 1, 1, .11f));
                EditorGUI.DrawRect(new Rect(tile.x, tile.y, 1, tile.height), new Color(1, 1, 1, .11f));

                if (c.x == 0 && c.y == 0 && !shaft.Contains(c))
                    EditorGUI.DrawRect(new Rect(tile.center.x - size * .15f, tile.center.y - size * .15f, size * .3f, size * .3f), new Color(1, .6f, .15f, .8f));

                bool center = shaft.Contains(c);
                bool inOutline = set.Contains(c);

                // 1. Outline fill & contour lines
                if (inOutline && !center)
                {
                    DrawTileSprite(tile, sprites.OutlineFill, new Color(.2f, .8f, 1f, .55f), 2f, showMechanics ? .55f : 1f);
                    if (initialShaft.Contains(c))
                        EditorGUI.DrawRect(new Rect(tile.x + 2, tile.y + 2, size - 4, size - 4), new Color(1, .15f, .15f, .55f));
                }

                // 2. Mine blast zone & laser beam line tints
                if (blastSet.Contains(c))
                    EditorGUI.DrawRect(new Rect(tile.x + 1, tile.y + 1, size - 2, size - 2),
                        new Color(1f, .52f, .10f, mineEditing ? .26f : .14f));
                if (laserBeamSet.Contains(c))
                    EditorGUI.DrawRect(new Rect(tile.x + 1, tile.y + 1, size - 2, size - 2),
                        new Color(.35f, .92f, 1f, laserEditing ? .24f : .12f));

                // 3. Shaft cell
                if (center)
                {
                    var sp = c.x == 0 && c.y == 0 && sprites.Pivot != null ? sprites.Pivot : sprites.AxisArm;
                    DrawTileSprite(tile, sp, new Color(.88f, .74f, .44f), 2f, 1f);
                    if (c.x == 0 && c.y == 0 && showMechanics && sprites.AxisLock != null && level != null)
                    {
                        var curPh = phaseIndex >= 0 && phaseIndex < (level.phases?.Length ?? 0) ? level.phases[phaseIndex] : null;
                        bool lockedPreview = level.lockTorqueDrops > 0 || curPh != null && (curPh.torqueMode == "locked" || curPh.lockTorqueDrops > 0);
                        if (lockedPreview) DrawTileSprite(tile, sprites.AxisLock, Color.white, size * .08f, 1f);
                    }
                    if (inOutline && initialShaft.Contains(c))
                        EditorGUI.DrawRect(new Rect(tile.x + 2, tile.y + 2, size - 4, size - 4), new Color(1, .15f, .15f, .55f));
                }

                // 4. Pre-placed initialBoard / spawnBoard blocks (rotated with axisTurn)
                if (initMap.TryGetValue(c, out var initCell))
                {
                    var sp = sprites.ResolveInitial(initCell);
                    Color fallback = initCell.crate ? new Color(.78f, .52f, .22f)
                        : initCell.color == "water" ? new Color(.22f, .78f, .96f)
                        : initCell.color == "cement" ? new Color(.48f, .53f, .60f)
                        : new Color(.95f, .75f, .25f);
                    DrawTileSprite(tile, sp, fallback, 2.5f, 1f);
                    if (initCell.ice > 0)
                    {
                        var iceSp = initCell.ice >= 2 ? sprites.Ice2 : sprites.Ice1;
                        if (iceSp != null) DrawTileSprite(tile, iceSp, new Color(.62f, .93f, 1f, .4f), 1.5f, 1f);
                        else
                        {
                            EditorGUI.DrawRect(new Rect(tile.x + 2, tile.y + 2, size - 4, size - 4),
                                new Color(.62f, .93f, 1f, initCell.ice >= 2 ? .42f : .26f));
                            DrawBorder(new Rect(tile.x + 1.5f, tile.y + 1.5f, size - 3f, size - 3f),
                                new Color(.72f, .96f, 1f, .95f), initCell.ice >= 2 ? 2.2f : 1.4f);
                        }
                        GUI.Label(new Rect(tile.x, tile.y, tile.width - 2, tile.height - 1), "冰" + initCell.ice, BadgeStyle);
                    }
                    if (conflictInitDisplay.Contains(c))
                        EditorGUI.DrawRect(new Rect(tile.x + 2, tile.y + 2, size - 4, size - 4), new Color(1, .12f, .12f, .55f));
                    if (uncoveredCrateDisplay.Contains(c))
                        DrawBorder(tile, new Color(1f, .2f, .2f, .98f), 2.5f);
                }

                // 5. Laser brick badge
                if (laserMap.TryGetValue(c, out var laser))
                {
                    var lsSp = laser.kind == "cross" ? sprites.Laser : sprites.LaserHorizontal ?? sprites.Laser;
                    DrawTileSprite(tile, lsSp, new Color(.25f, .95f, 1f), 2f, 1f);
                    if (laser.ice > 0)
                    {
                        var iceSp = laser.ice >= 2 ? sprites.Ice2 : sprites.Ice1;
                        if (iceSp != null) DrawTileSprite(tile, iceSp, new Color(.62f, .93f, 1f, .4f), 1.5f, 1f);
                        else DrawBorder(new Rect(tile.x + 1.5f, tile.y + 1.5f, size - 3f, size - 3f), new Color(.72f, .96f, 1f, .95f), 1.8f);
                    }
                    if (conflictLaserDisplay.Contains(c))
                        EditorGUI.DrawRect(new Rect(tile.x + 2, tile.y + 2, size - 4, size - 4), new Color(1, .12f, .12f, .55f));
                    string kindTag = laser.kind == "h" ? "横" : laser.kind == "v" ? "竖" : "十";
                    if (laser.ice > 0) kindTag += "·冰" + laser.ice;
                    GUI.Label(new Rect(tile.x, tile.y, tile.width - 2, tile.height - 1), kindTag, BadgeStyle);
                }

                // 6. Mine badge on top
                if (mineMap.TryGetValue(c, out var mine))
                {
                    DrawTileSprite(tile, sprites.Mine, new Color(1f, .32f, .18f), 3f, 1f);
                    if (!inOutline)
                        EditorGUI.DrawRect(new Rect(tile.x + 2, tile.y + 2, size - 4, size - 4), new Color(1, .1f, .1f, .55f));
                    int span = mine.radius * 2 + 1;
                    GUI.Label(new Rect(tile.x, tile.y, tile.width - 2, tile.height - 1), span + "×" + span, BadgeStyle);
                }

                // 7. Outline border lines on top so silhouette stays crisp
                if (inOutline && !center)
                {
                    Color line = new Color(.7f, .95f, 1f);
                    if (!set.Contains(new RotationCell(c.x, c.y + 1))) EditorGUI.DrawRect(new Rect(tile.x, tile.y, size, 2), line);
                    if (!set.Contains(new RotationCell(c.x, c.y - 1))) EditorGUI.DrawRect(new Rect(tile.x, tile.yMax - 2, size, 2), line);
                    if (!set.Contains(new RotationCell(c.x - 1, c.y))) EditorGUI.DrawRect(new Rect(tile.x, tile.y, 2, size), line);
                    if (!set.Contains(new RotationCell(c.x + 1, c.y))) EditorGUI.DrawRect(new Rect(tile.xMax - 2, tile.y, 2, size), line);
                }
            }

            // Mine blast area outer frames
            if (mines.Length > 0)
            {
                Color blastEdge = new Color(1f, .62f, .18f, mineEditing ? .92f : .50f);
                foreach (var m in mines)
                {
                    int minX = Mathf.Max(-6, m.x - m.radius), maxX = Mathf.Min(6, m.x + m.radius);
                    int minY = Mathf.Max(-6, m.y - m.radius), maxY = Mathf.Min(6, m.y + m.radius);
                    var box = new Rect(rect.x + (minX + 6) * size, rect.y + (6 - maxY) * size, (maxX - minX + 1) * size, (maxY - minY + 1) * size);
                    DrawBorder(box, blastEdge, mineEditing ? 2f : 1.5f);
                }
            }

            if (axisEditing)
            {
                var area = new Rect(rect.x + (6 - radius) * size, rect.y + (6 - radius) * size, (2 * radius + 1) * size, (2 * radius + 1) * size);
                DrawBorder(area, new Color(1, .6f, .15f, .9f), 2f);
            }
        }

        private static RotationCell RotateCell(RotationCell c, int turns)
        {
            var r = c;
            for (int i = 0; i < (turns % 4 + 4) % 4; i++) r = new RotationCell(-r.y, r.x);
            return r;
        }

        private static void DrawTileSprite(Rect tile, Sprite sprite, Color fallback, float pad, float alpha)
        {
            if (sprite != null && sprite.texture != null)
            {
                var s = sprite.rect;
                float scale = Mathf.Min((tile.width - pad) / s.width, (tile.height - pad) / s.height);
                var target = new Rect(tile.center.x - s.width * scale / 2f, tile.center.y - s.height * scale / 2f, s.width * scale, s.height * scale);
                var prev = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.DrawTextureWithTexCoords(target, sprite.texture,
                    new Rect(s.x / sprite.texture.width, s.y / sprite.texture.height, s.width / sprite.texture.width, s.height / sprite.texture.height));
                GUI.color = prev;
            }
            else
            {
                var c = fallback; c.a *= alpha;
                EditorGUI.DrawRect(new Rect(tile.x + pad, tile.y + pad, tile.width - pad * 2f, tile.height - pad * 2f), c);
            }
        }

        private static void DrawBorder(Rect box, Color color, float thickness)
        {
            EditorGUI.DrawRect(new Rect(box.x, box.y, box.width, thickness), color);
            EditorGUI.DrawRect(new Rect(box.x, box.yMax - thickness, box.width, thickness), color);
            EditorGUI.DrawRect(new Rect(box.x, box.y, thickness, box.height), color);
            EditorGUI.DrawRect(new Rect(box.xMax - thickness, box.y, thickness, box.height), color);
        }
    }
}
