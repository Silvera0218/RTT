using MiniGameKit.Template.Editor;
using WeChatWASM;

// Keep outside asmdef folders: this SDK discovers lifecycle hooks only in Assembly-CSharp-Editor.
public sealed class RotationWechatExportLifecycle : LifeCycleBase
{
    public override void afterBuildTemplate()
    {
        if (WXConvertCore.isPlayableBuild || WXRuntimeExtEnvDef.IsPreviewing
            || RotationBuildPolicy.Selected != RotationBuildPlatform.Wechat) return;

        // DoExport may remove output prepared by the project BeforeBuild extension.
        // This SDK callback runs after template replacement and before GenerateBinFile writes WASM.
        RotationWechatBuild.PrepareCodeSubpackage(WXConvertCore.config.ProjectConf.DST);
    }
}
