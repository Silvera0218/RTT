using Rotation.Levels;
using UnityEditor;
using UnityEngine;

namespace Rotation.LevelEditor
{
    public sealed partial class RotationLevelEditorWindow
    {
        private static readonly string[] BackgroundModeNames = { "沿用关卡配色", "自定义" };
        private static readonly string[] SkyThemeNames = { "0 · 蓝青", "1 · 青绿", "2 · 粉红", "3 · 紫色" };
        private static readonly string[] SkyPresetChoices = { "选择预设…", "蓝青", "青绿", "粉红", "紫色" };

        private void DrawBackgroundProperties()
        {
            bool custom = Level.HasCustomSkyColors;
            int mode = EditorGUILayout.Popup("背景配色", custom ? 1 : 0, BackgroundModeNames);
            if ((mode == 1) != custom)
            {
                RotationLevelBackgroundPreview.GetColors(Level, out Color top, out Color bottom);
                Edit("切换背景配色", () =>
                {
                    Level.skyTopColor = mode == 1 ? "#" + ColorUtility.ToHtmlStringRGB(top) : string.Empty;
                    Level.skyBottomColor = mode == 1 ? "#" + ColorUtility.ToHtmlStringRGB(bottom) : string.Empty;
                });
                custom = mode == 1;
            }

            if (!custom)
            {
                int originalTheme = Mathf.Clamp(Level.skyTheme, 0, SkyThemeNames.Length - 1);
                EditorGUILayout.LabelField("关卡配色", SkyThemeNames[originalTheme]);
            }
            else
            {
                int preset = EditorGUILayout.Popup("套用预设", 0, SkyPresetChoices);
                if (preset > 0)
                {
                    RotationSoundReactiveGraphic.GetSkyThemeColors(preset - 1, out Color top, out Color bottom);
                    Edit("套用背景预设", () =>
                    {
                        Level.skyTopColor = "#" + ColorUtility.ToHtmlStringRGB(top);
                        Level.skyBottomColor = "#" + ColorUtility.ToHtmlStringRGB(bottom);
                    });
                }
            }

            RotationLevelBackgroundPreview.GetColors(Level, out Color upper, out Color lower);
            using (new EditorGUI.DisabledScope(!custom))
            {
                EditorGUI.BeginChangeCheck();
                upper = EditorGUILayout.ColorField(new GUIContent("顶部颜色"), upper, true, false, false);
                lower = EditorGUILayout.ColorField(new GUIContent("底部颜色"), lower, true, false, false);
                if (EditorGUI.EndChangeCheck())
                {
                    Edit("修改背景渐变", () =>
                    {
                        Level.skyTopColor = "#" + ColorUtility.ToHtmlStringRGB(upper);
                        Level.skyBottomColor = "#" + ColorUtility.ToHtmlStringRGB(lower);
                    });
                }
            }
        }
    }

    internal static class RotationLevelBackgroundPreview
    {
        public static void GetColors(RotationLevelConfig level, out Color top, out Color bottom)
        {
            RotationSoundReactiveGraphic.GetSkyThemeColors(level?.skyTheme ?? 0, out top, out bottom);
            if (level == null || !level.HasCustomSkyColors) return;
            if (ColorUtility.TryParseHtmlString(level.skyTopColor, out Color customTop)
                && ColorUtility.TryParseHtmlString(level.skyBottomColor, out Color customBottom))
            {
                top = customTop;
                bottom = customBottom;
                top.a = bottom.a = 1f;
            }
        }

        public static void Draw(Rect rect, RotationLevelConfig level)
        {
            if (Event.current.type != EventType.Repaint) return;
            GetColors(level, out Color top, out Color bottom);
            // Match the runtime sky: the top colour starts at 70% of the height from the bottom.
            float split = rect.y + rect.height * .3f;
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, split - rect.y), top);
            const int steps = 128;
            float gradientHeight = rect.yMax - split;
            for (int i = 0; i < steps; i++)
            {
                float start = split + gradientHeight * i / steps;
                float end = split + gradientHeight * (i + 1) / steps;
                Color color = Color.Lerp(top, bottom, (i + .5f) / steps);
                EditorGUI.DrawRect(new Rect(rect.x, start, rect.width, end - start), color);
            }
        }
    }
}
