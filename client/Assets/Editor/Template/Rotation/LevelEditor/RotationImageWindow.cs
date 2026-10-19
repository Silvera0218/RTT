using System;
using System.IO;
using Rotation.Levels;
using UnityEditor;
using UnityEngine;

namespace Rotation.LevelEditor
{
    public sealed class RotationImageWindow : EditorWindow
    {
        private RotationLevelEditorWindow owner;
        private string levelId, phaseId, error, sourceName;
        private Texture2D preview;
        private byte[] rgba;
        private int width, height, originalWidth, originalHeight;
        private Vector2 scroll;
        private RotationContourGenerator.ImageOptions options = new RotationContourGenerator.ImageOptions();
        private RotationContourGenerator.ImageResult result;

        internal static void Open(RotationLevelEditorWindow owner, string file = null, bool paste = false)
        {
            var window = GetWindow<RotationImageWindow>("图片生成轮廓");
            window.owner = owner; window.levelId = owner.SelectedLevelId; window.phaseId = owner.SelectedPhaseId;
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
                { string path = EditorUtility.OpenFilePanel("图片生成轮廓", "", ""); if (!string.IsNullOrEmpty(path)) ReadFile(path); }
                if (GUILayout.Button("粘贴截图", EditorStyles.toolbarButton)) Paste();
                if (GUILayout.Button("重置参数", EditorStyles.toolbarButton)) { options = new RotationContourGenerator.ImageOptions(); Recompute(); }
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
            GUILayout.Label("文件选择、拖入图片，或Ctrl+V粘贴Windows截图", EditorStyles.wordWrappedLabel);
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
                        GUILayout.Label("生成轮廓", EditorStyles.miniLabel);
                        Rect rect = GUILayoutUtility.GetRect(260, 260); RotationGridPreview.Draw(rect, result?.Cells, null, null);
                    }
                }
                var metrics = RotationContourGenerator.ComputeMetrics(result?.Cells);
                GUILayout.Label(metrics.CellCount + "格 / R̄=" + metrics.AverageManhattanRadius.ToString("F2") +
                    " / 背景RGB=" + result?.BackgroundR + "," + result?.BackgroundG + "," + result?.BackgroundB + " / 处理尺寸 " + width + "×" + height, EditorStyles.miniLabel);
            }
            EditorGUI.BeginChangeCheck();
            options.AutoBackground = EditorGUILayout.Toggle("自动识别背景", options.AutoBackground);
            if (!options.AutoBackground)
            {
                var c = EditorGUILayout.ColorField("背景颜色", new Color(options.BackgroundR / 255f, options.BackgroundG / 255f, options.BackgroundB / 255f));
                options.BackgroundR = Mathf.RoundToInt(c.r * 255); options.BackgroundG = Mathf.RoundToInt(c.g * 255); options.BackgroundB = Mathf.RoundToInt(c.b * 255);
            }
            options.Tolerance = EditorGUILayout.Slider("背景容差", (float)options.Tolerance, 0, 100);
            options.FillThreshold = EditorGUILayout.Slider("填充灵敏度", (float)options.FillThreshold, .1f, .8f);
            options.Outline = EditorGUILayout.Popup("生成模式", options.Outline ? 1 : 0, new[] { "实心填充", "边缘轮廓" }) == 1;
            options.Span = EditorGUILayout.IntSlider("适配跨度", (int)options.Span, 3, 13);
            using (new EditorGUILayout.HorizontalScope()) foreach (int span in new[] { 9, 11, 13 })
                if (GUILayout.Button(span + "×" + span)) { options.Span = span; GUI.changed = true; }
            options.OffsetX = EditorGUILayout.Slider("横向偏移", (float)options.OffsetX, -6, 6);
            options.OffsetY = EditorGUILayout.Slider("纵向偏移", (float)options.OffsetY, -6, 6);
            options.Invert = EditorGUILayout.Toggle("黑底反相", options.Invert);
            options.FilterNoise = EditorGUILayout.Toggle("去除孤立噪点", options.FilterNoise);
            options.Symmetry = EditorGUILayout.Popup("水平对称", options.Symmetry, new[] { "不处理", "左右合并", "左侧镜像", "右侧镜像" });
            if (EditorGUI.EndChangeCheck()) Recompute();
            using (new EditorGUI.DisabledScope(result == null || result.Cells.Length == 0 || owner == null))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("应用到当前阶段") && !owner.ApplyImage(result.Cells, 0, levelId, phaseId)) error = "选中对象已变化，请从当前阶段重新打开图片窗口";
                if (GUILayout.Button("追加新阶段"))
                { if (owner.ApplyImage(result.Cells, 1, levelId, phaseId)) Close(); else error = "选中对象已变化，未追加阶段"; }
                if (GUILayout.Button("生成整关阶段预览"))
                { if (owner.ApplyImage(result.Cells, 2, levelId, phaseId)) owner.Focus(); else error = "选中对象已变化，未生成阶段"; }
            }
            if (owner == null) EditorGUILayout.HelpBox("请先从关卡编辑器打开此窗口", MessageType.Info);
            if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Warning);
            EditorGUILayout.EndScrollView();
        }
        private void Paste()
        {
            if (!RotationClipboardImage.TryRead(out var image, out error)) return;
            if (image.Encoded != null) ReadEncoded(image.Encoded, "剪贴板截图");
            else SetPixels(image.Rgba, image.Width, image.Height, "剪贴板截图");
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
        private void Recompute() { if (rgba != null) result = RotationContourGenerator.ProcessImage(rgba, width, height, options); Repaint(); }
    }

}
