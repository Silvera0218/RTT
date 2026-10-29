using System;
using Rotation.Battle;
using UnityEditor;
using UnityEngine;

namespace MiniGameKit.Template.Editor
{
    public sealed class RotationDevelopmentWindow : EditorWindow
    {
        private int levelIndex = 9;
        private bool allItems = true, working;
        private string message;
        private Vector2 scroll;

        [MenuItem("MiniGameKit/Rotation/Development Tools")]
        public static void Open() => GetWindow<RotationDevelopmentWindow>("Rotation 作弊工具");
        private void OnEnable() { minSize = new Vector2(410, 400); EditorApplication.update += Refresh; }
        private void OnDisable() => EditorApplication.update -= Refresh;
        private void Refresh() { if (EditorApplication.isPlaying) Repaint(); }

        private void OnGUI()
        {
            var flow = RotationBattleFlow.DevelopmentActive;
            EditorGUILayout.LabelField("关卡与道具测试", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("进入 Play 模式并等待大厅或战斗加载完成。指定关卡开局会替换当前本地续局。", MessageType.Info);
            if (!EditorApplication.isPlaying || flow == null)
            { EditorGUILayout.HelpBox("等待游戏初始化……", MessageType.Info); return; }
            var names = flow.DevelopmentLevelNames;
            if (names.Length == 0) return;
            levelIndex = Mathf.Clamp(levelIndex, 0, names.Length - 1);
            levelIndex = EditorGUILayout.Popup("开始关卡", levelIndex, names);
            allItems = EditorGUILayout.Toggle("开局所有道具 ×999", allItems);
            using (new EditorGUI.DisabledScope(working || !flow.DevelopmentReady))
                if (GUILayout.Button("从所选关卡开始新局", GUILayout.Height(30))) StartLevel(flow);
            if (!flow.DevelopmentReady) EditorGUILayout.HelpBox("请关闭游戏内弹窗，并等待动作或加载结束。", MessageType.None);

            var controller = flow.DevelopmentController;
            using (new EditorGUI.DisabledScope(working || !flow.DevelopmentReady || controller == null || !controller.DevelopmentReady))
                if (GUILayout.Button("当前局：所有道具数量设为 999"))
                {
                    try { controller.DevelopmentSetAllItems(); message = "已设置所有道具与功能方块为 999，已保存。"; }
                    catch (Exception e) { message = e.Message; Debug.LogException(e); }
                }
            if (controller != null)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("直接使用（包含常规界面隐藏的道具）", EditorStyles.boldLabel);
                scroll = EditorGUILayout.BeginScrollView(scroll);
                foreach (var item in controller.Items.All)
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
                EditorGUILayout.EndScrollView();
            }
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Info);
        }
        private async void StartLevel(RotationBattleFlow flow)
        {
            working = true;
            try { await flow.DevelopmentStartAsync(levelIndex, allItems); message = "已进入所选关卡。"; }
            catch (Exception e) { message = e.Message; Debug.LogException(e); }
            finally { working = false; if (this != null) Repaint(); }
        }
    }
}
