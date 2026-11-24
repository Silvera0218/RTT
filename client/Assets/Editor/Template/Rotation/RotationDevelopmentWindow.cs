using System;
using Rotation.Battle;
using Rotation.LevelEditor;
using UnityEditor;
using UnityEngine;

namespace MiniGameKit.Template.Editor
{
    public sealed class RotationDevelopmentWindow : EditorWindow
    {
        private int levelIndex = 15;
        private bool allItems, includeLegacy, working;
        private string message;
        private Vector2 scroll;

        private static readonly RotationEditorScheme[] Schemes =
        {
            RotationEditorScheme.Main,
            RotationEditorScheme.AfterHours,
            RotationEditorScheme.MultiStage16To40,
        };

        [MenuItem("MiniGameKit/Rotation/Development Tools")]
        public static void Open() => GetWindow<RotationDevelopmentWindow>("Rotation 作弊工具");
        private void OnEnable() { minSize = new Vector2(410, 430); EditorApplication.update += Refresh; }
        private void OnDisable() => EditorApplication.update -= Refresh;
        private void Refresh() { if (EditorApplication.isPlaying) Repaint(); }

        private void OnGUI()
        {
            var flow = RotationBattleFlow.DevelopmentActive;
            EditorGUILayout.LabelField("关卡方案与道具测试", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("进入 Play 模式并等待大厅或战斗加载完成。可一键切换关卡编辑器方案（副本使用独立存档槽，不污染正式续局）。", MessageType.Info);
            if (!EditorApplication.isPlaying || flow == null)
            { EditorGUILayout.HelpBox("等待游戏初始化……", MessageType.Info); return; }

            int curSchemeIdx = 0;
            for (int i = 0; i < Schemes.Length; i++)
                if (Schemes[i].ToString() == flow.DevelopmentSchemeId) curSchemeIdx = i;
            using (new EditorGUI.DisabledScope(working || !flow.DevelopmentReady))
            {
                int nextSchemeIdx = EditorGUILayout.Popup("测试关卡方案", curSchemeIdx, RotationLevelEditorWindow.SchemeLabels);
                if (nextSchemeIdx != curSchemeIdx)
                {
                    var chosen = Schemes[Mathf.Clamp(nextSchemeIdx, 0, Schemes.Length - 1)];
                    try
                    {
                        if (chosen == RotationEditorScheme.Main)
                            flow.DevelopmentSelectScheme("Main", null);
                        else
                        {
                            if (!RotationLevelEditorStorage.SchemeExists(chosen))
                                throw new InvalidOperationException("方案文件尚未生成：" + RotationLevelEditorStorage.AssetPathFor(chosen));
                            flow.DevelopmentSelectScheme(chosen.ToString(), RotationLevelEditorStorage.LoadScheme(chosen));
                            if (chosen == RotationEditorScheme.MultiStage16To40 && levelIndex < 15) levelIndex = 15;
                            else if (chosen == RotationEditorScheme.AfterHours && levelIndex < 20) levelIndex = 20;
                        }
                        message = "已切换测试方案：" + RotationLevelEditorWindow.SchemeLabels[nextSchemeIdx];
                    }
                    catch (Exception e) { message = e.Message; Debug.LogException(e); }
                }
            }

            var names = flow.DevelopmentLevelNames;
            if (names.Length == 0) return;
            levelIndex = Mathf.Clamp(levelIndex, 0, names.Length - 1);
            levelIndex = EditorGUILayout.Popup("开始关卡", levelIndex, names);
            allItems = EditorGUILayout.Toggle("开局道具 ×999", allItems);
            includeLegacy = EditorGUILayout.Toggle("包含历史道具（调试）", includeLegacy);
            EditorGUILayout.HelpBox("默认仅测试同色、炸弹、补充。历史选项在新开局或设置数量时生效，不改变暂停说明。特殊方块按当前关卡投放。", MessageType.None);
            using (new EditorGUI.DisabledScope(working || !flow.DevelopmentReady))
                if (GUILayout.Button("从所选关卡开始新局", GUILayout.Height(30))) StartLevel(flow);
            if (!flow.DevelopmentReady) EditorGUILayout.HelpBox("请关闭游戏内弹窗，并等待动作或加载结束。", MessageType.None);

            var controller = flow.DevelopmentController;
            using (new EditorGUI.DisabledScope(working || !flow.DevelopmentReady || controller == null || !controller.DevelopmentReady))
                if (GUILayout.Button(includeLegacy ? "当前局：含历史道具数量设为 999" : "当前局：三种正式道具数量设为 999"))
                {
                    try { controller.DevelopmentSetAllItems(includeLegacy); message = "已按所选范围设置道具为 999，已保存。"; }
                    catch (Exception e) { message = e.Message; Debug.LogException(e); }
                }
            if (controller != null)
            {
                EditorGUILayout.Space();
                foreach (var entry in controller.DevelopmentSpecialBlocks)
                    using (new EditorGUI.DisabledScope(working || !flow.DevelopmentReady || !controller.DevelopmentReady || controller.Paused))
                        if (GUILayout.Button("下一块设为：" + entry.Name))
                        {
                            try { controller.DevelopmentSetNextBlock(entry.Block); message = "已更新下一块并保存，当前落块后生效。"; }
                            catch (Exception e) { message = e.Message; Debug.LogException(e); }
                        }
                EditorGUILayout.LabelField("直接使用（按当前调试权限显示）", EditorStyles.boldLabel);
                scroll = EditorGUILayout.BeginScrollView(scroll);
                foreach (var item in controller.Items.All)
                {
                    if (!controller.Items.IsVisible(item.Id)) continue;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label(item.Name + " ×" + controller.DevelopmentCount(item.Id));
                        using (new EditorGUI.DisabledScope(working || !flow.DevelopmentReady || !controller.DevelopmentCanUse(item.Id)))
                            if (GUILayout.Button("使用", GUILayout.Width(60)))
                            {
                                try { message = controller.DevelopmentUse(item.Id) ? "已使用：" + item.Name : "当前不可使用"; }
                                catch (Exception e) { message = e.Message; Debug.LogException(e); }
                            }
                    }
                }
                EditorGUILayout.EndScrollView();
            }
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Info);
        }
        private async void StartLevel(RotationBattleFlow flow)
        {
            working = true;
            try { await flow.DevelopmentStartAsync(levelIndex, allItems, includeLegacy); message = "已进入所选关卡。"; }
            catch (Exception e) { message = e.Message; Debug.LogException(e); }
            finally { working = false; if (this != null) Repaint(); }
        }
    }
}
