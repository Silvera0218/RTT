using System;
using System.IO;
using System.Linq;
using Rotation.Levels;
using UnityEditor;
using UnityEngine;

namespace Rotation.LevelEditor
{
    public sealed class RotationImageWindow : EditorWindow
    {
        private RotationLevelEditorWindow owner;
        private string levelId, phaseId, targetLabel, error, status, sourceName;
        private Texture2D preview;
        private byte[] rgba;
        private int width, height, originalWidth, originalHeight;
        private Vector2 scroll;
        private RotationContourGenerator.ImageOptions options = new RotationContourGenerator.ImageOptions();
        private RotationContourGenerator.ImageResult result;
        private bool[] enabledColors = { true, true, true, true, true, true, true };
        private RotationColorTarget[] SelectedColorTargets => !options.ExtractColors || result == null
            ? Array.Empty<RotationColorTarget>()
            : result.ColorTargets.Where(t =>
            {
                int index = Array.IndexOf(RotationLevelEditorWindow.TargetColorIds, t.color);
                return index >= 0 && enabledColors[index];
            }).ToArray();

        internal static void Open(RotationLevelEditorWindow owner, string file = null, bool paste = false)
        {
            var window = GetWindow<RotationImageWindow>("识图工具");
            window.owner = owner; window.levelId = owner.SelectedLevelId; window.phaseId = owner.SelectedPhaseId;
            window.targetLabel = owner.ImageTargetLabel;
            window.error = window.status = null;
            window.minSize = new Vector2(720, 610);
            if (file != null) window.ReadFile(file);
            else if (paste) window.Paste();
            window.Show();
        }
        private void OnDisable() { if (preview != null) DestroyImmediate(preview); preview = null; }
        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("选择 PNG / JPG", EditorStyles.toolbarButton))
                    ChooseFile();
                if (GUILayout.Button("粘贴截图", EditorStyles.toolbarButton)) Paste();
                if (GUILayout.Button("重置参数", EditorStyles.toolbarButton)) { options = new RotationContourGenerator.ImageOptions(); Recompute(); }
                if (GUILayout.Button("拼豆配色", EditorStyles.toolbarButton))
                { options.ExtractColors = true; options.FillEnclosedBackground = true; options.Outline = false; Recompute(); }
                GUILayout.FlexibleSpace();
            }
            var e = Event.current;
            if (!EditorGUIUtility.editingTextField && e.commandName == "Paste")
            { if (e.type == EventType.ValidateCommand) e.Use(); else if (e.type == EventType.ExecuteCommand) { Paste(); e.Use(); } }
            if ((e.type == EventType.DragUpdated || e.type == EventType.DragPerform) && DragAndDrop.paths.Length != 0)
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                if (e.type == EventType.DragPerform) { DragAndDrop.AcceptDrag(); ReadFile(DragAndDrop.paths[0]); }
                e.Use();
            }
            scroll = EditorGUILayout.BeginScrollView(scroll);
            GUILayout.Label("图片转为13×13轮廓，中心格自动留作旋转轴心。", EditorStyles.wordWrappedLabel);
            if (rgba == null)
            {
                if (GUILayout.Button("点击选择 PNG / JPG 图片\n也可拖入图片，或 Ctrl+V 粘贴 Windows 截图", GUILayout.Height(100))) ChooseFile();
            }
            if (rgba != null && preview != null)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUILayout.VerticalScope())
                    {
                        GUILayout.Label(sourceName + " / " + originalWidth + "×" + originalHeight, EditorStyles.miniLabel);
                        Rect area = GUILayoutUtility.GetRect(280, 260, GUILayout.ExpandWidth(true));
                        float scale = Mathf.Min(area.width / width, area.height / height);
                        Rect image = new Rect(area.center.x - width * scale / 2, area.center.y - height * scale / 2, width * scale, height * scale);
                        EditorGUI.DrawRect(area, new Color(.12f, .12f, .12f)); GUI.DrawTexture(image, preview, ScaleMode.StretchToFill, true);
                        if (result != null && result.Width > 0)
                        {
                            Rect box = new Rect(image.x + result.MinX * scale, image.y + result.MinY * scale, result.Width * scale, result.Height * scale);
                            Color c = Color.yellow;
                            EditorGUI.DrawRect(new Rect(box.x, box.y, box.width, 2), c); EditorGUI.DrawRect(new Rect(box.x, box.yMax - 2, box.width, 2), c);
                            EditorGUI.DrawRect(new Rect(box.x, box.y, 2, box.height), c); EditorGUI.DrawRect(new Rect(box.xMax - 2, box.y, 2, box.height), c);
                        }
                    }
                    using (new EditorGUILayout.VerticalScope(GUILayout.Width(280)))
                    {
                        GUILayout.Label("13×13 轮廓预览 · 中心格为轴心", EditorStyles.miniLabel);
                        Rect rect = GUILayoutUtility.GetRect(260, 260); RotationGridPreview.Draw(rect, result?.Cells, null, null, SelectedColorTargets);
                    }
                }
                var metrics = RotationContourGenerator.ComputeMetrics(result?.Cells);
                GUILayout.Label(metrics.CellCount + "格 / R̄=" + metrics.AverageManhattanRadius.ToString("F2") +
                    " / 背景RGB=" + result?.BackgroundR + "," + result?.BackgroundG + "," + result?.BackgroundB + " / 处理尺寸 " + width + "×" + height, EditorStyles.miniLabel);
                if (result != null && result.Cells.Length == 0)
                    EditorGUILayout.HelpBox(result.ForegroundPixels == 0
                        ? "未检测到主体，请调整背景容差、指定背景颜色或勾选反相。"
                        : "已检测到主体，但未生成有效格子。请降低填充阈值、增大适配跨度或调整偏移。", MessageType.Warning);
            }
            using (new EditorGUI.DisabledScope(rgba == null))
            {
                EditorGUI.BeginChangeCheck();
                options.AutoBackground = EditorGUILayout.Toggle("自动识别背景", options.AutoBackground);
                if (!options.AutoBackground)
                {
                    var c = EditorGUILayout.ColorField("背景颜色", new Color(options.BackgroundR / 255f, options.BackgroundG / 255f, options.BackgroundB / 255f));
                    options.BackgroundR = Mathf.RoundToInt(c.r * 255); options.BackgroundG = Mathf.RoundToInt(c.g * 255); options.BackgroundB = Mathf.RoundToInt(c.b * 255);
                }
                options.Tolerance = EditorGUILayout.Slider("背景容差", (float)options.Tolerance, 0, 100);
                options.FillThreshold = EditorGUILayout.Slider("填充阈值", (float)options.FillThreshold, .1f, .8f);
                options.Outline = EditorGUILayout.Popup("生成模式", options.Outline ? 1 : 0, new[] { "实心填充", "边缘轮廓" }) == 1;
                options.FillEnclosedBackground = EditorGUILayout.Toggle(new GUIContent("补全内部白色区域", "填补网格内封闭的白色孔洞。真实空洞也可能被填充，请在预览中检查并用轮廓画笔修正。"), options.FillEnclosedBackground);
                options.ExtractColors = EditorGUILayout.Toggle("提取拼豆颜色要求", options.ExtractColors);
                if (options.ExtractColors)
                {
                    EditorGUILayout.HelpBox("图片颜色归并到游戏七色；红色归为粉色，黑白灰不限色。取消下方颜色只移除对应颜色要求，保留轮廓格。导入后可用颜色要求画笔逐格调整。", MessageType.Info);
                    using (new EditorGUILayout.HorizontalScope())
                        for (int i = 0; i < enabledColors.Length; i++)
                            enabledColors[i] = GUILayout.Toggle(enabledColors[i], RotationLevelEditorWindow.TargetColorNames[i], "Button");
                    EditorGUILayout.LabelField("启用颜色要求", SelectedColorTargets.Length + "格");
                }
                options.Span = EditorGUILayout.IntSlider("适配跨度", (int)options.Span, 3, 13);
                using (new EditorGUILayout.HorizontalScope()) foreach (int span in new[] { 9, 11, 13 })
                    if (GUILayout.Button(span + "×" + span)) { options.Span = span; GUI.changed = true; }
                options.OffsetX = EditorGUILayout.Slider("横向偏移", (float)options.OffsetX, -6, 6);
                options.OffsetY = EditorGUILayout.Slider("纵向偏移", (float)options.OffsetY, -6, 6);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("按格微调", GUILayout.Width(70));
                    if (GUILayout.Button("←")) Nudge(-1, 0);
                    if (GUILayout.Button("→")) Nudge(1, 0);
                    if (GUILayout.Button("↑")) Nudge(0, 1);
                    if (GUILayout.Button("↓")) Nudge(0, -1);
                    if (GUILayout.Button("居中")) { options.OffsetX = options.OffsetY = 0; GUI.changed = true; }
                }
                options.Invert = EditorGUILayout.Toggle("黑底反相", options.Invert);
                options.FilterNoise = EditorGUILayout.Toggle("去除孤立噪点", options.FilterNoise);
                options.Symmetry = EditorGUILayout.Popup("水平对称", options.Symmetry, new[] { "不处理", "左右合并", "左侧镜像", "右侧镜像" });
                if (EditorGUI.EndChangeCheck()) Recompute();
            }
            EditorGUILayout.EndScrollView();
            bool matchesTarget = owner != null && owner.MatchesImageTarget(levelId, phaseId);
            EditorGUILayout.LabelField("应用目标", targetLabel ?? "未选择阶段");
            if (owner == null) EditorGUILayout.HelpBox("请先从关卡编辑器打开识图工具", MessageType.Info);
            else if (!matchesTarget) EditorGUILayout.HelpBox("选中关卡或阶段已变化，请从目标阶段重新打开识图工具。图片和参数会保留。", MessageType.Warning);
            using (new EditorGUI.DisabledScope(result == null || result.Cells.Length == 0 || !matchesTarget))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("应用到当前阶段")) Apply(0);
                if (GUILayout.Button("追加新阶段")) Apply(1);
                if (GUILayout.Button("生成整关阶段预览")) Apply(2);
            }
            if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Warning);
            else if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, MessageType.Info);
        }
        private void ChooseFile()
        {
            string path = EditorUtility.OpenFilePanelWithFilters("识图工具：选择图片", "", new[] { "图片文件", "png,jpg,jpeg" });
            if (!string.IsNullOrEmpty(path)) ReadFile(path);
        }
        private void Nudge(int x, int y)
        {
            options.OffsetX = Math.Max(-6, Math.Min(6, options.OffsetX + x));
            options.OffsetY = Math.Max(-6, Math.Min(6, options.OffsetY + y));
            GUI.changed = true;
        }
        private void Apply(int mode)
        {
            if (!owner.ApplyImage(result.Cells, mode, levelId, phaseId, out error, SelectedColorTargets)) return;
            if (mode == 1) { Close(); return; }
            status = mode == 2 ? "已生成整关阶段预览，请在关卡编辑器中查看并采用。" : "已更新当前阶段草稿，可撤销；应用此关 / 全部应用后写入正式配置。";
            if (mode == 2) owner.Focus();
        }
        private void Paste()
        {
            try
            {
                if (!RotationClipboardImage.TryRead(out var image, out error)) return;
                if (image.Encoded != null) ReadEncoded(image.Encoded, "剪贴板截图");
                else SetPixels(image.Rgba, image.Width, image.Height, "剪贴板截图");
            }
            catch (Exception e) { error = e.Message; }
        }
        private void ReadFile(string path)
        {
            try
            {
                string extension = Path.GetExtension(path).ToLowerInvariant();
                if (extension != ".png" && extension != ".jpg" && extension != ".jpeg") throw new FormatException("请选择PNG/JPG；SVG或WebP请先转成PNG");
                ReadEncoded(File.ReadAllBytes(path), Path.GetFileName(path));
            }
            catch (Exception e) { error = e.Message; }
        }
        private void ReadEncoded(byte[] encoded, string name)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(texture, encoded, false)) throw new FormatException("图片解码失败");
                if ((long)texture.width * texture.height > 16777216) throw new FormatException("图片过大，请缩小后导入");
                var pixels = texture.GetPixels32(); var bytes = new byte[pixels.Length * 4];
                for (int y = 0; y < texture.height; y++) for (int x = 0; x < texture.width; x++)
                {
                    Color32 c = pixels[(texture.height - 1 - y) * texture.width + x]; int k = (y * texture.width + x) * 4;
                    bytes[k] = c.r; bytes[k + 1] = c.g; bytes[k + 2] = c.b; bytes[k + 3] = c.a;
                }
                SetPixels(bytes, texture.width, texture.height, name);
            }
            catch (Exception e) { error = e.Message; }
            finally { DestroyImmediate(texture); }
        }
        private void SetPixels(byte[] bytes, int w, int h, string name)
        {
            originalWidth = w; originalHeight = h; sourceName = name;
            double scale = Math.Min(1, 420d / Math.Max(w, h));
            width = Math.Max(1, (int)Math.Floor(w * scale + .5)); height = Math.Max(1, (int)Math.Floor(h * scale + .5));
            rgba = RotationImageResampler.Resize(bytes, w, h, width, height);
            if (preview != null) DestroyImmediate(preview);
            preview = new Texture2D(width, height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            var colors = new Color32[width * height];
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            { int i = (y * width + x) * 4; colors[(height - 1 - y) * width + x] = new Color32(rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]); }
            preview.SetPixels32(colors); preview.Apply(); options.OffsetX = options.OffsetY = 0; error = null; Recompute();
        }
        private void Recompute()
        {
            if (rgba != null) result = RotationContourGenerator.ProcessImage(rgba, width, height, options);
            status = null; Repaint();
        }
    }

}
