using MiniGameKit.Template.Editor;
using UnityEngine;
using WeChatWASM;

// Keep outside asmdef folders: this SDK discovers lifecycle hooks only in Assembly-CSharp-Editor.
public sealed class RotationWechatExportLifecycle : LifeCycleBase
{
    public override void afterBuildTemplate()
    {
        // DoExport may remove output prepared by the project BeforeBuild extension.
        // GenerateBinFile always compresses into config.DST/minigame/wasmcode, including
        // preview/playable paths. Do not gate this filesystem prerequisite on a project profile.
        string output = WXConvertCore.config.ProjectConf.DST;
        RotationWechatBuild.PrepareCodeSubpackage(output);
        if (!WXConvertCore.isPlayableBuild && !WXRuntimeExtEnvDef.IsPreviewing
            && RotationBuildPolicy.Selected == RotationBuildPlatform.Wechat)
            RotationWechatAudioExport.PatchOutput(output);
        Debug.Log("[Rotation.WeChat] WASM code subpackage prepared before compression: " + output);
    }
}
