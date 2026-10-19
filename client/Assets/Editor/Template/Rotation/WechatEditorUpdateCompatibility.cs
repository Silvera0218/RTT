using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace MiniGameKit.Template.Editor
{
    /// <summary>
    /// The pinned SDK calls its synchronous update dialog inside WXEditorWin.OnGUI.
    /// Reserve that one-shot check before drawing, then perform it outside IMGUI.
    /// SDK sources and the user's plugin version remain unchanged.
    /// </summary>
    [InitializeOnLoad]
    internal static class WechatEditorUpdateCompatibility
    {
        private static readonly Type WindowType;
        private static readonly MethodInfo CheckUpdate;

        static WechatEditorUpdateCompatibility()
        {
            try
            {
                Type updater = Type.GetType("WeChatWASM.PluginUpdateManager, wx-editor", false);
                WindowType = Type.GetType("WeChatWASM.WXEditorWin, WxEditor", false);
                if (updater == null || WindowType == null) return;
                MethodInfo once = updater.GetMethod("CheckUpdateOnce", BindingFlags.Public | BindingFlags.Static,
                    null, Type.EmptyTypes, null);
                CheckUpdate = updater.GetMethod("CheckUpdate", BindingFlags.Public | BindingFlags.Static,
                    null, Type.EmptyTypes, null);
                FieldInfo state = WechatUpdateCheckState.Resolve(once);
                if (state == null || CheckUpdate == null)
                {
                    Debug.LogWarning("[Rotation.WechatEditor] SDK update-check contract changed; compatibility guard was not applied.");
                    return;
                }
                if ((bool)state.GetValue(null)) return;
                state.SetValue(null, true);
                EditorApplication.update += WaitForWindow;
                AssemblyReloadEvents.beforeAssemblyReload += Cleanup;
            }
            catch (Exception error)
            {
                Debug.LogWarning("[Rotation.WechatEditor] Cannot defer SDK update check: " + error.Message);
            }
        }

        private static void WaitForWindow()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            if (Resources.FindObjectsOfTypeAll(WindowType).Length == 0) return;
            EditorApplication.update -= WaitForWindow;
            EditorApplication.delayCall += CheckOutsideGui;
        }

        private static void CheckOutsideGui()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode
                || Resources.FindObjectsOfTypeAll(WindowType).Length == 0)
            {
                EditorApplication.update += WaitForWindow;
                return;
            }
            Cleanup();
            try { CheckUpdate.Invoke(null, null); }
            catch (Exception error)
            {
                Exception cause = error is TargetInvocationException invocation && invocation.InnerException != null
                    ? invocation.InnerException : error;
                Debug.LogWarning("[Rotation.WechatEditor] SDK update check failed: " + cause.Message);
            }
        }

        private static void Cleanup()
        {
            EditorApplication.update -= WaitForWindow;
            EditorApplication.delayCall -= CheckOutsideGui;
            AssemblyReloadEvents.beforeAssemblyReload -= Cleanup;
        }
    }

    internal static class WechatUpdateCheckState
    {
        /// <summary>Resolve the actual one-shot bool from method metadata, without relying on obfuscated field names.</summary>
        internal static FieldInfo Resolve(MethodInfo once)
        {
            if (once == null || !once.IsStatic || once.GetParameters().Length != 0 || once.ReturnType != typeof(bool))
                return null;
            byte[] code = once.GetMethodBody()?.GetILAsByteArray();
            if (code == null || code.Length < 5) return null;
            int offset = 0;
            while (offset < code.Length && code[offset] == 0x00) offset++; // nop
            if (offset + 5 > code.Length || code[offset] != 0x7e) return null; // ldsfld
            FieldInfo field = once.Module.ResolveField(BitConverter.ToInt32(code, offset + 1));
            return field.IsStatic && !field.IsInitOnly && field.FieldType == typeof(bool)
                && field.DeclaringType == once.DeclaringType ? field : null;
        }
    }
}
